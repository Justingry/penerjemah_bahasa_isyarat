using System.Collections;
using UnityEngine;

namespace SignTranslator.Validation
{
    /// <summary>
    /// Pemanggil TargetAngularSizeValidator (issue #15: hitung sudut pandang
    /// seluruh sasaran pilih, pastikan sisi terkecil >= 2 derajat, simpan untuk laporan).
    ///
    /// Ukuran tiap sasaran dibaca otomatis dari RectTransform (sisi terkecil,
    /// dalam meter dunia), jadi tidak perlu mengetik ukuran manual.
    /// Jarak dihitung dari kamera ke pusat sasaran saat Play Mode.
    /// </summary>
    public class TargetAngularSizeRunner : MonoBehaviour
    {
        [SerializeField] private Camera viewerCamera;

        [Tooltip("Semua tombol/sasaran pilih yang dipakai pengguna.")]
        [SerializeField] private RectTransform[] targets;

        [SerializeField] private float minDegrees = 2f;
        [SerializeField] private bool runOnStart = true;
        [SerializeField] private float startDelaySeconds = 1f;

        private IEnumerator Start()
        {
            if (!runOnStart) yield break;
            // Tunggu sebentar supaya panel body-locked sudah menempati posisinya.
            yield return new WaitForSeconds(startDelaySeconds);
            HitungSekarang();
        }

        [ContextMenu("Hitung Sekarang")]
        public void HitungSekarang()
        {
            if (viewerCamera == null) viewerCamera = Camera.main;

            if (viewerCamera == null || targets == null || targets.Length == 0)
            {
                Debug.LogWarning("[TargetAngularSizeRunner] Kamera atau daftar sasaran kosong. Isi 'Viewer Camera' dan 'Targets' di Inspector.");
                return;
            }

            var transforms = new Transform[targets.Length];
            var sizes = new float[targets.Length];
            for (int i = 0; i < targets.Length; i++)
            {
                transforms[i] = targets[i];
                sizes[i] = targets[i] != null ? SmallestSideMeters(targets[i]) : 0f;
            }

            var results = TargetAngularSizeValidator.ValidateAll(viewerCamera, transforms, sizes, minDegrees);

            int pass = 0;
            float smallestAngle = float.MaxValue;
            foreach (var r in results)
            {
                if (r.passes) pass++;
                if (r.angleDegrees < smallestAngle) smallestAngle = r.angleDegrees;
                Debug.Log($"[Sudut Sasaran] {r.targetName}: jarak {r.distanceMeters:0.000} m, ukuran {r.sizeMeters:0.000} m, sudut {r.angleDegrees:0.00} derajat -> {(r.passes ? "LOLOS" : "GAGAL")}");
            }

            string path = TargetAngularSizeValidator.SaveReport(results);
            Debug.Log($"[Sudut Sasaran] Ringkasan: {pass} dari {results.Count} lolos, sudut terkecil {smallestAngle:0.00} derajat (syarat >= {minDegrees} derajat). Laporan CSV: {path}");
        }

        /// <summary>Sisi terkecil (lebar atau tinggi) sasaran dalam meter dunia.</summary>
        private static float SmallestSideMeters(RectTransform rt)
        {
            var corners = new Vector3[4];
            rt.GetWorldCorners(corners); // 0 kiri-bawah, 1 kiri-atas, 2 kanan-atas, 3 kanan-bawah
            float width = Vector3.Distance(corners[0], corners[3]);
            float height = Vector3.Distance(corners[0], corners[1]);
            return Mathf.Min(width, height);
        }
    }
}
