using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Memunculkan balok huruf fisik setiap gestur terkonfirmasi (issue #21).
///
/// Mendukung dua sumber input:
/// 1. Dari SignAppController / UdpGestureReceiver saat new_label == true (memanggil Spawn(label)).
/// 2. Dari keyboard A-Z (jika allowKeyboardTest aktif) untuk uji coba langsung di Editor;
///    Backspace untuk hapus balok terakhir (didelegasikan ke SignAppController jika ada), Delete untuk bersihkan semua.
/// </summary>
public class LetterSpawner : MonoBehaviour
{
    [Header("Pengaturan Batas Bawah Balok")]
    public RectTransform panelBawah;

    [Range(0f, 100f)]
    public float jarakDariPanel = 20f;

    private Transform lantaiBalok;
    private BoxCollider colliderLantai;
    private Camera kameraUtama;

    private readonly Vector3[] sudutPanel =
        new Vector3[4];

    void Start()
    {
        kameraUtama = Camera.main;

        if (panelBawah == null)
        {
            GameObject panel =
                GameObject.Find("UI_BottomPanel");

            if (panel != null)
            {
                panelBawah =
                    panel.GetComponent<RectTransform>();
            }
        }

        if (panelBawah == null || kameraUtama == null)
        {
            Debug.LogWarning(
                "[Balok] Panel bawah atau kamera tidak ditemukan."
            );
            return;
        }

        GameObject lantai =
            new GameObject("Batas_Bawah_Balok");

        lantai.layer = 2;

        lantaiBalok = lantai.transform;

        colliderLantai =
            lantai.AddComponent<BoxCollider>();

        colliderLantai.size =
            new Vector3(
                spawnHalfWidth * 2f + blockSize * 2f,
                0.5f,
                blockSize + 0.5f
            );

        UpdateLantai();
    }

    void LateUpdate()
    {
        UpdateLantai();
    }

    void UpdateLantai()
    {
        if (panelBawah == null ||
            kameraUtama == null ||
            lantaiBalok == null)
            return;

        panelBawah.GetWorldCorners(sudutPanel);

        Canvas canvas =
            panelBawah.GetComponentInParent<Canvas>();

        Camera kameraUI = null;

        if (canvas != null &&
            canvas.renderMode != RenderMode.ScreenSpaceOverlay)
        {
            kameraUI = canvas.worldCamera;
        }

        Vector2 posisiPanel =
            RectTransformUtility.WorldToScreenPoint(
                kameraUI,
                sudutPanel[1]
            );

        float targetY =
            posisiPanel.y + jarakDariPanel;

        Ray ray = kameraUtama.ScreenPointToRay(
            new Vector3(
                kameraUtama.pixelRect.center.x,
                targetY,
                0f
            )
        );

        Plane bidangBalok = new Plane(
            Vector3.forward,
            new Vector3(0f, 0f, spawnOrigin.z)
        );

        if (!bidangBalok.Raycast(ray, out float distance))
            return;

        Vector3 titik = ray.GetPoint(distance);

        Vector3 posisiLantai = new Vector3(
            spawnOrigin.x,
            titik.y - colliderLantai.size.y * 0.5f,
            spawnOrigin.z
        );

        if ((lantaiBalok.position - posisiLantai)
            .sqrMagnitude > 0.000001f)
        {
            lantaiBalok.position = posisiLantai;
        }
    }

    void OnDestroy()
    {
        if (lantaiBalok != null)
        {
            Destroy(lantaiBalok.gameObject);
        }
    }
    [Header("Balok")]
    [Tooltip("Prefab balok huruf (opsional). Jika kosong, balok dibuat otomatis lewat kode.")]
    public LetterBlock blockPrefab;
    [Tooltip("Material balok. Kosongkan untuk memakai material prefab atau default kubus.")]
    public Material blockMaterial;
    public float blockSize = 0.8f;

    [Header("Tempat muncul")]
    [Tooltip("Posisi tengah area spawn (Y tinggi agar balok jatuh ke papan).")]
    public Vector3 spawnOrigin = new Vector3(-0.6f, 4.0f, -2.8f);
    [Tooltip("Jarak antar balok supaya tidak tumpuk saat jatuh.")]
    public float spawnSpacing = 1f;
    [Tooltip("Setengah lebar area spawn (sumbu X) agar balok selalu jatuh di atas lantai.")]
    public float spawnHalfWidth = 3.5f;
    [Tooltip("Balok lama dihapus kalau melebihi batas ini (20 balok = ~280 segitiga).")]
    public int maxBlocks = 20;

    [Header("Pengujian Keyboard")]
    [Tooltip("Aktifkan tombol A-Z, Backspace (hapus terakhir), dan Delete (hapus semua) untuk uji coba.")]
    public bool allowKeyboardTest = true;

    readonly List<LetterBlock> _spawned = new List<LetterBlock>();
    bool _hasSignAppController;

    void Awake()
    {
        _hasSignAppController = FindObjectOfType<SignAppController>() != null;
    }

    // Project memakai Input System (activeInputHandler = 2),
    // jadi pakai Keyboard.current, bukan Input.GetKeyDown.
    void Update()
    {
        if (!allowKeyboardTest) return;

        var kb = Keyboard.current;
        if (kb == null) return;

        if (kb[Key.Backspace].wasPressedThisFrame)
        {
            // Jika SignAppController aktif, Backspace ditangani di sana (sekalian kirim CANCEL ke Python)
            if (!_hasSignAppController) RemoveLast();
            return;
        }
        if (kb[Key.Delete].wasPressedThisFrame)
        {
            ClearAll();
            return;
        }

        // Key.A .. Key.Z berurutan di enum, jadi bisa dihitung dengan offset
        for (int i = 0; i < 26; i++)
        {
            var key = (Key)((int)Key.A + i);
            if (kb[key].wasPressedThisFrame)
            {
                Spawn(((char)('A' + i)).ToString());
                return;
            }
        }
    }

    /// <summary>Panggil ini dari penerima UDP saat new_label == true.</summary>
    public void Spawn(string label)
    {
        if (string.IsNullOrWhiteSpace(label)) return;
        string trimmed = label.Trim();
        // Hanya gestur huruf tunggal (A-Z) yang memunculkan balok; label kata seperti MANTAP diabaikan
        if (trimmed.Length != 1) return;
        char letter = char.ToUpperInvariant(trimmed[0]);
        if (letter < 'A' || letter > 'Z') return;

        var pos = new Vector3(GetNextSpawnX(), spawnOrigin.y, spawnOrigin.z);

        LetterBlock block;
        if (blockPrefab != null)
        {
            block = Instantiate(blockPrefab, pos, Quaternion.identity);
            block.Setup(letter, blockMaterial, blockSize);
        }
        else
        {
            block = LetterBlock.Create(letter, pos, blockMaterial, blockSize);
        }

        _spawned.Add(block);

        while (_spawned.Count > maxBlocks)
        {
            var oldest = _spawned[0];
            _spawned.RemoveAt(0);
            if (oldest != null) Destroy(oldest.gameObject);
        }
    }

    /// <summary>Hitung posisi X jatuh berdasarkan balok terakhir yang masih ada; mulai dari awal jika kosong.</summary>
    float GetNextSpawnX()
    {
        _spawned.RemoveAll(b => b == null);

        float firstX = spawnOrigin.x - spawnHalfWidth;
        float maxX = spawnOrigin.x + spawnHalfWidth;
        if (_spawned.Count == 0) return firstX;

        var lastBlock = _spawned[_spawned.Count - 1];
        float nextX = lastBlock.transform.position.x + spawnSpacing;
        if (nextX > maxX) return firstX;
        return Mathf.Max(nextX, firstX);
    }

    /// <summary>Hapus balok huruf yang paling akhir muncul.</summary>
    public void RemoveLast()
    {
        while (_spawned.Count > 0)
        {
            int lastIdx = _spawned.Count - 1;
            var last = _spawned[lastIdx];
            _spawned.RemoveAt(lastIdx);
            if (last != null)
            {
                Destroy(last.gameObject);
                break;
            }
        }
    }

    /// <summary>Bersihkan semua balok huruf dari papan.</summary>
    public void ClearAll()
    {
        for (int i = 0; i < _spawned.Count; i++)
        {
            if (_spawned[i] != null) Destroy(_spawned[i].gameObject);
        }
        _spawned.Clear();
    }
}
