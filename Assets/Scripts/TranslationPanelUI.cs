using UnityEngine;
using TMPro;
using UnityEngine.UI;
using SignTranslator.Objects;

namespace SignTranslator.UI
{
    /// <summary>
    /// Panel utama untuk menampilkan hasil terjemahan bahasa isyarat.
    /// Memenuhi Komponen 4.4: kerangka penempatan BUKAN head-locked.
    ///
    /// Alasan pemilihan kerangka "body-locked" (bukan world-space statis,
    /// bukan head-locked) -- catat ini untuk dijelaskan saat review:
    /// - Head-locked ditolak karena panel akan selalu menutupi area tangkapan
    ///   kamera/tangan pengguna saat melakukan gestur, dan membuat mata lelah
    ///   karena selalu menempel di tengah pandangan.
    /// - World-space statis ditolak karena pengguna bisa berjalan menjauh dari
    ///   panel sehingga informasi confidence/terjemahan tidak lagi terbaca.
    /// - Body-locked dipilih: panel mengikuti rotasi YAW tubuh/kepala pengguna
    ///   (horizontal) tetapi TIDAK mengikuti PITCH (atas-bawah), dan diposisikan
    ///   agak ke bawah-samping dari garis pandang utama. Dengan begitu panel
    ///   selalu "ada di sekitar" pengguna tanpa pernah menutupi tangan yang
    ///   sedang membentuk gestur di depan dada/wajah.
    /// </summary>
    public class TranslationPanelUI : MonoBehaviour
    {
        [Header("Referensi")]
        [SerializeField] private Transform cameraTransform;
        [SerializeField] private Image panelBackground;
        [SerializeField] private Image accentBar;
        [SerializeField] private TMP_Text translationText;
        [SerializeField] private TMP_Text confidenceText;
        [SerializeField] private Image confidenceFillBar;
        [SerializeField] private GameObject lowLightWarning;
        [SerializeField] private GameObject repeatGesturePrompt;

        [Header("Pemicu Objek 3D (saat huruf dikenali)")]
        [SerializeField] private LetterObjectDisplay letterObjectDisplay;
        [SerializeField] private float letterTriggerConfidenceThreshold = 0.75f;

        [Header("Tema Kelompok 5")]
        [SerializeField] private Color themeColor = new Color32(0x2E, 0x86, 0xC1, 255);

        [Header("Penempatan Body-Locked")]
        [SerializeField] private float followYawSpeed = 4f;
        [SerializeField] private Vector3 bodyLockedOffset = new Vector3(0.35f, -0.25f, 1.1f);

        private float currentYaw;

        private void Start()
        {
            ApplyTheme();
            ShowLowLightWarning(false);
            ShowRepeatGesturePrompt(false);
        }

        private void ApplyTheme()
        {
            if (panelBackground != null)
            {
                var c = themeColor;
                c.a = panelBackground.color.a; // pertahankan transparansi yang sudah diatur desainer
                panelBackground.color = c;
            }
            if (accentBar != null)
            {
                accentBar.color = themeColor;
            }
        }

        private void LateUpdate()
        {
            if (cameraTransform == null) return;

            // Hanya ikuti rotasi horizontal (yaw) kamera, abaikan pitch & roll,
            // supaya panel tidak ikut "menunduk" ke area tangan.
            float targetYaw = cameraTransform.eulerAngles.y;
            currentYaw = Mathf.LerpAngle(currentYaw, targetYaw, Time.deltaTime * followYawSpeed);

            Quaternion yawRotation = Quaternion.Euler(0f, currentYaw, 0f);
            Vector3 basePos = cameraTransform.position + yawRotation * bodyLockedOffset;

            transform.position = basePos;
            transform.rotation = Quaternion.LookRotation(transform.position - cameraTransform.position);
        }

        /// <summary>Dipanggil modul pengenalan gestur setiap ada hasil baru.</summary>
        public void SetTranslationResult(string resultText, float confidence01)
        {
            if (translationText != null) translationText.text = resultText;
            if (confidenceText != null) confidenceText.text = $"Confidence: {confidence01 * 100f:0}%";
            if (confidenceFillBar != null) confidenceFillBar.fillAmount = Mathf.Clamp01(confidence01);

            // Saat hasilnya satu huruf dan confidence-nya sudah lolos ambang,
            // minta LetterObjectDisplay menampilkan balok huruf 3D yang sesuai.
            if (letterObjectDisplay != null
                && confidence01 >= letterTriggerConfidenceThreshold
                && resultText.Length == 1)
            {
                letterObjectDisplay.OnLetterRecognized(resultText);
            }
        }

        /// <summary>Dipanggil saat sensor cahaya/estimasi brightness kamera di bawah ambang batas.</summary>
        public void ShowLowLightWarning(bool show)
        {
            if (lowLightWarning != null) lowLightWarning.SetActive(show);
        }

        /// <summary>Dipanggil saat confidence score terlalu rendah berturut-turut, minta pengguna mengulang gestur.</summary>
        public void ShowRepeatGesturePrompt(bool show)
        {
            if (repeatGesturePrompt != null) repeatGesturePrompt.SetActive(show);
        }
    }
}
