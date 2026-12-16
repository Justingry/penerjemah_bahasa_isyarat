using UnityEngine;
using TMPro;
using UnityEngine.UI;

namespace SignTranslator.UI
{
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

        [Header("Tema Kelompok 5")]
        [SerializeField]
        private Color themeColor =
            new Color32(46, 134, 193, 255);

        [Header("Posisi Panel")]
        [SerializeField] private float posisiX = 0.84f;
        [SerializeField] private float posisiY = 0.65f;
        [SerializeField] private float jarak = 1.3f;

        private Camera mainCamera;
        private CanvasGroup canvasGroup;

        private void Awake()
        {
            if (cameraTransform != null)
                mainCamera = cameraTransform.GetComponent<Camera>();

            if (mainCamera == null)
                mainCamera = Camera.main;

            canvasGroup = GetComponent<CanvasGroup>();

            // Pastikan panel selalu terlihat.
            if (canvasGroup != null)
            {
                canvasGroup.alpha = 1f;
            }

            ApplyTheme();

            ShowLowLightWarning(false);
            ShowRepeatGesturePrompt(false);

            SetTranslationResult("-", 0f);
        }

        private void ApplyTheme()
        {
            if (panelBackground != null)
            {
                panelBackground.color =
                    new Color32(13, 32, 48, 225);
            }

            if (accentBar != null)
            {
                accentBar.color = themeColor;
            }
        }

        private void LateUpdate()
        {
            if (mainCamera == null)
                return;

            Vector3 position =
                mainCamera.ViewportToWorldPoint(
                    new Vector3(posisiX, posisiY, jarak)
                );

            transform.position = position;

            transform.rotation =
                mainCamera.transform.rotation;
        }

        public void SetVisible(bool visible)
        {
            // Panel tetap terlihat meskipun
            // belum ada gestur terdeteksi.
            if (canvasGroup != null)
            {
                canvasGroup.alpha = 1f;
            }

            if (!visible)
            {
                SetTranslationResult("-", 0f);
            }
        }

        public void SetTranslationResult(
            string resultText,
            float confidence01)
        {
            confidence01 = Mathf.Clamp01(confidence01);

            if (translationText != null)
            {
                translationText.text = resultText;
            }

            if (confidenceText != null)
            {
                confidenceText.text =
                    $"Confidence: {confidence01 * 100f:0}%";
            }

            if (confidenceFillBar != null)
            {
                confidenceFillBar.fillAmount =
                    confidence01;

                if (confidence01 >= 0.85f)
                {
                    confidenceFillBar.color =
                        new Color32(46, 204, 113, 255);
                }
                else if (confidence01 >= 0.60f)
                {
                    confidenceFillBar.color =
                        new Color32(255, 193, 7, 255);
                }
                else
                {
                    confidenceFillBar.color =
                        new Color32(231, 76, 60, 255);
                }
            }
        }

        public void ShowLowLightWarning(bool show)
        {
            if (lowLightWarning != null)
                lowLightWarning.SetActive(show);
        }

        public void ShowRepeatGesturePrompt(bool show)
        {
            if (repeatGesturePrompt != null)
                repeatGesturePrompt.SetActive(show);
        }
    }
}