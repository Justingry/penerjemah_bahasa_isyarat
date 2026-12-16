# Lapis Kecerdasan (Python) — Kontrak Data

Proses Python terpisah dari Unity. Komunikasi lewat UDP localhost, JSON UTF-8.

## Masukan agen (per frame) — GestureAgent.step()
| Field | Tipe | Arti |
|---|---|---|
| scores | {label: float 0-1} atau null | Probabilitas tiap gestur dari klasifikasi; null jika tangan tidak ada |
| hand_score | float 0-1 | Skor deteksi tangan MediaPipe |
| light_state | GELAP / CUKUP / TERLALU_TERANG | Dari agen pencahayaan |

## Keluaran agen → Unity (UDP 127.0.0.1:5052)
| Field | Tipe | Arti |
|---|---|---|
| status | IDLE/SEARCHING/CONFIRMING/CONFIRMED/UNCERTAIN/CANCELLED | Keadaan keputusan |
| label | string atau null | Gestur terkunci; null jika belum yakin |
| new_label | bool | true sekali saat label baru terkunci (picu teks + suara) |
| confidence | float 0-1 | prob. top-1 × skor tangan × faktor cahaya |
| margin | float 0-1 | selisih skor top-1 dan top-2 |
| warnings | [string] | HAND_LOST, LIGHT_DARK, LIGHT_BRIGHT, LOW_CONFIDENCE |
| message | string | Teks siap tampil di UI |
| suggest_fallback | bool | true jika masalah berlangsung lama, sorot input manual |

## Masukan dari Unity → Python (UDP 127.0.0.1:5053)
| Pesan | Efek |
|---|---|
| CANCEL | Membatalkan label terakhir (agent.cancel()) |

## Batas bertindak (default, dapat diubah di AgentConfig)
Confidence ≥ 0,80 dan selisih ≥ 0,25 selama 5 frame berturut-turut untuk mengunci;
dilepas jika turun di bawah 0,60 selama 1,5 detik; label baru butuh jeda ≥ 0,6 detik.