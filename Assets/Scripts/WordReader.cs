using System.Text;
using TMPro;
using UnityEngine;

/// <summary>
/// Membaca urutan balok huruf menjadi kata atau kalimat (issue #21).
///
/// Cara kerja: ambil semua balok di scene, urutkan berdasarkan koordinat X
/// (kiri ke kanan), lalu gabungkan hurufnya. Jarak yang lebar disisipkan spasi
/// sehingga balok bisa disusun menjadi kata maupun kalimat.
/// </summary>
public class WordReader : MonoBehaviour
{
    public TMP_Text wordText;

    [Tooltip("Balok dengan jarak X lebih dekat dari ini di baris yang sama dianggap bertumpuk.")]
    public float mergeDistance = 0.5f;

    [Tooltip("Jarak X lebih besar dari ini dianggap spasi antar kata (membentuk kalimat).")]
    public float spaceDistance = 1.6f;

    [Tooltip("Tinggi tiap baris tumpukan balok agar balok yang bertumpuk vertikal tetap terbaca.")]
    public float rowHeight = 0.75f;

    [Tooltip("Tampilkan hasil bacaan di layar jika wordText belum diisi di Inspector.")]
    public bool showFallbackOverlay = true;

    public string CurrentWord { get; private set; } = "";

    readonly StringBuilder _sb = new StringBuilder();
    LetterBlock[] _blocks = new LetterBlock[0];
    float _nextScan;
    GUIStyle _overlayStyle;

    void Update()
    {
        // scan 5x per detik, tidak perlu tiap frame
        if (Time.time < _nextScan) return;
        _nextScan = Time.time + 0.2f;

        _blocks = FindObjectsOfType<LetterBlock>();
        if (_blocks.Length == 0)
        {
            CurrentWord = "";
            if (wordText != null) wordText.text = "";
            return;
        }

        float minY = float.PositiveInfinity;
        for (int i = 0; i < _blocks.Length; i++)
        {
            float y = _blocks[i].transform.position.y;
            if (y < minY) minY = y;
        }

        float invRow = 1f / Mathf.Max(0.1f, rowHeight);
        System.Array.Sort(_blocks, (a, b) =>
        {
            int rowA = Mathf.RoundToInt((a.transform.position.y - minY) * invRow);
            int rowB = Mathf.RoundToInt((b.transform.position.y - minY) * invRow);
            int cmp = rowA.CompareTo(rowB);
            return cmp != 0 ? cmp : a.transform.position.x.CompareTo(b.transform.position.x);
        });

        _sb.Clear();
        int lastRow = int.MinValue;
        float lastX = float.NegativeInfinity;
        foreach (var b in _blocks)
        {
            int row = Mathf.RoundToInt((b.transform.position.y - minY) * invRow);
            float x = b.transform.position.x;

            if (row != lastRow)
            {
                if (_sb.Length > 0) _sb.Append(' ');
                lastRow = row;
                lastX = x;
                _sb.Append(b.Letter);
                continue;
            }

            float gap = x - lastX;
            // lewati balok yang terlalu dekat di baris yang sama
            if (gap < mergeDistance) continue;
            // jarak cukup lebar antar balok dihitung sebagai spasi antar kata
            if (_sb.Length > 0 && gap > spaceDistance) _sb.Append(' ');
            _sb.Append(b.Letter);
            lastX = x;
        }

        CurrentWord = _sb.ToString();
        if (wordText != null) wordText.text = CurrentWord;
    }

    void OnGUI()
    {
        if (!showFallbackOverlay || wordText != null) return;

        if (_overlayStyle == null)
        {
            _overlayStyle = new GUIStyle(GUI.skin.box)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 20,
                richText = true
            };
        }

        string display = string.IsNullOrEmpty(CurrentWord)
            ? "(tekan A-Z atau gestur tangan)"
            : CurrentWord;
        float width = Mathf.Min(700f, Screen.width - 40f);
        Rect rect = new Rect((Screen.width - width) * 0.5f, Screen.height - 62f, width, 44f);
        GUI.Box(rect, $"<b>Susunan Kata:</b> {display}", _overlayStyle);
    }
}
