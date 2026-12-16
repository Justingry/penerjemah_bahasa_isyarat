"""Pasang indikator AR dua tangan tanpa mengganti logika deteksi proyek."""
import argparse
import ast
import re
import shutil
import tempfile
from pathlib import Path

GEOMETRY = """def ar_hand_geometry(hand_landmarks):
    \"\"\"Posisi telapak rata-rata dan batas seluruh tangan pada frame asli.\"\"\"
    centers, points = [], []
    for hand in hand_landmarks or []:
        if len(hand) <= 9:
            continue
        palm = (float(hand[9].x), float(hand[9].y))
        if not np.isfinite(palm).all():
            continue
        centers.append(palm)
        for point in hand:
            xy = (float(point.x), float(point.y))
            if np.isfinite(xy).all():
                points.append(xy)
    if not centers:
        return None, None, 0
    center = np.clip(np.mean(centers, axis=0), 0., 1.)
    low = np.clip(np.min(points, axis=0), 0., 1.)
    high = np.clip(np.max(points, axis=0), 0., 1.)
    return (np.round(center, 4).tolist(),
            np.round(np.concatenate((low, high)), 4).tolist(), len(centers))


"""

def patch_pipeline(source):
    if "def ar_hand_geometry(" not in source:
        # Letakkan fungsi sebelum main(), setelah import dan fungsi lainnya.
        match = re.search(r"(?m)^def main\(", source)
        if not match:
            raise ValueError("Tidak menemukan def main() dalam run_pipeline.py.")
        source = source[:match.start()] + GEOMETRY + source[match.start():]
        old = re.compile(r"(?m)^([ \t]*)anchor = res\.hand_landmarks\[0\]\[9\][ \t]*\n\1hand_pos = \[round\(float\(anchor\.x\), 4\), round\(float\(anchor\.y\), 4\)\][ \t]*$")
        source, n = old.subn(r"\1hand_pos, hand_bounds, hand_count = ar_hand_geometry(res.hand_landmarks)", source)
        if n != 1:
            raise ValueError("Blok hand_pos lama berbeda. Tidak ada berkas yang diubah.")
        source, n = re.subn(r"(?m)^([ \t]*)hand_pos = None[ \t]*$", r"\1hand_pos = None\n\1hand_bounds = None\n\1hand_count = 0", source)
        if n != 1:
            raise ValueError("Inisialisasi hand_pos berbeda.")
        source, n = re.subn(r'(?m)^([ \t]*)out\["hand_pos"\] = hand_pos[ \t]*$', r'\1out["hand_pos"] = hand_pos\n\1out["hand_bounds"] = hand_bounds\n\1out["hand_count"] = hand_count', source)
        if n != 1:
            raise ValueError("Keluaran hand_pos berbeda.")
    for key in ('out["hand_bounds"]', 'out["hand_count"]', 'ar_hand_geometry(res.hand_landmarks)'):
        if key not in source:
            raise ValueError("Patch sebagian terdeteksi. Pulihkan atau periksa kode.")
    if "[AR_CENTER_V2]" not in source:
        source, n = re.subn(r"(?m)^def main\(\):[ \t]*$", 
            'def main():\n    print(f"[AR_CENTER_V2] Pipeline midpoint aktif: {__file__}", flush=True)\n    last_ar_hand_count = -1', source)
        if n != 1:
            raise ValueError("Tidak dapat menambahkan diagnostik AR.")
        source, n = re.subn(r'(?m)^([ \t]*)out\["hand_count"\] = hand_count[ \t]*$', 
            r'\1out["hand_count"] = hand_count\n\1if hand_count != last_ar_hand_count:\n\1    print(f"[AR_CENTER] Tangan={hand_count} Center={hand_pos}", flush=True)\n\1    last_ar_hand_count = hand_count', source)
        if n != 1:
            raise ValueError("Tidak dapat menambahkan log jumlah tangan.")
    ast.parse(source)
    return source

