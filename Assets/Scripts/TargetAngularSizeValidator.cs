using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace SignTranslator.Validation
{
    /// <summary>
    /// Menghitung sudut pandang (angular size) setiap sasaran interaktif
    /// (tombol/target) dari posisi kamera, lalu memastikan ukuran TERKECIL
    /// >= 2 derajat sesuai syarat 4.4 & 5.2.
    ///
    /// Rumus: angle = 2 * atan( (ukuran/2) / jarak ) dalam derajat.
    /// "Ukuran" diambil dari sisi TERKECIL target (lebar atau tinggi) supaya
    /// hasil yang disimpan adalah kondisi terburuk (worst-case), sesuai
    /// permintaan checklist "ukuran terkecilnya >= 2 derajat".
    /// </summary>
    public static class TargetAngularSizeValidator
    {
        public struct Result
        {
            public string targetName;
            public float distanceMeters;
            public float sizeMeters;
            public float angleDegrees;
            public bool passes;
        }

        /// <param name="targets">Semua Transform sasaran yang perlu divalidasi.</param>
        /// <param name="sizesMeters">Ukuran fisik terkecil tiap target (lebar/tinggi, mana yang lebih kecil), dalam meter.</param>
        public static List<Result> ValidateAll(Camera cam, Transform[] targets, float[] sizesMeters, float minDegrees = 2f)
        {
            var results = new List<Result>();
            for (int i = 0; i < targets.Length; i++)
            {
                if (targets[i] == null) continue;

                float distance = Vector3.Distance(cam.transform.position, targets[i].position);
                float size = sizesMeters[i];
                float angle = 2f * Mathf.Atan((size * 0.5f) / distance) * Mathf.Rad2Deg;

                results.Add(new Result
                {
                    targetName = targets[i].name,
                    distanceMeters = distance,
                    sizeMeters = size,
                    angleDegrees = angle,
                    passes = angle >= minDegrees
                });
            }
            return results;
        }

        /// <summary>
        /// Menyimpan hasil perhitungan ke CSV untuk dilampirkan di laporan,
        /// sesuai permintaan checklist "simpan perhitungannya untuk laporan".
        /// </summary>
        public static string SaveReport(List<Result> results, string fileName = "laporan_sudut_sasaran.csv")
        {
            var sb = new StringBuilder();
            sb.AppendLine("Nama Target,Jarak (m),Ukuran (m),Sudut (derajat),Status");
            foreach (var r in results)
            {
                sb.AppendLine($"{r.targetName},{r.distanceMeters:0.000},{r.sizeMeters:0.000},{r.angleDegrees:0.00},{(r.passes ? "LOLOS" : "GAGAL")}");
            }

            string path = Path.Combine(Application.persistentDataPath, fileName);
            File.WriteAllText(path, sb.ToString());
            Debug.Log($"[TargetAngularSizeValidator] Laporan disimpan di: {path}");
            return path;
        }
    }
}
