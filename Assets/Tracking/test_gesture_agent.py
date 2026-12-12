from gesture_agent import GestureAgent

A = {"A": 0.95, "B": 0.03, "C": 0.02}
B = {"A": 0.05, "B": 0.93, "C": 0.02}
AMBIG = {"A": 0.5, "B": 0.45, "C": 0.05}
DT = 0.04


def feed(agent, scores, n, t, **kw):
    out = None
    for _ in range(n):
        out = agent.step(scores, now=t, **kw)
        t += DT
    return out, t


# 1-3: konfirmasi, label dikirim sekali, tidak berkedip
ag = GestureAgent()
news, t = 0, 0.0
for _ in range(10):
    o = ag.step(A, now=t); t += DT; news += o["new_label"]
assert o["label"] == "A" and news == 1
t += 1.0
o = ag.step(B, now=t); t += DT                  # satu frame gangguan
assert o["label"] == "A"
o, t = feed(ag, B, 6, t)                        # berubah sungguhan
assert o["label"] == "B"

# 4: ragu -> minta ulangi gestur
ag = GestureAgent()
o, t = feed(ag, AMBIG, 50, 0.0)
assert o["status"] == "UNCERTAIN" and o["label"] is None

# 5: tracking terputus
ag = GestureAgent()
o, t = feed(ag, A, 10, 0.0)
o, t = feed(ag, None, 20, t)
assert o["status"] == "IDLE" and "HAND_LOST" in o["warnings"] and o["label"] is None

# 5: cahaya buruk menurunkan confidence dan memberi peringatan
ag = GestureAgent()
o, t = feed(ag, A, 10, 0.0, light_state="GELAP")
assert "LIGHT_DARK" in o["warnings"] and o["label"] is None

# 4: pembatalan oleh pengguna
ag = GestureAgent()
o, t = feed(ag, A, 6, 0.0)
assert o["label"] == "A"
ag.cancel()
o, t = feed(ag, A, 1, t)
assert o["status"] == "CANCELLED" and o["label"] is None
o, t = feed(ag, A, 10, t)
assert o["label"] is None                       # tidak langsung terkunci lagi
o, t = feed(ag, B, 6, t)
assert o["label"] == "B"

# 6: jalan lain disarankan setelah masalah berlangsung lama
ag = GestureAgent()
o, t = feed(ag, AMBIG, 25, 0.0)
assert o["suggest_fallback"] is False
o, t = feed(ag, AMBIG, 150, t)
assert o["suggest_fallback"] is True
o, t = feed(ag, A, 8, t)
assert o["suggest_fallback"] is False       # masalah selesai, saran hilang

print("Semua uji lulus")