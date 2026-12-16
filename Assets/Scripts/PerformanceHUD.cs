using UnityEngine;

public class PerformanceHUD : MonoBehaviour
{
    [Header("Pengaturan HUD")]
    public bool showHUD = true;
    public KeyCode toggleKey = KeyCode.F1;

    [Header("Anggaran Frame")]
    [Tooltip("Target frame rate acuan untuk menghitung anggaran.")]
    [Range(30f, 120f)] public float targetFps = 90f;

    // --- Variabel Internal ---
    private float _frameTimeHalus;
    private float _akumulasi;
    private int _hitunganFrame;
    private float _frameTimeTercatat;

    private int _totalTriangles = 0;
    private float _nextTriangleUpdate = 0f;
    public float triangleUpdateInterval = 0.5f;

    void Start()
    {
        // Matikan VSync agar frame time mencerminkan beban sebenarnya
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = -1;

        CalculateTotalTriangles(); // Hitung awal
    }

    void Update()
    {
        // 1. Hitung Frame Time (Gaya PerformanceLab)
        _akumulasi += Time.unscaledDeltaTime;
        _hitunganFrame++;

        if (_akumulasi >= 0.25f)
        {
            _frameTimeTercatat = (_akumulasi / _hitunganFrame) * 1000f;
            _akumulasi = 0f;
            _hitunganFrame = 0;
        }
        _frameTimeHalus = Mathf.Lerp(_frameTimeHalus, _frameTimeTercatat, Time.unscaledDeltaTime * 5f);

        // 2. Toggle HUD
        if (Input.GetKeyDown(toggleKey))
        {
            showHUD = !showHUD;
        }

        // 3. Hitung Triangle secara berkala
        if (Time.time >= _nextTriangleUpdate)
        {
            CalculateTotalTriangles();
            _nextTriangleUpdate = Time.time + triangleUpdateInterval;
        }
    }

    void CalculateTotalTriangles()
    {
        _totalTriangles = 0;
        MeshFilter[] allMeshFilters = FindObjectsOfType<MeshFilter>();

        foreach (MeshFilter mf in allMeshFilters)
        {
            if (mf.gameObject.activeInHierarchy && mf.sharedMesh != null)
            {
                _totalTriangles += mf.sharedMesh.triangles.Length / 3;
            }
        }
    }

    void OnGUI()
    {
        // Jika HUD disembunyikan, tampilkan teks kecil di pojok
        if (!showHUD)
        {
            var styleKecil = new GUIStyle(GUI.skin.label) { fontSize = 10, richText = true };
            GUI.Label(new Rect(8, 8, 300, 18), 
                $"<color=#aaaaaa>[{toggleKey}] Tampilkan Performance HUD</color>", styleKecil);
            return;
        }

        // --- Hitung Metrik ---
        float anggaran = 1000f / targetFps;
        bool lewat = _frameTimeHalus > anggaran;
        float fpsSetara = 1000f / Mathf.Max(_frameTimeHalus, 0.01f);

        string warna = lewat ? "#ff6b6b" : "#00d1b2";
        string vonis = lewat ? "LEWAT ANGGARAN" : "di dalam anggaran";

        // --- Susun Teks Panel (Dipadatkan) ---
        string teks =
            $"<b>PERFORMANCE HUD</b>\n" +
            $"Frame time : <color={warna}><b>{_frameTimeHalus:F2} ms</b></color>   " +
            $"(anggaran {anggaran:F2} ms pada {targetFps:F0} Hz)\n" +
            $"Status     : <color={warna}>{vonis}</color>   ·   {fpsSetara:F0} fps\n" +
            $"Total Triangles : <b>{_totalTriangles:N0}</b>\n" +
            $"Status Toggle     : <color={(showHUD ? "#00d1b2>AKTIF" : "mati")}</color>   ({toggleKey})\n";

        float posX = 8f;           // Jarak dari kiri layar
        float posY = 8f;           // Jarak dari atas layar
        float lebarBox = 320f;     // Lebar Box (dikecilkan dari 600)
        float tinggiBox = 86f;     // Tinggi Box (dikecilkan dari 170)
        float tinggiBar = 10f;     // Ketebalan Bar (dikecilkan dari 20)

        // Box Utama
        var st = new GUIStyle(GUI.skin.box)
        {
            alignment = TextAnchor.UpperLeft,
            fontSize = 12,         // Ukuran font dikecilkan (dari 15)
            richText = true,
            padding = new RectOffset(6, 6, 4, 4)
        };

        // Warna latar abu-abu semi-transparan
        GUI.backgroundColor = new Color(0.15f, 0.15f, 0.15f, 0.85f);
        GUI.Box(new Rect(posX, posY, lebarBox, tinggiBox), teks, st);
        GUI.backgroundColor = Color.white;

        // --- Bar Anggaran ---
        float barX = posX + 6f;
        float barY = posY + tinggiBox + 4f;
        float lebar = lebarBox - 12f;
        float rasio = Mathf.Clamp01(_frameTimeHalus / (anggaran * 2f));

        // Background bar
        GUI.backgroundColor = new Color(0.1f, 0.1f, 0.1f, 0.9f);
        GUI.Box(new Rect(barX, barY, lebar, tinggiBar), "");
        GUI.backgroundColor = Color.white;

        // Isi bar (Hijau/Merah)
        GUI.color = lewat ? new Color(1f, 0.42f, 0.42f) : new Color(0f, 0.82f, 0.70f);
        GUI.Box(new Rect(barX, barY, lebar * rasio, tinggiBar), "");
        GUI.color = Color.white;

        // Garis penanda anggaran di tengah bar
        GUI.backgroundColor = Color.black;
        GUI.Box(new Rect(barX + lebar * 0.5f - 1f, barY - 2f, 2f, tinggiBar + 4f), "");
        GUI.backgroundColor = Color.white;

        // Label kecil di bawah bar
        var kecil = new GUIStyle(GUI.skin.label) { fontSize = 9, richText = true };
        GUI.Label(new Rect(barX, barY + tinggiBar + 2f, lebarBox, 15f),
            $"<color=#cccccc>Garis tengah = batas anggaran · {toggleKey} toggle</color>", kecil);
    }
}