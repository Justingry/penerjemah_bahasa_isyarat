using UnityEngine;
using SignTranslator.UI;

namespace SignTranslator.Testing
{
    /// <summary>
    /// Skrip SEMENTARA untuk menguji TranslationPanelUI tanpa modul gestur.
    /// Menampilkan tombol di pojok kiri atas Game view saat Play Mode.
    /// Memakai OnGUI supaya tidak bergantung pada setelan Input Manager / Input System.
    /// Hapus atau nonaktifkan skrip ini sebelum build final.
    /// </summary>
    public class PanelDebugTester : MonoBehaviour
    {
        [SerializeField] private TranslationPanelUI panel;

        private bool lowLightShown;
        private bool repeatPromptShown;

        private void Awake()
        {
            if (panel == null) panel = GetComponent<TranslationPanelUI>();
        }

        private void OnGUI()
        {
            if (panel == null) return;

            GUILayout.BeginArea(new Rect(10, 10, 280, 400));
            GUILayout.Label("Uji Panel (sementara)");

            if (GUILayout.Button("Huruf A, confidence 92%"))
                panel.SetTranslationResult("A", 0.92f);

            if (GUILayout.Button("Huruf B, confidence 60%"))
                panel.SetTranslationResult("B", 0.60f);

            if (GUILayout.Button("Huruf C, confidence 30%"))
                panel.SetTranslationResult("C", 0.30f);

            if (GUILayout.Button("Toggle peringatan cahaya buruk"))
            {
                lowLightShown = !lowLightShown;
                panel.ShowLowLightWarning(lowLightShown);
            }

            if (GUILayout.Button("Toggle peringatan ulang gestur"))
            {
                repeatPromptShown = !repeatPromptShown;
                panel.ShowRepeatGesturePrompt(repeatPromptShown);
            }

            GUILayout.EndArea();
        }
    }
}