def patch_receiver(source):
    match = re.search(r"(?m)^([ \t]*)public float\[\] hand_pos;[ \t]*$", source)
    if not match:
        raise ValueError("AgentPacket.hand_pos tidak ditemukan.")
    indent = match.group(1)
    extra = []
    if not re.search(r"\bpublic\s+float\[\]\s+hand_bounds\s*;", source):
        extra.append(indent + "public float[] hand_bounds;")
    if not re.search(r"\bpublic\s+int\s+hand_count\s*;", source):
        extra.append(indent + "public int hand_count;")
    if extra:
        source = source[:match.end()] + "\n" + "\n".join(extra) + source[match.end():]
    return source

def preserved_bytes(path, transformed):
    raw = path.read_bytes()
    if b"\r\n" in raw:
        transformed = transformed.replace("\n", "\r\n")
    prefix = b"\xef\xbb\xbf" if raw.startswith(b"\xef\xbb\xbf") else b""
    return prefix + transformed.encode("utf-8")

def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("project", type=Path, nargs="?", default=Path.cwd())
    args = parser.parse_args()
    root = args.project.resolve()
    pipeline = root / "Assets/Tracking/run_pipeline.py"
    assets = root / "Assets"
    if not assets.is_dir():
        raise SystemExit("Jalankan dari folder utama proyek Unity (folder berisi Assets).")
    receivers = sorted(assets.rglob("UdpGestureReceiver.cs"))
    if len(receivers) != 1:
        raise SystemExit("Harus ditemukan tepat satu UdpGestureReceiver.cs. Ditemukan: " +
                         ", ".join(str(p) for p in receivers))
    receiver = receivers[0]
    indicators = sorted(assets.rglob("HandConfidenceIndicator.cs"))
    if len(indicators) > 1:
        raise SystemExit("Ada lebih dari satu HandConfidenceIndicator.cs. " +
                         "Pertahankan file yang terpasang pada GameObject; pindahkan salinan lainnya " +
                         "ke luar Assets (bersama .meta). Lokasi: " +
                         ", ".join(str(p) for p in indicators))
    # Gunakan file yang sudah dimasukkan, sehingga GUID .meta dan scene tetap utuh.
    indicator = indicators[0] if indicators else receiver.with_name("HandConfidenceIndicator.cs")
    new_indicator = Path(__file__).with_name("HandConfidenceIndicator.cs")
    print("Lokasi indikator:", indicator.relative_to(root))
    for path in (pipeline, receiver, new_indicator):
        if not path.is_file():
            raise SystemExit(f"File tidak ditemukan: {path}")
    # Validasi seluruh perubahan sebelum menulis satu pun file.
    changes = {
        pipeline: preserved_bytes(pipeline, patch_pipeline(pipeline.read_text(encoding="utf-8-sig"))),
        receiver: preserved_bytes(receiver, patch_receiver(receiver.read_text(encoding="utf-8-sig"))),
        indicator: new_indicator.read_bytes(),
    }
    changes = {p: v for p, v in changes.items() if not p.exists() or p.read_bytes() != v}
    if not changes:
        print("Patch sudah terpasang.")
        return
    backup = Path(tempfile.mkdtemp(prefix="bisindo_ar_backup_"))
    originals = {}
    for path in changes:
        originals[path] = path.read_bytes() if path.exists() else None
        if path.exists():
            target = backup / path.relative_to(root)
            target.parent.mkdir(parents=True, exist_ok=True)
            shutil.copy2(path, target)
    print(f"Cadangan: {backup}")
    written = []
    try:
        for path, data in changes.items():
            written.append(path)
            path.write_bytes(data)
            print("Diperbarui:", path.relative_to(root))
    except Exception:
        for path in reversed(written):
            if originals[path] is None:
                path.unlink(missing_ok=True)
            else:
                path.write_bytes(originals[path])
        raise
    print("Selesai. Tambahkan Hand Confidence Indicator pada _Managers jika belum ada.")

if __name__ == "__main__":
    main()
