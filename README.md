# Penerjemah BISINDO berbasis Augmented Reality

**Kelompok 5 · UAS AR & VR · Informatika, Fakultas Ilmu Komputer · UPN Veteran Jakarta**

Aplikasi ini mengenali isyarat tangan dari kamera dan menampilkan huruf atau kosakata yang dikenali di atas video langsung. Pengguna dapat melihat tingkat keyakinan model dan, pada versi Windows, membandingkan gerakan mereka dengan contoh tangan 3D.

[Unduh aplikasi di GitHub Releases](https://github.com/Justingry/penerjemah_bahasa_isyarat/releases) · [Panduan Windows](#windows) · [Panduan Android](#android) · [Pemecahan masalah](#pemecahan-masalah)

## Tema kelompok

**Pengenalan Bahasa Isyarat Indonesia (BISINDO) melalui pelacakan tangan dan visualisasi AR.** Proyek ini menggabungkan pelacakan satu atau dua tangan, klasifikasi pose statis dan gerakan dinamis, serta interaksi dengan objek 3D. MediaPipe melacak titik-titik tangan, model klasifikasi mengenali isyarat, dan Unity menampilkan hasilnya.

Aplikasi hanya mengenali kelas yang telah dilatih, seperti huruf A, J, dan Z serta kosakata HALO, NAMA, dan PERKENALKAN. Aplikasi belum menerjemahkan percakapan BISINDO bebas. Angka *confidence* menunjukkan keyakinan model pada satu prediksi, bukan akurasi keseluruhan aplikasi.

## Anggota dan pembagian peran

| Nama | NIM | Peran | Fokus pekerjaan |
| --- | --- | --- | --- |
| Justin Gregory Kurniawan | 2510511170 | Ketua dan integrator | Koordinasi tim, integrasi Unity–Python, dan pengemasan aplikasi |
| Ahmad Daffa Mayasya | 2510511109 | Objek dan animasi | Model tangan 3D dan animasi contoh isyarat |
| Haza Kumara Al Abrar | 2510511131 | Kecerdasan dan pelacakan | Pelacakan tangan dan klasifikasi gestur |
| Ramadhania | 2510511171 | Antarmuka dan interaksi | Tata letak antarmuka, tombol, dan umpan balik pengguna |
| Izhar Hilko | 2510511121 | Kinerja dan optimasi | Pengukuran performa dan optimasi tampilan |
| Ryu Adhi Nugroho | 2510511156 | Lingkungan dan pengujian | Penyiapan lingkungan dan pengujian fungsi aplikasi |

## Pilih versi

| | Windows | Android |
| --- | --- | --- |
| Berkas | `BISINDO.exe` | Berkas `.apk` dan kode pemrosesan di laptop |
| Kamera | Webcam laptop atau PC | Kamera ponsel atau tablet |
| Pemrosesan AI | Sudah dikemas dalam EXE | Python berjalan terpisah di laptop |
| Koneksi saat digunakan | Lokal, tanpa Wi-Fi | Kedua perangkat di Wi-Fi lokal yang sama |

> **Untuk mencoba aplikasi dengan satu perangkat, pilih Windows.** Versi Android menggunakan AR Foundation dan ARCore untuk tampilan AR. Koneksi ke laptop diperlukan untuk pengenalan gestur dalam proyek ini, bukan karena AR Foundation memerlukan PC.

## Windows

### Instalasi

1. Siapkan komputer Windows 64-bit dengan webcam.
2. Buka [GitHub Releases](https://github.com/Justingry/penerjemah_bahasa_isyarat/releases). Di bagian **Assets**, pilih **BISINDO.exe**, bukan *Source code (zip)*.
3. Simpan berkas di folder lokal. Jalankan `BISINDO.exe` dan izinkan akses kamera jika diminta. Tidak perlu memasang Unity Editor atau Python secara terpisah.

### Penggunaan

1. Tutup aplikasi lain yang sedang menggunakan webcam. Jalankan satu salinan aplikasi dan tunggu hingga video kamera tampil.
2. Posisikan tangan di dalam bingkai dengan pencahayaan yang cukup. Untuk isyarat dua tangan, pastikan kedua tangan terlihat seluruhnya.
3. Coba huruf **A** dengan mengikuti contoh pada panel **Panduan 3D**. Pertahankan pose sampai muncul status **Terkonfirmasi**. Untuk isyarat dinamis, ikuti gerakan contoh dari awal hingga akhir.
4. Periksa hasil di bagian bawah layar. Huruf yang dikonfirmasi juga dapat muncul sebagai balok 3D. Gunakan **Batal** untuk membatalkan masukan terakhir atau **Panduan** untuk membaca petunjuk.
5. Tutup jendela aplikasi setelah selesai agar webcam dilepas.

> Jika menjalankan hasil build Unity mentah, `penerjemah_bahasa_isyarat.exe` saja belum tentu memulai AI. Gunakan `BISINDO.exe` dari rilis untuk menjalankan keduanya.

## Android

Siapkan ponsel atau tablet yang mendukung ARCore, laptop Windows dengan Python, serta jaringan Wi-Fi tepercaya yang mengizinkan komunikasi antarperangkat. Dalam mode ini, aplikasi mengirim gambar kamera melalui jaringan lokal ke laptop. Laptop mengirim hasil pengenalan kembali ke Android.

### 1. Pasang APK dan periksa alamat laptop

1. Unduh berkas `.apk` dari **Assets** pada [halaman rilis](https://github.com/Justingry/penerjemah_bahasa_isyarat/releases) jika tersedia. Jika hanya ada EXE, minta APK dari tim. EXE tidak dapat dipasang di Android.
2. Buka APK di Android, pilih **Instal**, lalu izinkan akses kamera saat aplikasi memintanya. Jika diperlukan, pasang atau perbarui **Google Play Services for AR**.
3. Hubungkan laptop dan Android ke Wi-Fi yang sama. Jalankan `ipconfig` di PowerShell dan catat **IPv4 Address** pada adaptor Wi-Fi laptop. Lihat IP Android pada detail jaringan Wi-Fi aktif.
4. Pastikan alamat laptop sesuai dengan konfigurasi APK sebelum menjalankan pengenalan.

> **Penting:** Pada versi proyek ini, alamat tujuan kamera ditentukan oleh kolom **Laptop Ip** pada komponen `ArFoundationLanCamera` di Unity. Mengubah perintah Python saja tidak mengubah alamat yang tersimpan dalam APK. Jika berbeda, minta APK yang sesuai atau ikuti langkah di bawah.

<details>
<summary>Untuk pengembang: menyesuaikan IP dan membuat APK</summary>

1. Buka proyek di Unity 2022.3.62f2 dengan Android Build Support. Buka scene Android `Assets/Scenes/Main Scene 1.unity`.
2. Pilih **XR Origin → Camera Offset → Main Camera**. Pada komponen **Ar Foundation Lan Camera**, isi **Laptop Ip** dengan IPv4 Wi-Fi laptop dan **Camera Port** dengan `5054`.
3. Simpan scene. Di **File → Build Settings**, pilih Android dan gunakan **Switch Platform** jika diperlukan. Pastikan scene Android aktif pada indeks 0, bukan scene webcam Windows.
4. Pilih **Build** untuk membuat APK dengan **Build App Bundle** tidak dicentang. Pasang APK baru di perangkat.

</details>

### 2. Siapkan Python di laptop — satu kali

Unduh kode sumber dari versi yang sesuai dengan APK, lalu ekstrak. Buka PowerShell di folder proyek yang berisi `Assets`. Contoh berikut menggunakan Python 3.11 64-bit dan lingkungan virtual khusus proyek.

```powershell
cd .\Assets\Tracking
py -3.11 -m venv .venv
.\.venv\Scripts\python.exe -m pip install -r requirements_bisindo.txt
```

Pastikan folder tersebut memuat `run_pipeline_mobile.py`, `run_pipeline.py`, `hand_landmarker.task`, `model/gesture_model.joblib`, dan `model/motion_model.joblib`. Jika berkas model tidak tersedia, minta model yang sesuai dari tim sebelum melanjutkan.

### 3. Jalankan setiap kali menggunakan Android

Di PowerShell, dari folder `Assets\Tracking`, jalankan perintah berikut. **Ganti kedua IP contoh** dengan alamat perangkat saat ini. Gunakan IP laptop untuk `--bind` dan IP ponsel atau tablet untuk `--phone`.

```powershell
.\.venv\Scripts\python.exe run_pipeline_mobile.py --bind 192.168.1.12 --phone 192.168.1.6
```

1. Biarkan PowerShell terbuka. Tidak perlu menjalankan `BISINDO.exe` atau menekan Play di Unity Editor.
2. Buka aplikasi di Android dan arahkan kamera ke tangan. Untuk uji awal, minta teman membentuk isyarat di depan kamera belakang.
3. Pastikan label dan indikator keyakinan berubah saat gestur dikenali. Jika gambar yang diterima laptop perlu diperiksa, tambahkan `--preview` di akhir perintah.
4. Setelah selesai, tutup aplikasi Android lalu tekan **Ctrl+C** di PowerShell untuk menghentikan pemrosesan.

**Batasan Android:** Fokus versi ini adalah pengenalan gestur melalui laptop dan tampilan hasil di Android. Respons tombol sentuh, balok huruf jatuh, dan animasi panduan 3D belum sepenuhnya setara dengan versi Windows.

## Pemecahan masalah

| Gejala | Langkah pemeriksaan |
| --- | --- |
| Webcam tersendat atau lampu kamera berkedip | Tutup Unity Editor, aplikasi kamera, dan salinan BISINDO lain. Jalankan satu EXE. Jika berulang, periksa log Windows di bawah. |
| Video tampil, tetapi teks tidak berubah | Di Windows, pastikan yang dibuka adalah EXE rilis. Di Android, periksa apakah Python masih berjalan dan kedua alamat IP sudah benar. |
| Android tidak terhubung | Cocokkan IP laptop dalam APK dengan `--bind`. Periksa apakah jaringan mengizinkan komunikasi antarperangkat. Port bawaan: TCP 5054 untuk gambar, UDP 5052 untuk hasil, dan UDP 5053 untuk perintah batal. |
| Gestur sering tidak dikenali | Tambah pencahayaan dari depan, jauhkan tangan dari tepi gambar, dan pastikan seluruh gerakan terlihat. |

Untuk memeriksa log EXE Windows, tekan **Win+R**, masukkan `%LOCALAPPDATA%\BISINDO`, lalu buka `Unity.log` dan `AI.log` jika tersedia. Saat melaporkan kendala, sertakan versi aplikasi, perangkat, dan langkah yang memicu masalah.
