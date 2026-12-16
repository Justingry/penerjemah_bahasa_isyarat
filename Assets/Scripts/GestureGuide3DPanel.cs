using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace SignTranslator.UI
{
    /// <summary>
    /// Panel "Panduan Gestur 3D": menampilkan model 3D contoh gestur untuk huruf
    /// yang sedang dikenali.
    ///
    /// Cara kerja: model ditaruh di "panggung" kecil yang letaknya jauh dari adegan
    /// utama. Sebuah kamera khusus memotretnya ke RenderTexture, lalu RenderTexture itu
    /// ditampilkan di RawImage pada panel body-locked. Dengan begitu model 3D tampil
    /// di dalam panel tanpa mengganggu adegan webcam/AR milik tim.
    ///
    /// Model TIDAK dimodifikasi: posisi, rotasi, dan skala disesuaikan lewat daftar
    /// "Models" di Inspector (per huruf), bukan dengan mengubah prefab tim.
    /// </summary>
    public class GestureGuide3DPanel : MonoBehaviour
    {
        [Serializable]
        public class LetterModel
        {
            public string letter;                 // mis. "A"
            public GameObject prefab;             // model/prefab 3D untuk huruf ini
            public Vector3 localPosition = Vector3.zero;
            public Vector3 localEulerAngles = Vector3.zero;
            public float localScale = 1f;         // pengali terhadap skala asli prefab
        }

        [Header("Panggung model")]
        [SerializeField] private Transform modelAnchor;
        [SerializeField] private float rotateSpeedDegPerSecond = 30f;

        [Header("Teks keterangan")]
        [SerializeField] private TMP_Text captionText;
        [SerializeField] private string idleCaption = "Tunjukkan gestur ke kamera";
        [SerializeField] private string captionFormat = "Contoh gestur huruf {0}";
        [SerializeField] private string missingModelCaptionFormat = "Contoh gestur huruf {0} belum tersedia";

        [Header("Pemetaan huruf ke model 3D")]
        [SerializeField] private LetterModel[] models;

        private readonly Dictionary<string, GameObject> spawned =
            new Dictionary<string, GameObject>(StringComparer.OrdinalIgnoreCase);

        private string currentLetter;

        private void Start()
        {
            Clear();
        }

        private void Update()
        {
            // Putar pelan supaya pengguna bisa melihat model dari berbagai sisi.
            if (modelAnchor != null && !string.IsNullOrEmpty(currentLetter))
                modelAnchor.Rotate(0f, rotateSpeedDegPerSecond * Time.deltaTime, 0f, Space.Self);
        }

        /// <summary>Tampilkan model contoh gestur untuk huruf ini.</summary>
        public void ShowLetter(string letter)
        {
            if (string.IsNullOrEmpty(letter))
            {
                Clear();
                return;
            }

            // Huruf sama dengan yang sedang tampil: tidak perlu diulang.
            if (string.Equals(letter, currentLetter, StringComparison.OrdinalIgnoreCase)) return;

            if (modelAnchor == null)
            {
                Debug.LogWarning("[GestureGuide3DPanel] 'Model Anchor' belum diisi di Inspector.");
                return;
            }

            currentLetter = letter;
            HideAll();
            modelAnchor.localRotation = Quaternion.identity; // mulai dari tampak depan

            LetterModel entry = FindEntry(letter);
            if (entry == null || entry.prefab == null)
            {
                SetCaption(string.Format(missingModelCaptionFormat, letter.ToUpperInvariant()));
                return;
            }

            if (!spawned.TryGetValue(entry.letter, out GameObject instance) || instance == null)
            {
                instance = Instantiate(entry.prefab, modelAnchor);
                instance.transform.localPosition = entry.localPosition;
                instance.transform.localEulerAngles = entry.localEulerAngles;
                instance.transform.localScale = entry.prefab.transform.localScale * entry.localScale;
                spawned[entry.letter] = instance;
            }

            instance.SetActive(true);
            SetCaption(string.Format(captionFormat, letter.ToUpperInvariant()));
        }

        /// <summary>Sembunyikan model dan kembali ke keterangan awal.</summary>
        public void Clear()
        {
            currentLetter = null;
            HideAll();
            SetCaption(idleCaption);
        }

        private LetterModel FindEntry(string letter)
        {
            if (models == null) return null;
            foreach (LetterModel m in models)
            {
                if (m == null || string.IsNullOrEmpty(m.letter)) continue;
                if (string.Equals(m.letter.Trim(), letter, StringComparison.OrdinalIgnoreCase))
                    return m;
            }
            return null;
        }

        private void HideAll()
        {
            foreach (KeyValuePair<string, GameObject> kv in spawned)
            {
                if (kv.Value != null) kv.Value.SetActive(false);
            }
        }

        private void SetCaption(string text)
        {
            if (captionText != null) captionText.text = text;
        }
    }
}
