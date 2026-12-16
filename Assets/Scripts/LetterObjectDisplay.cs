using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace SignTranslator.Objects
{
    /// <summary>
    /// Memicu tampilan objek balok huruf 3D saat satu huruf berhasil dikenali
    /// dari modul isyarat tubuh, dan menyusunnya berjajar menjadi rangkaian kata
    /// (issue [Fitur Pilihan] Objek Balok Huruf 3D & Penyusunan Kata Interaktif).
    /// </summary>
    public class LetterObjectDisplay : MonoBehaviour
    {
        [System.Serializable]
        public class LetterMapping
        {
            public string letter;           // huruf, mis. "A"
            public GameObject objectPrefab; // prefab balok huruf 3D untuk huruf ini
        }

        [Header("Pemetaan Huruf -> Objek 3D")]
        [SerializeField] private LetterMapping[] letterMappings;

        [Header("Penyusunan Kata")]
        [SerializeField] private Transform wordRowParent; // tempat balok disusun berjajar
        [SerializeField] private float spacingBetweenLetters = 0.12f;

        private readonly List<GameObject> spawnedLetters = new List<GameObject>();

        /// <summary>
        /// Panggil ini setiap satu huruf baru terdeteksi dengan confidence yang
        /// sudah lolos ambang. Bisa dipanggil langsung dari modul kecerdasan,
        /// atau ditambahkan sebagai baris tambahan di dalam
        /// TranslationPanelUI.SetTranslationResult() yang sudah ada.
        /// </summary>
        public void OnLetterRecognized(string letter)
        {
            var mapping = FindMapping(letter);
            if (mapping == null || mapping.objectPrefab == null)
            {
                Debug.LogWarning($"[LetterObjectDisplay] Tidak ada objek 3D untuk huruf '{letter}'.");
                return;
            }

            SpawnLetterObject(mapping.objectPrefab);
        }

        private LetterMapping FindMapping(string letter)
        {
            foreach (var m in letterMappings)
            {
                if (string.Equals(m.letter, letter, System.StringComparison.OrdinalIgnoreCase))
                    return m;
            }
            return null;
        }

        private void SpawnLetterObject(GameObject prefab)
        {
            Vector3 spawnPos = wordRowParent != null
                ? wordRowParent.position + wordRowParent.right * (spacingBetweenLetters * spawnedLetters.Count)
                : transform.position;

            GameObject instance = Instantiate(prefab, spawnPos, Quaternion.identity,
                wordRowParent != null ? wordRowParent : transform);

            spawnedLetters.Add(instance);
            StartCoroutine(PulseScale(instance.transform));
        }

        /// <summary>Animasi kecil saat objek muncul, supaya tidak muncul mendadak kaku.</summary>
        private IEnumerator PulseScale(Transform target)
        {
            Vector3 fullScale = target.localScale;
            target.localScale = Vector3.zero;

            float t = 0f;
            const float duration = 0.25f;
            while (t < duration)
            {
                t += Time.deltaTime;
                target.localScale = Vector3.Lerp(Vector3.zero, fullScale, t / duration);
                yield return null;
            }
            target.localScale = fullScale;
        }

        /// <summary>Hapus seluruh balok huruf yang sudah tersusun, mis. saat mulai kata baru.</summary>
        public void ClearWord()
        {
            foreach (var obj in spawnedLetters)
            {
                if (obj != null) Destroy(obj);
            }
            spawnedLetters.Clear();
        }
    }
}
