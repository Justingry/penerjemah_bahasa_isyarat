using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Umpan balik pseudo-haptic (issue #19): suara klik taktil + suara huruf/gestur + teks
/// saat gestur terkonfirmasi.
/// Entry point tunggal Apply() dipanggil oleh SignAppController dari trigger run_pipeline.py.
/// </summary>
public class FeedbackController : MonoBehaviour
{
    [Serializable]
    public struct ExtraAudioClip
    {
        public string label;
        public AudioClip clip;
    }

    [Header("Suara Huruf (A-Z)")]
    [Tooltip("25 klip berurutan sesuai HURUF (A-Z tanpa J).")]
    public AudioClip[] letterClips = new AudioClip[25];
    [Tooltip("Klip suara untuk huruf J.")]
    public AudioClip jClip;

    [Header("Suara Kelas Gestur & Kata Demo")]
    [Tooltip("Klip suara untuk gestur/kata/kalimat tambahan (MANTAP, KURANG MANTAP, OK, HALO, SELAMAT PAGI, AKU, KAMU, SAYA, NAMA, PERKENALKAN).")]
    public ExtraAudioClip[] extraClips = new ExtraAudioClip[0];

    [Header("Pseudo-Haptic & Audio")]
    public AudioSource source;
    public bool enableHapticClick = true;
    [Range(0f, 1f)]
    public float hapticClickVolume = 0.45f;
    [Tooltip("Jeda antara bunyi klik haptic dan suara ucapan agar tidak tumpang tindih.")]
    [Range(0f, 0.2f)]
    public float hapticGapSeconds = 0.06f;
    [Range(0f, 1f)]
    public float voiceVolume = 1f;

    [Header("Teks UI")]
    [Tooltip("Teks huruf/gestur yang terkunci.")]
    public TMP_Text labelText;
    [Tooltip("Pesan status dari agen (message).")]
    public TMP_Text messageText;

    [Header("Pengujian Keyboard (Opsional)")]
    [Tooltip("Aktifkan tombol A-Z serta 1..0 (MANTAP, KURANG MANTAP, OK, HALO, SELAMAT PAGI, AKU, KAMU, SAYA, NAMA, PERKENALKAN) untuk uji suara tanpa kamera.")]
    public bool allowKeyboardTest = true;

    static readonly string[] TestPhraseKeys =
    {
        "MANTAP", "KURANG MANTAP", "OK", "HALO", "SELAMAT PAGI", "AKU", "KAMU", "SAYA", "NAMA", "PERKENALKAN"
    };

    // Urutan wajib sama dengan letterClips: A-Z tanpa J.
    const string HURUF = "ABCDEFGHIKLMNOPQRSTUVWXYZ";
    AudioClip _hapticClickClip;
    Coroutine _playRoutine;

    void Awake()
    {
        if (source == null)
            source = GetComponent<AudioSource>();
        if (source == null)
            source = gameObject.AddComponent<AudioSource>();

        source.playOnAwake = false;
        source.loop = false;
        source.spatialBlend = 0f; // 2D audio agar selalu terdengar penuh
        _hapticClickClip = CreateHapticClickClip();
    }

    void Update()
    {
        if (!allowKeyboardTest) return;

        var kb = Keyboard.current;
        if (kb == null) return;

        for (int idx = 0; idx < TestPhraseKeys.Length; idx++)
        {
            var digitKey = (Key)((int)Key.Digit1 + idx);
            if (kb[digitKey].wasPressedThisFrame)
            {
                string phrase = TestPhraseKeys[idx];
                Apply(phrase, true, $"Uji suara: {phrase}");
                return;
            }
        }

        for (int i = 0; i < 26; i++)
        {
            var key = (Key)((int)Key.A + i);
            if (kb[key].wasPressedThisFrame)
            {
                string letter = ((char)('A' + i)).ToString();
                Apply(letter, true, $"Uji suara: {letter}");
                return;
            }
        }
    }

    public void Apply(string label, bool newLabel, string message)
    {
        if (messageText != null) messageText.text = message ?? "";

        if (!newLabel || string.IsNullOrEmpty(label)) return;

        if (labelText != null) labelText.text = label;
        PlayLabel(label);
    }

    /// <summary>Memutar umpan balik klik pseudo-haptic diikuti suara label tanpa tumpang tindih.</summary>
    public void PlayLabel(string label)
    {
        if (source == null || string.IsNullOrWhiteSpace(label)) return;

        StopPlayback();

        AudioClip clip = ResolveClip(label);

        if (enableHapticClick && _hapticClickClip != null)
        {
            source.PlayOneShot(_hapticClickClip, hapticClickVolume);
            if (clip != null)
                _playRoutine = StartCoroutine(PlayClipAfterDelay(clip, hapticGapSeconds));
        }
        else if (clip != null)
        {
            source.PlayOneShot(clip, voiceVolume);
        }

        if (clip == null)
        {
            Debug.LogWarning($"[FeedbackController] Klip suara untuk '{label}' belum diisi di Inspector!");
        }
    }

    /// <summary>
    /// Membacakan kata atau kalimat utuh secara berurutan tanpa tumpang tindih
    /// (mencocokkan frasa penuh di extraClips lebih dulu, lalu per kata / per huruf).
    /// </summary>
    public void SpeakText(string text)
    {
        if (source == null || string.IsNullOrWhiteSpace(text)) return;

        StopPlayback();
        AudioClip fullMatch = ResolveClip(text);
        if (fullMatch != null)
        {
            PlayLabel(text);
            return;
        }

        _playRoutine = StartCoroutine(SpeakSequenceRoutine(text));
    }

    IEnumerator SpeakSequenceRoutine(string text)
    {
        if (enableHapticClick && _hapticClickClip != null)
        {
            source.PlayOneShot(_hapticClickClip, hapticClickVolume);
            if (hapticGapSeconds > 0f)
                yield return new WaitForSecondsRealtime(hapticGapSeconds);
        }

        string[] words = text.Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        for (int w = 0; w < words.Length; w++)
        {
            // Cek frasa dua kata (misal "SELAMAT PAGI") sebelum per kata
            if (w + 1 < words.Length)
            {
                AudioClip pairClip = ResolveClip(words[w] + " " + words[w + 1]);
                if (pairClip != null)
                {
                    source.PlayOneShot(pairClip, voiceVolume);
                    yield return new WaitForSecondsRealtime(pairClip.length + 0.05f);
                    w++;
                    continue;
                }
            }

            AudioClip wordClip = ResolveClip(words[w]);
            if (wordClip != null)
            {
                source.PlayOneShot(wordClip, voiceVolume);
                yield return new WaitForSecondsRealtime(wordClip.length + 0.05f);
                continue;
            }

            string word = words[w];
            for (int c = 0; c < word.Length; c++)
            {
                AudioClip charClip = ResolveClip(word[c].ToString());
                if (charClip != null)
                {
                    source.PlayOneShot(charClip, voiceVolume);
                    yield return new WaitForSecondsRealtime(charClip.length + 0.03f);
                }
            }
        }
        _playRoutine = null;
    }

    public void StopPlayback()
    {
        if (_playRoutine != null)
        {
            StopCoroutine(_playRoutine);
            _playRoutine = null;
        }
        if (source != null)
            source.Stop();
    }

    IEnumerator PlayClipAfterDelay(AudioClip clip, float delay)
    {
        if (delay > 0f)
            yield return new WaitForSecondsRealtime(delay);

        _playRoutine = null;
        if (source != null && clip != null)
            source.PlayOneShot(clip, voiceVolume);
    }

    AudioClip ResolveClip(string rawLabel)
    {
        string normalized = rawLabel.Trim().ToUpperInvariant();

        if (extraClips != null)
        {
            string normalizedUnderscore = normalized.Replace('_', ' ');
            for (int i = 0; i < extraClips.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(extraClips[i].label) || extraClips[i].clip == null) continue;
                string entry = extraClips[i].label.Trim().ToUpperInvariant().Replace('_', ' ');
                if (entry == normalizedUnderscore)
                    return extraClips[i].clip;
            }
        }

        if (normalized == "J")
            return jClip;

        if (normalized.Length == 1)
        {
            int i = HURUF.IndexOf(normalized[0]);
            if (i >= 0 && letterClips != null && i < letterClips.Length)
                return letterClips[i];
        }

        return null;
    }

    AudioClip CreateHapticClickClip()
    {
        const int sampleRate = 44100;
        int samples = Mathf.RoundToInt(sampleRate * 0.055f); // 55 ms bunyi klik/bip taktil
        float[] data = new float[samples];
        for (int i = 0; i < samples; i++)
        {
            float t = (float)i / sampleRate;
            float env = Mathf.Exp(-t * 60f);
            data[i] = Mathf.Sin(2f * Mathf.PI * 880f * t) * env;
        }
        AudioClip clip = AudioClip.Create("PseudoHapticClick", samples, 1, sampleRate, false);
        clip.SetData(data, 0);
        return clip;
    }

    void OnDisable()
    {
        StopPlayback();
    }
}
