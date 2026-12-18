using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace SignTranslator.Onboarding
{
    /// <summary>
    /// Alur pengenalan (onboarding) untuk pengguna baru, murni VISUAL
    /// (ikon, animasi, panah penunjuk) tanpa instruksi lisan/suara,
    /// sesuai syarat 4.4.
    /// Ditampilkan sekali di sesi pertama (disimpan via PlayerPrefs),
    /// lalu bisa diulang manual lewat tombol bantuan.
    /// </summary>
    public class OnboardingController : MonoBehaviour
    {
        private const string PlayerPrefsKey = "SignTranslator_OnboardingCompleted";

        [System.Serializable]
        public class OnboardingStep
        {
            public GameObject highlightTarget;   // objek yang disorot (mis. panel terjemahan, tombol)
            public GameObject pointerArrow;       // panah visual yang mengarah ke highlightTarget
            public GameObject demoAnimation;      // animasi contoh gestur/tindakan (opsional)
        }

        [SerializeField] private GameObject onboardingRoot;
        [SerializeField] private OnboardingStep[] steps;
        [SerializeField] private Button skipButton;
        [SerializeField] private Button nextButton;
        [SerializeField] private TMP_Text stepCounterText;

        private int currentStep;

        private void Awake()
        {
            if (skipButton != null) skipButton.onClick.AddListener(CompleteOnboarding);
            if (nextButton != null) nextButton.onClick.AddListener(GoToNextStep);
        }

        private void Start()
        {
            bool alreadyDone = PlayerPrefs.GetInt(PlayerPrefsKey, 0) == 1;
            if (alreadyDone)
            {
                if (onboardingRoot != null) onboardingRoot.SetActive(false);
                return;
            }
            StartOnboarding();
        }

        public void StartOnboarding()
        {
            currentStep = 0;
            if (onboardingRoot != null) onboardingRoot.SetActive(true);
            ShowStep(currentStep);
        }

        /// <summary>Dipanggil dari menu bantuan untuk mengulang onboarding kapan saja.</summary>
        public void ResetAndReplayOnboarding()
        {
            PlayerPrefs.DeleteKey(PlayerPrefsKey);
            StartOnboarding();
        }

        private void ShowStep(int index)
        {
            for (int i = 0; i < steps.Length; i++)
            {
                bool active = i == index;
                if (steps[i].highlightTarget != null) steps[i].highlightTarget.SetActive(active);
                if (steps[i].pointerArrow != null) steps[i].pointerArrow.SetActive(active);
                if (steps[i].demoAnimation != null) steps[i].demoAnimation.SetActive(active);
            }

            if (stepCounterText != null)
                stepCounterText.text = $"{index + 1} / {steps.Length}";
        }

        private void GoToNextStep()
        {
            currentStep++;
            if (currentStep >= steps.Length)
            {
                CompleteOnboarding();
                return;
            }
            ShowStep(currentStep);
        }

        private void CompleteOnboarding()
        {
            PlayerPrefs.SetInt(PlayerPrefsKey, 1);
            PlayerPrefs.Save();
            if (onboardingRoot != null) onboardingRoot.SetActive(false);
        }
    }
}
