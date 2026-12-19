# -*- coding: utf-8 -*-
"""BISINDO | Pembuat satu EXE portabel, Windows x64 / Unity 2022.3.

Simpan di folder proyek, sejajar dengan Assets, Packages dan ProjectSettings.
1. File > Build Settings: Windows x86_64; Main Scene pertama, tangan kedua.
   Build ke Build/Windows/BISINDO.exe (folder khusus, bukan di dalam Assets).
2. Gunakan Python x64 yang biasa menjalankan Assets/Tracking/run_pipeline.py.
   Tutup Play Mode dan terminal deteksi sebelum uji.
   python BuildBISINDO.py --uji
3. python -m pip install "pyinstaller>=6.10,<7"
   python BuildBISINDO.py
4. Hanya Rilis/BISINDO.exe yang dibagikan. Jangan hapus build asli jika
   masih akan mengemas ulang. Hasil baru mengganti EXE rilis setelah lolos cek.

Tidak mengedit scene, kode Unity, kode deteksi, atau model. Gunakan hanya
model joblib milik proyek yang dipercaya. Log lokal: %LOCALAPPDATA%/BISINDO.
"""
import argparse
import importlib.util
import os
from pathlib import Path
import re
import shutil
import struct
import subprocess
import sys
import tempfile

ROOT = Path(__file__).resolve().parent
AI = ROOT / "Assets" / "Tracking"
WIN = ROOT / "Build" / "Windows"
RELEASE = ROOT / "Rilis"
WEIGHTS = ("hand_landmarker.task", "model/gesture_model.joblib", "model/motion_model.joblib")


def require(ok, msg):
    if not ok:
        raise RuntimeError(msg)


def check_scenes(root):
    cfg = root / "ProjectSettings" / "EditorBuildSettings.asset"
    if not cfg.is_file():
        print("Catatan: daftar scene tidak bisa diperiksa. Pastikan Main Scene dan tangan dicentang.")
        return
    text = cfg.read_text(encoding="utf-8-sig", errors="replace")
    enabled = re.findall(r"(?m)^[ \t]*-[ \t]*enabled:[ \t]*1[ \t]*\n[ \t]*path:[ \t]*([^\n]+)", text)
    scenes = [Path(s.strip().strip("\"'")) for s in enabled]
    require(scenes and re.fullmatch(r"Main Scene(?:\s*\(\d+\))?", scenes[0].stem, re.I),
            "Di Scenes In Build, centang Main Scene desktop di urutan 0 (bukan Main Scene 1). Build ulang.")
    hands = [s for s in scenes[1:] if re.fullmatch(r"tangan(?:\s*\(\d+\))?", s.stem, re.I)]
    require(len(hands) == 1, "Centang tepat satu scene tangan setelah Main Scene, lalu Build ulang.")
    for rel in (scenes[0], hands[0]):
        require((root / rel).is_file(), "Scene tidak ditemukan: " + str(rel))
    print("Daftar scene proyek:", scenes[0], "+", hands[0])
    main = (root / scenes[0]).read_text(encoding="utf-8-sig", errors="replace")
    for key, expected in (("remoteHost", "127.0.0.1"), ("listenPort", "5052"), ("commandPort", "5053")):
        values = re.findall(r"(?m)^\s*" + key + r":[ \t]*([^\n]+)", main)
        if values:
            require(expected in [v.strip().strip("\"'") for v in values],
                    f"Periksa _Managers > UdpGestureReceiver: {key} seharusnya {expected}. Build ulang.")


