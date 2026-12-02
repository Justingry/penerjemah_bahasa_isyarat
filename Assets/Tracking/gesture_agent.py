"""Agen cerdas keputusan gestur (Issue #9). Logika murni, tanpa kamera."""
import time
from dataclasses import dataclass


@dataclass
class AgentConfig:
    conf_on: float = 0.80        # ambang naik: boleh mengunci label
    conf_off: float = 0.60       # ambang turun: label lama dilepas (histeresis)
    min_margin: float = 0.25     # selisih skor top-1 dan top-2
    confirm_frames: int = 5      # pengamatan berturut-turut
    min_hold_s: float = 0.6      # jeda minimum sebelum label boleh berganti
    hand_lost_s: float = 0.5     # tangan hilang selama ini -> HAND_LOST
    uncertain_s: float = 1.5     # ragu selama ini -> minta ulangi gestur
    light_penalty: float = 0.7   # pengali confidence saat cahaya buruk


MESSAGES = {
    "IDLE": "Tangan tidak terdeteksi, arahkan tangan ke kamera",
    "SEARCHING": "Membaca gestur...",
    "CONFIRMING": "Tahan gestur sebentar...",
    "CONFIRMED": "",
    "UNCERTAIN": "Gestur tidak jelas, ulangi dan perbaiki gestur",
    "CANCELLED": "Terjemahan dibatalkan",
}
LIGHT_MESSAGES = {
    "LIGHT_DARK": "Terlalu gelap, tambah cahaya",
    "LIGHT_BRIGHT": "Terlalu terang, kurangi cahaya",
}


class GestureAgent:
    def __init__(self, cfg=None):
        self.cfg = cfg or AgentConfig()
        self.locked, self.locked_at = None, 0.0
        self.cand, self.cand_n = None, 0
        self.last_seen = None
        self.low_since = None
        self.blocked = None
        self._cancel_flag = False

    def cancel(self):
        """Dipanggil saat pengguna membatalkan hasil terjemahan."""
        if self.locked:
            self.blocked = self.locked
        self.locked = None
        self.cand, self.cand_n, self.low_since = None, 0, None
        self._cancel_flag = True

    def _count(self, label):
        if label == self.cand:
            self.cand_n += 1
        else:
            self.cand, self.cand_n = label, 1

    def _out(self, status, label, conf, margin, new, warnings):
        if self._cancel_flag:
            status, self._cancel_flag = "CANCELLED", False
        light = [LIGHT_MESSAGES[w] for w in warnings if w in LIGHT_MESSAGES]
        msg = light[0] if light and status != "CONFIRMED" else MESSAGES[status]
        return {"status": status, "label": label, "new_label": new,
                "confidence": round(conf, 3), "margin": round(margin, 3),
                "warnings": warnings, "message": msg}

    def step(self, scores, hand_score=1.0, light_state="CUKUP", now=None):
        """scores: {label: probabilitas} dari klasifikasi, atau None/{} jika tangan tidak ada."""
        c = self.cfg
        now = time.time() if now is None else now
        if self.last_seen is None:
            self.last_seen = now

        warnings = []
        if light_state == "GELAP":
            warnings.append("LIGHT_DARK")
        elif light_state == "TERLALU_TERANG":
            warnings.append("LIGHT_BRIGHT")
        lf = c.light_penalty if warnings else 1.0

        # (5) pelacakan terputus
        if not scores:
            if now - self.last_seen >= c.hand_lost_s:
                self.locked = self.cand = self.blocked = None
                self.cand_n, self.low_since = 0, None
                return self._out("IDLE", None, 0.0, 0.0, False, warnings + ["HAND_LOST"])
            state = "CONFIRMED" if self.locked else "SEARCHING"
            return self._out(state, self.locked, 0.0, 0.0, False, warnings)
        self.last_seen = now

        ranked = sorted(scores.items(), key=lambda kv: kv[1], reverse=True)
        top, p1 = ranked[0]
        p2 = ranked[1][1] if len(ranked) > 1 else 0.0
        conf = p1 * hand_score * lf                      # (1) confidence dari data asli
        margin = p1 - p2
        strong = conf >= c.conf_on and margin >= c.min_margin   # (2) batas bertindak

        # (4) label yang baru dibatalkan tidak langsung dikunci lagi
        if self.blocked is not None:
            if top == self.blocked:
                return self._out("SEARCHING", None, conf, margin, False, warnings)
            self.blocked = None

        if self.locked:
            # (3) histeresis: ganti label butuh ambang naik + N frame + jeda minimum
            if top != self.locked and strong and now - self.locked_at >= c.min_hold_s:
                self._count(top)
                if self.cand_n >= c.confirm_frames:
                    self.locked, self.locked_at = top, now
                    self.cand, self.cand_n, self.low_since = None, 0, None
                    return self._out("CONFIRMED", self.locked, conf, margin, True, warnings)
            else:
                self.cand, self.cand_n = None, 0
            # label lama baru dilepas jika skornya turun di bawah ambang turun
            own = scores.get(self.locked, 0.0) * hand_score * lf
            if own >= c.conf_off:
                self.low_since = None
            else:
                if self.low_since is None:
                    self.low_since = now
                if now - self.low_since >= c.uncertain_s:
                    self.locked, self.low_since = None, None
                    return self._out("UNCERTAIN", None, conf, margin, False,
                                     warnings + ["LOW_CONFIDENCE"])
            return self._out("CONFIRMED", self.locked, conf, margin, False, warnings)

        # belum ada label terkunci
        if strong:
            self.low_since = None
            self._count(top)
            if self.cand_n >= c.confirm_frames:
                self.locked, self.locked_at = top, now
                self.cand, self.cand_n = None, 0
                return self._out("CONFIRMED", self.locked, conf, margin, True, warnings)
            return self._out("CONFIRMING", None, conf, margin, False, warnings)

        self.cand, self.cand_n = None, 0
        if self.low_since is None:
            self.low_since = now
        if now - self.low_since >= c.uncertain_s:        # (4) gagal/ragu
            return self._out("UNCERTAIN", None, conf, margin, False,
                             warnings + ["LOW_CONFIDENCE"])
        return self._out("SEARCHING", None, conf, margin, False, warnings)