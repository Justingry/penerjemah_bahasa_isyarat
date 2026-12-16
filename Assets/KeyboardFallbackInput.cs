using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace SignTranslator.Input
{
    /// <summary>
    /// Jalan lain konvensional (5.2 butir 6): navigasi & pemilihan sasaran
    /// lewat keyboard, aktif otomatis saat gestur gagal terbaca berulang kali,
    /// atau bisa diaktifkan manual lewat tombol Tab.
    /// </summary>
    public class KeyboardFallbackInput : MonoBehaviour
    {
        [SerializeField] private Selectable[] navigableTargets;
        [SerializeField] private GameObject keyboardModeIndicator;
        [SerializeField] private int failedGestureThreshold = 3;
        [SerializeField] private float failureWindowSeconds = 10f;

        private int failedGestureCount;
        private float failureWindowTimer;
        private bool keyboardModeActive;
        private int focusedIndex;

        /// <summary>Dipanggil modul pengenalan gestur tiap kali gestur gagal dikenali.</summary>
        public void ReportGestureRecognitionFailed()
        {
            failedGestureCount++;
            failureWindowTimer = failureWindowSeconds;

            if (failedGestureCount >= failedGestureThreshold && !keyboardModeActive)
            {
                EnableKeyboardMode();
            }
        }

        private void Update()
        {
            if (failureWindowTimer > 0f)
            {
                failureWindowTimer -= Time.deltaTime;
                if (failureWindowTimer <= 0f) failedGestureCount = 0;
            }

            if (UnityEngine.Input.GetKeyDown(KeyCode.Tab))
            {
                if (keyboardModeActive) DisableKeyboardMode();
                else EnableKeyboardMode();
            }

            if (!keyboardModeActive || navigableTargets == null || navigableTargets.Length == 0) return;

            if (UnityEngine.Input.GetKeyDown(KeyCode.RightArrow) || UnityEngine.Input.GetKeyDown(KeyCode.DownArrow))
            {
                MoveFocus(1);
            }
            else if (UnityEngine.Input.GetKeyDown(KeyCode.LeftArrow) || UnityEngine.Input.GetKeyDown(KeyCode.UpArrow))
            {
                MoveFocus(-1);
            }
            else if (UnityEngine.Input.GetKeyDown(KeyCode.Return) || UnityEngine.Input.GetKeyDown(KeyCode.Space))
            {
                ActivateFocusedTarget();
            }
        }

        private void EnableKeyboardMode()
        {
            keyboardModeActive = true;
            focusedIndex = 0;
            if (keyboardModeIndicator != null) keyboardModeIndicator.SetActive(true);
            FocusTarget(focusedIndex);
        }

        private void DisableKeyboardMode()
        {
            keyboardModeActive = false;
            if (keyboardModeIndicator != null) keyboardModeIndicator.SetActive(false);
            EventSystem.current?.SetSelectedGameObject(null);
        }

        private void MoveFocus(int direction)
        {
            focusedIndex = (focusedIndex + direction + navigableTargets.Length) % navigableTargets.Length;
            FocusTarget(focusedIndex);
        }

        private void FocusTarget(int index)
        {
            var target = navigableTargets[index];
            if (target != null && EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(target.gameObject);
        }

        private void ActivateFocusedTarget()
        {
            var target = navigableTargets[focusedIndex] as Button;
            target?.onClick.Invoke();
        }
    }
}