def check_ai(folder):
    for name in ("run_pipeline.py", "camera_manager.py", "data_sender.py",
                 "gesture_detection.py", "gesture_utils.py", "hand_lightning.py", *WEIGHTS):
        src = folder / name
        require(src.is_file() and src.stat().st_size, f"File tidak ada/kosong: {src}")
        with src.open("rb") as f:
            require(not f.read(96).startswith(b"version https://git-lfs.github.com/spec/"),
                    f"Ini hanya pointer Git LFS, unduh dulu file aslinya: {src}")
    pipeline = (folder / "run_pipeline.py").read_text(encoding="utf-8-sig")
    require("CameraManager" in pipeline and "def main(" in pipeline,
            "Gunakan run_pipeline.py desktop dua lapis dengan CameraManager dan main(), bukan versi mobile/lama.")
    adapter = (folder / "camera_manager.py").read_text(encoding="utf-8-sig")
    require("BisindoSensor640_v1" in adapter, "Versi camera_manager.py berbeda. Cek kecocokan WebCamTexture.")


def player_name(folder):
    apps = [p for p in folder.glob("*.exe") if (folder / (p.stem + "_Data")).is_dir()]
    require(len(apps) == 1 and (folder / "UnityPlayer.dll").is_file(),
            f"Build Unity belum lengkap atau lebih dari satu. Build Windows ke folder khusus: {folder}\\BISINDO.exe")
    app = apps[0]
    with app.open("rb") as f:
        f.seek(60)
        offset = int.from_bytes(f.read(4), "little")
        f.seek(offset)
        require(f.read(6) == b"PE\0\0\x64\x86", "Pilih Architecture x86_64 di Unity, lalu Build ulang.")
    require((folder / (app.stem + "_Data") / "globalgamemanagers").is_file(),
            "Data Unity tidak lengkap. Gunakan hasil build Windows asli.")
    return app.name


# Unity disertakan sebagai DATA utuh. Jangan biarkan pemindai dependensi
# Python mengubah nama/lokasi DLL Unity, assembly Mono, atau plugin native.
def unity_files(folder, exe):
    roots = [folder / exe, folder / (Path(exe).stem + "_Data"), folder / "MonoBleedingEdge",
             folder / "D3D12", folder / "UnityCrashHandler64.exe"]
    roots.extend(sorted(folder.glob("*.dll")))
    files = []
    for base in roots:
        for src in (sorted(base.rglob("*")) if base.is_dir() else [base]):
            if src.is_file() and src.suffix.lower() not in (".pdb", ".ilk"):
                dest = (Path("Unity") / src.relative_to(folder)).as_posix()
                files.append((dest, str(src), "DATA"))
    return files


