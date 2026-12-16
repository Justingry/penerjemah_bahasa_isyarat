using System;
using System.Globalization;
using System.Text.RegularExpressions;
using TMPro;
using UnityEngine;

namespace SignTranslator.UI
{
    /// <summary>
    /// Jembatan antara Main Scene (milik tim) dan panel body-locked (tugas issue #14).
    ///
    /// Skrip ini HANYA MEMBACA teks yang sudah ditampilkan Main Scene (huruf, confidence,
    /// pesan), lalu meneruskannya ke TranslationPanelUI dan GestureGuide3DPanel.
    /// Tidak ada skrip atau objek milik tim yang diubah.
    ///
    /// Ini solusi sementara. Kalau trigger aslinya di skrip tim sudah diketahui
    /// (event atau method yang dipanggil saat huruf dikenali), jembatan ini bisa
    /// diganti dengan sambungan langsung ke trigger tersebut.
    /// </summary>
    public class MainSceneTriggerBridge : MonoBehaviour
    {
        [Header("Sumber (teks milik Main Scene, hanya DIBACA)")]
        [SerializeField] private TMP_Text letterSource;
        [SerializeField] private TMP_Text confidenceSource;
        [SerializeField] private TMP_Text messageSource;

        [Header("Tujuan (milik panel ini)")]
        [SerializeField] private TranslationPanelUI panel;
        [SerializeField] private GestureGuide3DPanel guide;

        [Header("Aturan")]
        [SerializeField, Range(0f, 1f)] private float guideConfidenceThreshold = 0.75f;
        [SerializeField] private string noLetterText = "-";
        [SerializeField] private string[] lowLightKeywords = { "cahaya", "gelap", "terang" };
        [SerializeField] private string[] repeatKeywords = { "ulang", "tidak terbaca", "tidak terdeteksi", "perbaiki" };

        private static readonly Regex TagRegex = new Regex("<.*?>", RegexOptions.Compiled);
        private static readonly Regex LetterRegex = new Regex(@"\b([A-Za-z])\b", RegexOptions.Compiled);
        private static readonly Regex NumberRegex = new Regex(@"\d+(?:[.,]\d+)?", RegexOptions.Compiled);

        private string lastLetterText;
        private string lastConfidenceText;
        private string lastMessageText;

        private void Awake()
        {
            if (panel == null) panel = GetComponentInParent<TranslationPanelUI>();
            if (guide == null) guide = GetComponentInParent<GestureGuide3DPanel>();
        }

        private void Update()
        {
            string letterText = letterSource != null ? letterSource.text : null;
            string confidenceText = confidenceSource != null ? confidenceSource.text : null;
            string messageText = messageSource != null ? messageSource.text : null;

            if (letterText != lastLetterText || confidenceText != lastConfidenceText)
            {
                lastLetterText = letterText;
                lastConfidenceText = confidenceText;
                ApplyResult(letterText, confidenceText);
            }

            if (messageText != lastMessageText)
            {
                lastMessageText = messageText;
                ApplyMessage(messageText);
            }
        }

        private void ApplyResult(string letterText, string confidenceText)
        {
            string letter = ExtractLetter(letterText);
            float confidence01 = ExtractConfidence(confidenceText);

            if (panel != null)
                panel.SetTranslationResult(letter ?? noLetterText, confidence01);

            if (guide != null)
            {
                if (letter == null) guide.Clear();
                else if (confidence01 >= guideConfidenceThreshold) guide.ShowLetter(letter);
            }
        }

        private void ApplyMessage(string messageText)
        {
            if (panel == null) return;

            bool lowLight = ContainsAny(messageText, lowLightKeywords);
            bool repeat = !lowLight && ContainsAny(messageText, repeatKeywords);

            panel.ShowLowLightWarning(lowLight);
            panel.ShowRepeatGesturePrompt(repeat);
        }

        /// <summary>Ambil satu huruf berdiri sendiri dari teks, mis. "A" atau "Huruf: A".</summary>
        private static string ExtractLetter(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            Match m = LetterRegex.Match(TagRegex.Replace(text, string.Empty));
            return m.Success ? m.Groups[1].Value.ToUpperInvariant() : null;
        }

        /// <summary>Ambil angka confidence dari teks, mis. "95%", "Confidence: 95%", atau "0.95".</summary>
        private static float ExtractConfidence(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return 0f;

            string clean = TagRegex.Replace(text, string.Empty);
            Match m = NumberRegex.Match(clean);
            if (!m.Success) return 0f;

            string number = m.Value.Replace(',', '.');
            if (!float.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out float value))
                return 0f;

            bool isPercent = clean.Contains("%") || value > 1f;
            return Mathf.Clamp01(isPercent ? value / 100f : value);
        }

        private static bool ContainsAny(string text, string[] keywords)
        {
            if (string.IsNullOrWhiteSpace(text) || keywords == null) return false;
            foreach (string k in keywords)
            {
                if (string.IsNullOrWhiteSpace(k)) continue;
                if (text.IndexOf(k, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            }
            return false;
        }
    }
}
