using UnityEngine;

namespace SignTranslator.UI
{
    public class MainSceneTriggerBridge : MonoBehaviour
    {
        [Header("Sumber AI")]
        [SerializeField]
        private UdpGestureReceiver receiver;

        [Header("Panel Panduan 3D")]
        [SerializeField]
        private TranslationPanelUI panel;

        [SerializeField]
        private GestureGuide3DPanel guide;

        [Header("Pengaturan")]
        [SerializeField]
        private float displayDuration = 5f;

        [SerializeField]
        private bool showDebugLog = true;

        private string currentLabel = "";
        private float lastDetectionTime;
        private bool isShowing;

        private void Awake()
        {
            if (receiver == null)
            {
                receiver =
                    FindObjectOfType<UdpGestureReceiver>();
            }

            if (panel == null)
            {
                panel =
                    FindObjectOfType<TranslationPanelUI>(true);
            }

            if (guide == null)
            {
                guide =
                    FindObjectOfType<GestureGuide3DPanel>(true);
            }
        }

        private void OnEnable()
        {
            if (receiver != null)
            {
                receiver.onPacketReceived.AddListener(
                    HandlePacket
                );
            }
            else
            {
                Debug.LogError(
                    "[Guide3D] Receiver belum terpasang."
                );
            }
        }

        private void Start()
        {
            HideGuide();

            if (panel == null)
            {
                Debug.LogError(
                    "[Guide3D] TranslationPanelUI tidak ditemukan."
                );
            }

            if (guide == null)
            {
                Debug.LogError(
                    "[Guide3D] GestureGuide3DPanel tidak ditemukan."
                );
            }
        }

        private void OnDisable()
        {
            if (receiver != null)
            {
                receiver.onPacketReceived.RemoveListener(
                    HandlePacket
                );
            }
        }

        private void Update()
        {
            if (!isShowing)
                return;

            if (Time.unscaledTime - lastDetectionTime
                >= displayDuration)
            {
                HideGuide();
            }
        }

        private void HandlePacket(AgentPacket pkt)
        {
            if (pkt == null || panel == null || guide == null)
                return;

            if (pkt.status == "CANCELLED")
            {
                HideGuide();
                return;
            }

            string label =
                (pkt.label ?? "").Trim().ToUpperInvariant();

            // Trigger sama dengan LetterSpawner.
            if (pkt.new_label &&
                !string.IsNullOrEmpty(label))
            {
                if (showDebugLog)
                {
                    Debug.Log(
                        $"[Guide3D] Trigger diterima: {label}"
                    );
                }

                bool success = guide.TryShowLetter(label);

                if (!success)
                {
                    HideGuide();
                    return;
                }

                currentLabel = label;
                lastDetectionTime = Time.unscaledTime;
                isShowing = true;

                panel.SetTranslationResult(
                    label,
                    pkt.confidence
                );

                panel.SetVisible(true);

                return;
            }

            // Perbarui confidence tanpa membuat model baru.
            if (isShowing &&
                label == currentLabel &&
                pkt.status == "CONFIRMED")
            {
                panel.SetTranslationResult(
                    label,
                    pkt.confidence
                );

                lastDetectionTime = Time.unscaledTime;
            }
        }

        private void HideGuide()
        {
            isShowing = false;
            currentLabel = "";

            if (panel != null)
            {
                panel.SetVisible(false);
            }

            if (guide != null)
            {
                guide.Clear();
            }
        }
    }
}