LAUNCHER = r'''
import multiprocessing as mp
import os
import sys
from pathlib import Path
import subprocess
import traceback
import time

FROZEN = getattr(sys, "frozen", False)
BASE = Path(sys._MEIPASS) if FROZEN else Path(__file__).resolve().parent
UNITY = BASE / "Unity" if FROZEN else Path(__WINDOWS__)
TRACK = BASE if FROZEN else Path(__TRACKING__)
PLAYER = UNITY / __PLAYER__
LOG = Path(os.environ.get("LOCALAPPDATA", str(Path.home()))) / "BISINDO"


def output(name):
    LOG.mkdir(parents=True, exist_ok=True)
    sys.stdout = sys.stderr = (LOG / name).open("w", encoding="utf-8", buffering=1)


def alert(msg):
    import ctypes
    ctypes.windll.user32.MessageBoxW(None, str(msg), "BISINDO", 0x10010)


def load_pipeline():
    os.chdir(TRACK)
    if not FROZEN:
        sys.dont_write_bytecode = True
        sys.path.insert(0, str(TRACK))
    import run_pipeline as p
    p.SHOW_PREVIEW = False
    p.UNITY_HOST = "127.0.0.1"
    p.DATA_PORT, p.COMMAND_PORT = 5052, 5053
    return p


def ai_worker(stop):
    output("AI.log")
    try:
        p = load_pipeline()
        # Beri kesempatan pipeline lama menjalankan blok finally saat Unity ditutup.
        original = p.CameraManager
        class LocalCamera(original):
            def read(self):
                if stop.is_set():
                    raise KeyboardInterrupt
                return super().read()
        p.CameraManager = LocalCamera
        p.main()
    except KeyboardInterrupt:
        pass
    except BaseException:
        traceback.print_exc()
        raise


def self_test():
    if not PLAYER.is_file() or not (UNITY / "UnityPlayer.dll").is_file():
        raise FileNotFoundError("Berkas player tidak lengkap.")
    if not (UNITY / (PLAYER.stem + "_Data") / "globalgamemanagers").is_file():
        raise FileNotFoundError("Data Unity tidak lengkap.")
    p = load_pipeline()
    static = p.load_static_model()
    motion = p.load_motion_bundle()
    if motion is None:
        raise ValueError("Model gerakan tidak cocok dengan kode deteksi.")
    p.Detector(static, motion)
    p.LightingAgent()
    with p.vision.HandLandmarker.create_from_options(p.create_hand_options()):
        print("OK: data Unity, model statis, model gerak dan MediaPipe.")


def start_player():
    env = os.environ.copy()
    if FROZEN:
        import ctypes
        set_dll = ctypes.windll.kernel32.SetDllDirectoryW
        set_dll.argtypes = [ctypes.c_wchar_p]
        prefix = os.path.normcase(str(BASE)) + os.sep
        env["PATH"] = os.pathsep.join(item for item in env.get("PATH", "").split(os.pathsep)
                                     if not (os.path.normcase(item) + os.sep).startswith(prefix))
        if not set_dll(None):
            raise ctypes.WinError()
    try:
        return subprocess.Popen([str(PLAYER), "-logFile", str(LOG / "Unity.log")],
                                cwd=str(UNITY), env=env)
    finally:
        if FROZEN:
            set_dll(str(BASE))


def run():
    import socket
    for port in (5052, 5053):
        try:
            with socket.socket(socket.AF_INET, socket.SOCK_DGRAM) as s:
                s.bind(("127.0.0.1", port))
        except OSError as exc:
            raise RuntimeError(f"Port {port} sedang dipakai. Tutup Play Mode, pipeline lama atau BISINDO lain.") from exc
    stop = mp.Event()
    worker = mp.Process(target=ai_worker, args=(stop,), name="DeteksiBISINDO")
    worker.start()
    try:
        game = start_player()
        reported = False
        while game.poll() is None:
            if not reported and not worker.is_alive():
                reported = True
                alert("Deteksi berhenti. Periksa " + str(LOG / "AI.log") + "\nTutup aplikasi sebelum mencoba lagi.")
            time.sleep(0.35)
        if game.returncode != 0:
            raise RuntimeError("Unity berhenti dengan kode %s. Cek %s" % (game.returncode, LOG / "Unity.log"))
        if reported:
            raise SystemExit(1)
    finally:
        stop.set()
        worker.join(4)
        if worker.is_alive():
            worker.terminate()
            worker.join(4)


if __name__ == "__main__":
    mp.freeze_support()
    testing = "--cek-internal" in sys.argv
    try:
        output("Cek.log" if testing else "Launcher.log")
        if testing:
            self_test()
        else:
            run()
    except Exception as exc:
        traceback.print_exc()
        if not testing:
            alert(str(exc) + "\nLog: " + str(LOG))
        sys.exit(1)
'''

SPEC = r'''
from PyInstaller.utils.hooks import collect_all, copy_metadata

mp_data, mp_libs, mp_imports = collect_all("mediapipe")
weights = __WEIGHTS__
hidden = ["sklearn.svm._classes", "sklearn.svm._libsvm", "sklearn.preprocessing._data",
          "sklearn.pipeline", "sklearn.utils._cython_blas", "sklearn.utils._weight_vector"]
a = Analysis([__LAUNCHER__], pathex=[__TRACKING__], binaries=mp_libs,
             datas=mp_data + copy_metadata("mediapipe") + weights,
             hiddenimports=mp_imports + hidden,
             excludes=["tensorflow", "torch", "jax", "jaxlib", "IPython", "pytest"])
pyz = PYZ(a.pure)
unity = __UNITY_FILES__
exe = EXE(pyz, a.scripts, a.binaries, a.datas, unity, [],
          name="BISINDO", console=False, upx=False, strip=False, debug=False)
'''


