using TMPro;
using UnityEngine;

/// <summary>
/// Umpan balik pseudo-haptic (issue #19): suara + teks saat gestur terkonfirmasi.
/// Entry point tunggal Apply() dipanggil penerima UDP; script ini tidak membuka socket.
/// </summary>
public class FeedbackController : MonoBehaviour
{
    [Header("Suara")]
    [Tooltip("25 klip berurutan sesuai HURUF, tanpa J.")]
    public AudioClip[] letterClips = new AudioClip[25];
    public AudioSource source;

    [Header("Teks")]
    [Tooltip("Teks huruf yang terkunci.")]
    public TMP_Text labelText;
    [Tooltip("Pesan status dari agen (message).")]
    public TMP_Text messageText;

    // Urutan wajib sama dengan letterClips: A-Z tanpa J.
    const string HURUF = "ABCDEFGHIKLMNOPQRSTUVWXYZ";

    public void Apply(string label, bool newLabel, string message)
    {
        if (messageText != null) messageText.text = message ?? "";

        if (!newLabel || string.IsNullOrEmpty(label)) return;

        if (labelText != null) labelText.text = label;
        PlayLetter(label);
    }

    void PlayLetter(string label)
    {
        int i = HURUF.IndexOf(label.ToUpperInvariant());
        if (i < 0) return;                                  // label di luar tabel: diam, jangan crash
        if (letterClips == null || i >= letterClips.Length) return;
        var clip = letterClips[i];
        if (clip == null || source == null) return;

        // ponytail: klip lama dipotong, bukan ditumpuk -> memenuhi "tanpa tumpang tindih berlebihan"
        source.Stop();
        source.PlayOneShot(clip);
    }
}
