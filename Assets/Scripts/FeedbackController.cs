using TMPro;
using UnityEngine;

/// <summary>
/// Umpan balik pseudo-haptic (issue #19): suara klik haptic + suara huruf + teks saat gestur terkonfirmasi.
/// Entry point tunggal Apply() dipanggil oleh SignAppController dari trigger run_pipeline.py.
/// </summary>
public class FeedbackController : MonoBehaviour
{
    [Header("Suara")]
    [Tooltip("25 klip berurutan sesuai HURUF, tanpa J.")]
    public AudioClip[] letterClips = new AudioClip[25];
    public AudioSource source;
    public bool enableHapticClick = true;

    [Header("Teks")]
    [Tooltip("Teks huruf yang terkunci.")]
    public TMP_Text labelText;
    [Tooltip("Pesan status dari agen (message).")]
    public TMP_Text messageText;

    // Urutan wajib sama dengan letterClips: A-Z tanpa J.
    const string HURUF = "ABCDEFGHIKLMNOPQRSTUVWXYZ";
    private AudioClip _hapticClickClip;

    private void Awake()
    {
        if (source == null)
            source = GetComponent<AudioSource>();
        if (source == null)
            source = gameObject.AddComponent<AudioSource>();

        source.playOnAwake = false;
        source.spatialBlend = 0f; // 2D audio agar selalu terdengar penuh
        _hapticClickClip = CreateHapticClickClip();
    }

    public void Apply(string label, bool newLabel, string message)
    {
        if (messageText != null) messageText.text = message ?? "";

        if (!newLabel || string.IsNullOrEmpty(label)) return;

        if (labelText != null) labelText.text = label;
        PlayLetter(label);
    }

    void PlayLetter(string label)
    {
        if (source == null) return;

        source.Stop();

        if (enableHapticClick && _hapticClickClip != null)
            source.PlayOneShot(_hapticClickClip, 0.5f);

        int i = HURUF.IndexOf(label.ToUpperInvariant());
        if (i < 0) return;

        if (letterClips == null || i >= letterClips.Length || letterClips[i] == null)
        {
            Debug.LogWarning($"[FeedbackController] Klip suara untuk '{label}' (Element {i}) belum diisi di Inspector!");
            return;
        }

        source.PlayOneShot(letterClips[i], 1f);
    }

    private AudioClip CreateHapticClickClip()
    {
        int sampleRate = 44100;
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
}