def make_launcher(win, ai, name):
    return (LAUNCHER.replace("__WINDOWS__", repr(str(win)))
            .replace("__TRACKING__", repr(str(ai))).replace("__PLAYER__", repr(name)))


def make_spec(launcher, ai, files):
    weights = [(str(ai / f), str(Path(f).parent)) for f in WEIGHTS]
    return (SPEC.replace("__WEIGHTS__", repr(weights)).replace("__LAUNCHER__", repr(str(launcher)))
            .replace("__TRACKING__", repr(str(ai))).replace("__UNITY_FILES__", repr(files)))


def build(test_only):
    require(os.name == "nt" and struct.calcsize("P") == 8, "Gunakan Windows dan Python x64 di laptop.")
    print("Python:", sys.executable, flush=True)
    check_scenes(ROOT)
    check_ai(AI)
    name = player_name(WIN)
    missing = [x for x in ("cv2", "sklearn", "numpy", "joblib", "mediapipe", "scipy")
               if importlib.util.find_spec(x) is None]
    require(not missing, "Aktifkan environment Python untuk deteksi. Modul belum ada: " + ", ".join(missing))
    if not test_only:
        require(importlib.util.find_spec("PyInstaller") is not None,
                'Jalankan: python -m pip install "pyinstaller>=6.10,<7"')
    with tempfile.TemporaryDirectory(prefix="BisindoBuild-") as tmp:
        tmp = Path(tmp)
        launcher = tmp / "local_bisindo.py"
        launcher.write_text(make_launcher(WIN, AI, name), encoding="utf-8")
        if test_only:
            print("Membuka Unity + AI lokal. Tutup jendela Unity untuk mengakhiri uji.", flush=True)
            result = subprocess.run([sys.executable, "-B", str(launcher)], cwd=tmp)
            require(result.returncode == 0, r"Uji belum berhasil. Periksa %LOCALAPPDATA%\BISINDO sebelum mengemas.")
            return
        files = unity_files(WIN, name)
        print(f"Mengemas {len(files)} berkas Unity + AI. Harap tunggu...", flush=True)
        spec = tmp / "BISINDO.spec"
        spec.write_text(make_spec(launcher, AI, files), encoding="utf-8")
        subprocess.run([sys.executable, "-m", "PyInstaller", "--noconfirm", "--log-level", "WARN",
                        "--workpath", str(tmp / "work"), "--distpath", str(tmp / "dist"), str(spec)],
                       cwd=tmp, check=True)
        built = tmp / "dist" / "BISINDO.exe"
        print("Memeriksa model dan MediaPipe dari dalam EXE...", flush=True)
        result = subprocess.run([str(built), "--cek-internal"], cwd=tmp, timeout=360)
        if result.returncode:
            log = Path(os.environ["LOCALAPPDATA"]) / "BISINDO" / "Cek.log"
            if log.is_file():
                print(log.read_text(encoding="utf-8", errors="replace")[-1800:])
            raise RuntimeError(f"EXE gagal cek internal. Periksa {log}. Rilis lama tidak diganti.")
        RELEASE.mkdir(exist_ok=True)
        dest = RELEASE / "BISINDO.exe"
        with tempfile.TemporaryDirectory(dir=RELEASE) as staging:
            staged = Path(staging) / dest.name
            shutil.copyfile(built, staged)
            os.replace(staged, dest)
        print("Selesai. Uji kamera dan panduan 3D sebelum membagikan:", dest)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--uji", action="store_true", help="Uji player dan Python tanpa mengemas.")
    args = parser.parse_args()
    try:
        build(args.uji)
    except (RuntimeError, OSError, subprocess.SubprocessError) as error:
        print("\nGAGAL:", error, file=sys.stderr)
        sys.exit(1)
