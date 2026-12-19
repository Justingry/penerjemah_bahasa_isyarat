// V6 | Unity 2022.3 | Assets/Scripts/PanduanBisindo.cs
// Klik BISINDO_PanduanKanan > Scene Tangan: seret scene tangan, lalu Play.
// APK: tambahkan scene tangan ke Scenes In Build setelah Main Scene.
// Tidak memerlukan salinan model, prefab tambahan, atau sinkronisasi manual.
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using System.Collections.Generic;
using System.Linq;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
#endif

[DisallowMultipleComponent]
public class PanduanBisindo : MonoBehaviour
{
    public UdpGestureReceiver receiver;
    public Camera kameraUtama;
    [HideInInspector] public Transform koleksi; // hanya untuk menonaktifkan data versi lama
    [Range(.18f,.32f)] public float lebarPanel = .23f;
    public enum TampilanKamera { Sejajar = 0, DepanTetap = 1, Manual = 2 }
    [Header("V6 - Kamera panel")]
    [Tooltip("Sejajar: tinggi kamera sama dengan pusat model, putaran asli tetap terlihat. Depan Tetap: ikuti putaran dekoratif 360. Manual: gunakan Sudut di bawah.")]
    public TampilanKamera modeKamera = TampilanKamera.Sejajar;
    [Tooltip("Hanya dipakai saat Mode Kamera = Manual. Sudut sejajar adalah X 0, Y 90, Z 0.")]
    public Vector3 sudut = new Vector3(0f,90f,0f);
    bool putaranDekoratif;
    TampilanKamera modeTerakhir;
    [Range(1.02f,2f)] public float ruangModel = 1.18f;
    public string contohAwal = "A";
    // Field lawas untuk kompatibilitas serialisasi. Tidak pernah dibaca.
    [HideInInspector] public bool ikutiSudutSceneTangan;
    Vector3 pusatPosePertama;
    bool pusatValid;
    Quaternion arahTerakhir;

    [Header("Batas Panel Bawah")]
    public RectTransform panelBawah;
    readonly Vector3[] sudutPanel = new Vector3[4];

    [Header("Panduan Hand-Relative")]
    public bool handLocked = true;
    [Range(0.45f, 0.85f)] public float rasioTinggiPanduan = 0.70f;
    [Min(0.1f)] public float kecepatanMengikuti = 8f;
    [Min(0f)] public float tahanPosisi = 1.5f;
    private float targetHandY = 0.5f;
    private float smoothHandY = 0.5f;
    private float waktuTrackingTerakhir = -100f;

    [Header("Optimasi kamera panduan (bukan FPS aplikasi)")]
    [Tooltip("Sisi tekstur dalam piksel. Berlaku saat Play berikutnya.")]
    [Range(192,640)] public int resolusiPanduan = 320;
    [Tooltip("Batas pembaruan pose bergerak. 0 = setiap frame.")]
    [Range(0,60)] public int fpsPanduan = 24;
    [Tooltip("Matikan bila ada gerak yang dikendalikan shader, bukan Animator atau Animation.")]
    public bool simpanPoseStatis = true;
    public bool jedaSaatDemo = true;

    // Kedua versi PanduanPengguna membuat anak "Panduan Awal" (bisa nonaktif).
    // Cache agar versi lama tanpa properti SedangTerbuka juga bisa dipakai.
    Transform modalDemo;
    float cariModalLagi;
    bool DemoTerbuka()
    {
        if (!modalDemo && Time.unscaledTime >= cariModalLagi)
        {
            cariModalLagi = Time.unscaledTime + 1f;
            var ui = GameObject.Find("UI Panduan Pengguna");
            if (ui) modalDemo = ui.transform.Find("Panduan Awal");
        }
        return modalDemo && modalDemo.gameObject.activeInHierarchy;
    }
    Canvas canvasBawah;
    readonly GUIContent teksLabel = new GUIContent();
    GUIStyle gaya;
    bool punyaGambar, bergerak, tertutup;
    float ruangTerakhir;
    double berikut;
    Camera preview;
    RenderTexture target;
    GameObject aktif;
    Renderer[] bagian;
    Rect awal;
    int maskAwal;
    bool siap;
    string label = "-", info = "Menunggu gestur";
    float radius;
    int batas;
    readonly Dictionary<string,GameObject> daftar = new Dictionary<string,GameObject>();
    static string Kunci(string s) => (s ?? "").Trim().Replace('_',' ').ToUpperInvariant();

    static bool AdaMesh(Renderer r)
    {
        if (r is SkinnedMeshRenderer s) return s.sharedMesh && s.sharedMesh.vertexCount > 0;
        if (!(r is MeshRenderer)) return false;
        var f = r.GetComponent<MeshFilter>();
        return f && f.sharedMesh && f.sharedMesh.vertexCount > 0;
    }
    static bool Model(Transform t) => t && t.GetComponentsInChildren<Renderer>(true).Any(AdaMesh);

    // Pakai scene aktif kedua. Koleksi lama tidak pernah menjadi sumber tampilan.
    [Header("V6 • Sumber model langsung")]
#if UNITY_EDITOR
    [Tooltip("Tarik scene tangan dari Project. Kosong = cari otomatis di Assets.")]
    public SceneAsset sceneTangan;
    void OnValidate()
    {
        jalurPilihan = sceneTangan ? AssetDatabase.GetAssetPath(sceneTangan) : "";
    }
#endif
    [SerializeField, HideInInspector] string jalurPilihan;
    [Tooltip("Opsional: seret material .mat dari tangan bila materialnya hilang. Kosong = material scene.")]
    public Material materialTangan;
    [Tooltip("Jika aktif, timpa warna semua tangan di panel. Tidak mengedit file .mat.")]
    public bool paksaCokelat = false;
    [Tooltip("Cadangan saat material putih polos, hilang, atau shader tidak didukung.")]
    public bool cokelatJikaPutih = true;
    public Color warnaCokelat = new Color32(173, 104, 66, 255);
    Material cadangan;
    readonly Dictionary<Renderer,Material[]> asli = new Dictionary<Renderer,Material[]>();
    Material materialTerakhir;
    Color warnaTerakhir;
    bool paksaTerakhir, otomatisTerakhir;
    bool KelirBerubah => materialTerakhir != materialTangan || warnaTerakhir != warnaCokelat ||
        paksaTerakhir != paksaCokelat || otomatisTerakhir != cokelatJikaPutih;
    Scene sumber;
    int generasi, layerTangan;
    string jalur, namaSumber, tertunda, pesanTertunda;
    bool dimuat;
    const string Versi = "[Panduan LIVE v6] ";
    static readonly string[] Kata = { "HALO", "HAI", "NAMA", "PERKENALKAN", "AKU", "SAYA",
        "MANTAP", "KURANG MANTAP", "OK", "KAMU", "SELAMAT PAGI" };
    static bool Huruf(string k) => k.Length == 1 && k[0] >= 'A' && k[0] <= 'Z';
    static bool NamaScene(string p) => System.Text.RegularExpressions.Regex.IsMatch(
        System.IO.Path.GetFileNameWithoutExtension(p), @"^tangan(\s*\(\d+\))?$",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    string JalurSumber()
    {
#if UNITY_EDITOR
        if (sceneTangan) return AssetDatabase.GetAssetPath(sceneTangan);
        var pilihan = AssetDatabase.FindAssets("t:Scene", new[] { "Assets" })
            .Select(id => AssetDatabase.GUIDToAssetPath(id)).Where(NamaScene)
            .OrderByDescending(p => System.IO.File.GetLastWriteTimeUtc(p))
            .ThenBy(p => p).ToArray();
        if (pilihan.Length > 1)
            Debug.LogWarning(Versi + "Ada beberapa scene tangan. Otomatis: " + pilihan[0] +
                ". Untuk memilih sendiri, isi Scene Tangan di Inspector.", this);
        return pilihan.FirstOrDefault();
#else
        if (!string.IsNullOrEmpty(jalurPilihan)) return jalurPilihan;
        var pilihan = Enumerable.Range(0, SceneManager.sceneCountInBuildSettings)
            .Select(i => SceneUtility.GetScenePathByBuildIndex(i)).Where(NamaScene).ToArray();
        if (pilihan.Length > 1) throw new System.InvalidOperationException("Pilih satu Scene Tangan di Inspector sebelum Build.");
        return pilihan.FirstOrDefault();
#endif
    }

    void Gagal(string pesan)
    {
        dimuat = false;
        punyaGambar = false;
        if (preview) preview.enabled = false;
        info = "Scene tangan gagal dimuat";
        Debug.LogError(Versi + pesan, this);
    }

    void Muat()
    {
        jalur = JalurSumber();
        if (string.IsNullOrEmpty(jalur) || jalur == gameObject.scene.path)
        {
            Gagal("Pilih Scene Tangan di Inspector. Jangan pilih Main Scene. Untuk APK, sertakan scene tangan di Scenes In Build.");
            return;
        }
        if (SceneManager.GetSceneByPath(jalur).isLoaded)
        {
            Gagal("Tutup scene tangan yang terbuka di Hierarchy. Mulai Play hanya dari Main Scene.");
            return;
        }
        int tiket = ++generasi;
        namaSumber = System.IO.Path.GetFileNameWithoutExtension(jalur);
        info = "Memuat " + namaSumber;
        string path = jalur;
        bool diterima = false;
        void Selesai(Scene sc, LoadSceneMode mode)
        {
            if (mode != LoadSceneMode.Additive || sc.path != path) return;
            diterima = true;
            SceneManager.sceneLoaded -= Selesai;
            if (!this || !siap || tiket != generasi)
            {
                foreach (var root in sc.GetRootGameObjects()) root.SetActive(false);
                SceneManager.UnloadSceneAsync(sc);
                return;
            }
            sumber = sc;
            try { Daftarkan(sc); }
            catch (System.Exception e)
            {
                foreach (var root in sc.GetRootGameObjects()) root.SetActive(false);
                Gagal(e.Message);
                Debug.LogException(e, this);
            }
        }
        SceneManager.sceneLoaded += Selesai;
        try
        {
            var param = new LoadSceneParameters(LoadSceneMode.Additive);
#if UNITY_EDITOR
            var op = EditorSceneManager.LoadSceneAsyncInPlayMode(path, param);
#else
            if (!Application.CanStreamedLevelBeLoaded(path))
                throw new System.InvalidOperationException("Tambahkan " + path + " di Scenes In Build setelah Main Scene.");
            var op = SceneManager.LoadSceneAsync(path, param);
#endif
            if (op == null) throw new System.InvalidOperationException("Tidak berhasil membuka " + path);
            op.completed += _ =>
            {
                SceneManager.sceneLoaded -= Selesai;
                if (!diterima && this && siap && tiket == generasi) Gagal("Scene tidak terbaca: " + path);
            };
        }
        catch
        {
            SceneManager.sceneLoaded -= Selesai;
            throw;
        }
    }

    static int Nilai(Transform t)
    {
        int score = t.gameObject.activeInHierarchy ? 4 : 0;
        if (t.parent && Kunci(t.parent.name).Contains("BISINDO")) score += 8;
        if (t.GetComponentsInChildren<Animator>(true).Any(a => a.enabled && a.runtimeAnimatorController)) score += 2;
        return score;
    }

    void Daftarkan(Scene sc)
    {
        var roots = sc.GetRootGameObjects();
        var semua = roots.SelectMany(r => r.GetComponentsInChildren<Transform>(true)).ToArray();
        daftar.Clear();
        foreach (var t in semua)
        {
            var key = Kunci(t.name);
            if (!Huruf(key) && !Kata.Contains(key)) continue;
            if (!Model(t)) continue;
            if (key == "HAI") key = "HALO";
            if (!daftar.TryGetValue(key, out var lama) || Nilai(t) > Nilai(lama.transform))
                daftar[key] = t.gameObject;
        }
        // Kenali kata baru berupa root ber-mesh atau anak langsung grup BISINDO.
        foreach (var t in semua)
        {
            if (t.parent && !Kunci(t.parent.name).Contains("BISINDO")) continue;
            string key = Kunci(t.name);
            if (key == "" || key == "HAI" || daftar.ContainsKey(key) || key.Contains("BISINDO") ||
                t.GetComponent<Camera>() || t.GetComponent<Light>() || t.GetComponent<Canvas>()) continue;
            if (!Model(t) || daftar.Values.Any(g => g.transform.IsChildOf(t))) continue;
            daftar[key] = t.gameObject;
        }
        if (daftar.Count == 0) throw new System.InvalidOperationException("Tidak ada model. Cek FBX dan .meta di " + sc.path);

        // Seluruh perubahan hanya pada instance Play Mode. Kamera, volume, suara
        // dan haptic dari scene tambahan tidak boleh menggantikan Main Scene.
        var digunakan = new HashSet<Transform>();
        var induk = new HashSet<Transform>();
        foreach (var obj in daftar.Values)
        {
            foreach (var t in obj.GetComponentsInChildren<Transform>(true)) digunakan.Add(t);
            for (var t = obj.transform.parent; t; t = t.parent) induk.Add(t);
        }
        foreach (var t in semua)
        {
            if (!digunakan.Contains(t) && !induk.Contains(t))
            {
                if (!t.parent || induk.Contains(t.parent)) t.gameObject.SetActive(false);
                continue;
            }
            t.gameObject.layer = layerTangan;
            foreach (var c in t.GetComponents<Camera>()) c.enabled = false;
            foreach (var c in t.GetComponents<AudioListener>()) c.enabled = false;
            foreach (var c in t.GetComponents<Light>()) c.enabled = false;
            foreach (var c in t.GetComponents<AudioSource>()) c.enabled = false;
            foreach (var c in t.GetComponents<Collider>()) c.enabled = false;
            foreach (var c in t.GetComponents<Rigidbody>()) c.isKinematic = true;
            foreach (var c in t.GetComponents<MonoBehaviour>())
                if (c && c.GetType().Name == "FeedbackController") c.enabled = false;
        }
        foreach (var obj in daftar.Values) obj.SetActive(false);
        foreach (var t in induk) t.gameObject.SetActive(true);
        int jumlah = daftar.Count;
        if (daftar.TryGetValue("HALO", out var halo)) daftar["HAI"] = halo;
        dimuat = true;
        Debug.Log(Versi + sc.path + " | " + jumlah + " model langsung: " + string.Join(", ", daftar.Keys), this);
        Tampil(tertunda ?? contohAwal, pesanTertunda ?? ("LIVE · " + namaSumber));
    }

    // Jaga referensi material berwarna/bertekstur. Hanya material putih polos
    // atau hilang yang memakai cadangan, kecuali pengguna meminta override.
    static bool Putih(Material m)
    {
        if (!m || !m.shader || !m.shader.isSupported || m.shader.name.Contains("InternalError")) return true;
        var tex = m.HasProperty("_BaseMap") ? m.GetTexture("_BaseMap") :
                  m.HasProperty("_MainTex") ? m.GetTexture("_MainTex") : null;
        if (tex && tex != Texture2D.whiteTexture && tex.width > 4) return false;
        Color c = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") :
                  m.HasProperty("_Color") ? m.GetColor("_Color") : Color.white;
        return Mathf.Min(c.r, c.g, c.b) > 0.47f &&
            Mathf.Max(c.r, c.g, c.b) - Mathf.Min(c.r, c.g, c.b) < .12f;
    }

    Material Cokelat()
    {
        if (cadangan) return cadangan;
        var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard") ??
                     Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
        if (!shader) return null;
        cadangan = new Material(shader) { name = "Cokelat panel (runtime)" };
        if (cadangan.HasProperty("_BaseColor")) cadangan.SetColor("_BaseColor",warnaCokelat);
        if (cadangan.HasProperty("_Color")) cadangan.SetColor("_Color",warnaCokelat);
        if (cadangan.HasProperty("_Smoothness")) cadangan.SetFloat("_Smoothness",0.18f);
        return cadangan;
    }

    void Warna(Renderer r)
    {
        if (!AdaMesh(r)) return;
        if (!asli.TryGetValue(r, out var awalMat))
        {
            awalMat = r.sharedMaterials;
            asli.Add(r, awalMat);
        }
        var mats = awalMat.Length > 0 ? (Material[])awalMat.Clone() : new Material[1];
        for (int i = 0; i < mats.Length; i++)
        {
            var m = mats[i];
            if (materialTangan) m = materialTangan;
            else if (paksaCokelat || !m || (cokelatJikaPutih && Putih(m))) m = Cokelat();
            if (!m) { Debug.LogWarning(Versi + "Isi Material Tangan di Inspector.", r); continue; }
            mats[i] = m;
        }
        if (!mats.SequenceEqual(r.sharedMaterials)) r.sharedMaterials = mats;
    }

    void PerbaruiWarna()
    {
        materialTerakhir = materialTangan;
        warnaTerakhir = warnaCokelat;
        otomatisTerakhir = cokelatJikaPutih;
        paksaTerakhir = paksaCokelat;
        if (cadangan)
        {
            if (cadangan.HasProperty("_BaseColor")) cadangan.SetColor("_BaseColor", warnaCokelat);
            if (cadangan.HasProperty("_Color")) cadangan.SetColor("_Color", warnaCokelat);
        }
        foreach (var r in bagian) if (r) Warna(r);
        berikut = 0;
    }

    // Z asli memakai sebelah dari dua lengan FpsArmsHigh. Slot yang dihapus
    // diarahkan ke satu titik kecil di pergelangan, bukan membekukan seluruh pose.
    void RapikanZ(SkinnedMeshRenderer sk)
    {
        if (!sk.sharedMesh || sk.sharedMesh.bindposeCount != 52) return;
        var bones = sk.bones;
        if (bones.Length != 52 || bones.Take(27).Any(t => !t) || bones.Skip(27).Any(t => t)) return;
        var pergelangan = bones.FirstOrDefault(t => t && t.name == "RightHand");
        if (!pergelangan) return;
        var lipat = new GameObject("Sisi Z tidak terpakai").transform;
        lipat.SetParent(pergelangan, false);
        lipat.localScale = Vector3.one * 0.000001f;
        lipat.gameObject.layer = layerTangan;
        for (int i = 27; i < 52; i++) bones[i] = lipat;
        sk.bones = bones;
    }

    static bool Angka(float n) => !float.IsNaN(n) && !float.IsInfinity(n);
    static bool Aman(Vector3 v) => Angka(v.x) && Angka(v.y) && Angka(v.z);

    void OnEnable()
    {
        if (!kameraUtama) kameraUtama = Camera.main;
        if (!receiver) receiver = FindObjectOfType<UdpGestureReceiver>();
        if (!kameraUtama) { Debug.LogError(Versi + "Isi Kamera Utama di Inspector.", this); return; }
        if (!receiver) Debug.LogWarning(Versi + "Receiver belum terhubung, hanya tes manual.", this);
        if (koleksi && koleksi != transform && !transform.IsChildOf(koleksi) && koleksi.gameObject.scene == gameObject.scene)
            koleksi.gameObject.SetActive(false);
        dimuat = false;
        keluar = false;
        tertunda = pesanTertunda = null;
        teksLabel.text = label = "-";
        aktif = null;
        targetHandY = smoothHandY = 0.5f;
        waktuTrackingTerakhir = -100f;
        if (!panelBawah)
        {
            var panel = GameObject.Find("UI_BottomPanel");
            if (panel) panelBawah = panel.GetComponent<RectTransform>();
        }
        cariModalLagi = 0;
        canvasBawah = panelBawah ? panelBawah.GetComponentInParent<Canvas>() : null;
        tertutup = false;
        awal = kameraUtama.rect;
        maskAwal = kameraUtama.cullingMask;
        // Pilih layer user kosong tanpa mengubah TagManager.
        int layer = 31;
        while (layer >= 8 && LayerMask.LayerToName(layer) != "") layer--;
        if (layer < 8)
        {
            Debug.LogError("[Panduan] Tidak ada layer user kosong.",this);
            return;
        }
        daftar.Clear();
        layerTangan = layer;
        kameraUtama.cullingMask = maskAwal & ~(1 << layer);
        var go = new GameObject("Kamera Panduan (otomatis)");
        go.transform.SetParent(transform,false);
        preview = go.AddComponent<Camera>();
        preview.enabled = false;
        preview.cullingMask = 1 << layer;
        preview.clearFlags = CameraClearFlags.SolidColor;
        preview.backgroundColor = new Color32(14,35,52,255);
        preview.orthographic = true;
        BisindoPreviewBudget.Siapkan(preview);
        int sisi = Mathf.Clamp(resolusiPanduan,192,640);
        target = new RenderTexture(sisi,sisi,24,RenderTextureFormat.ARGB32)
        {
            name = "BISINDO - Panduan kanan", filterMode = FilterMode.Bilinear,
            useMipMap = false, autoGenerateMips = false, antiAliasing = 1
        };
        target.Create();
        preview.targetTexture = target;
        if (receiver) receiver.onPacketReceived.AddListener(Terima);
        siap = true;
        try { Muat(); }
        catch (System.Exception ex) { Gagal(ex.Message); }
    }

    void Terima(AgentPacket p)
    {
        if (p == null) return;
#if UNITY_EDITOR
        if (Time.unscaledTime < tahanUji) return;
#endif

        // Posisi vertikal dari kamera sensor: 0 = atas, 1 = bawah.
        // hand_pos sudah merupakan pusat gabungan tangan dari Python.
        if (p.hand_count > 0 && p.hand_pos != null && p.hand_pos.Length >= 2)
        {
            float y = p.hand_pos[1];
            if (!float.IsNaN(y) && !float.IsInfinity(y) && y >= 0f && y <= 1f)
            {
                targetHandY = y;
                waktuTrackingTerakhir = Time.unscaledTime;
            }
        }

        // Model tetap berganti hanya pada keputusan label baru.

        if (p.status == "CANCELLED") { Tampil(contohAwal,"LIVE · " + namaSumber); return; }
        if (p.new_label && !string.IsNullOrWhiteSpace(p.label))
        {
            string status = "Confidence: " + Mathf.RoundToInt(100*Mathf.Clamp01(p.confidence)) + "%";
            // Paket pengulangan huruf tidak boleh terus me-reset animasi ke frame nol.
            if (aktif && label == Kunci(p.label) && MasihBerjalan()) { info = status; return; }
            Tampil(p.label, status);
        }
    }

    Animator[] pemain = new Animator[0];
    bool MasihBerjalan()
    {
        if (!bergerak) return true;
        foreach (var a in pemain)
        {
            if (!a || !a.isActiveAndEnabled || !a.runtimeAnimatorController || !a.isInitialized || a.layerCount == 0) continue;
            var state = a.GetCurrentAnimatorStateInfo(0);
            if (a.IsInTransition(0) || state.loop || state.normalizedTime < 1f) return true;
        }
        return false;
    }

    void MulaiPose()
    {
        if (!aktif || !aktif.activeInHierarchy) return;
        foreach (var a in pemain)
        {
            if (!a || !a.isActiveAndEnabled || !a.runtimeAnimatorController) continue;
            a.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            a.updateMode = AnimatorUpdateMode.UnscaledTime;
            // Tetap gunakan default state, transisi dan clip dari controller aslinya.
            a.Update(0f);
        }
    }

    void Tampil(string nama, string pesan)
    {
        if (!siap) return;
        if (!dimuat) { tertunda = nama; pesanTertunda = pesan; return; }
        if (aktif) aktif.SetActive(false);
        berikut = 0;
        punyaGambar = false;
        label = Kunci(nama);
        teksLabel.text = label;
        info = pesan;
        radius = 0;
        pusatValid = false;
        preview.enabled = false;
        if (!daftar.TryGetValue(label, out aktif) || !aktif)
        {
            info = "Model belum tersedia";
            Debug.LogWarning(Versi + "Tidak menemukan mesh " + label + " di " + jalur + ". Cek prefab dan file .meta.", this);
            return;
        }
        aktif.SetActive(!tertutup);
        bagian = aktif.GetComponentsInChildren<Renderer>(true);
        // Jangan menebak pose statis berdasarkan huruf: A juga bisa berotasi.
        bergerak = false;
        putaranDekoratif = false;
        pemain = aktif.GetComponentsInChildren<Animator>(true);
        foreach (var a in pemain)
        {
            if (!a || !a.enabled) continue;
            var clips = a.runtimeAnimatorController ? a.runtimeAnimatorController.animationClips : null;
            if (clips == null || !clips.Any(c => c))
            {
                if (label == "J" || label == "HALO")
                    Debug.LogWarning(Versi + label + ": Animator tanpa clip di " + a.name + ". Periksa controller dan .meta.", a);
                continue;
            }
            a.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            // Jangan ikut memutar kamera untuk klip isyarat J atau kata.
            if (a.transform == aktif.transform && Huruf(label) && label != "J" &&
                clips.All(c => !c || c.name.Trim() == "360"))
                putaranDekoratif = true;
            // Panel hanya untuk visual: jangan kirim AnimationEvent demo ke aplikasi.
            a.fireEvents = false;
            bergerak = true;
        }
        MulaiPose();
        foreach (var a in aktif.GetComponentsInChildren<Animation>(true))
            if (a && a.enabled) bergerak = true;
        if (aktif.GetComponentInChildren<ParticleSystem>(true)) bergerak = true;
        foreach (var r in bagian)
        {
            if (!r) continue;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            if (r is SkinnedMeshRenderer sk)
            {
                if (label == "Z") RapikanZ(sk);
                sk.updateWhenOffscreen = true;
            }
        }
        PerbaruiWarna();
        if (!bergerak)
            Debug.LogWarning(Versi + label + " di " + jalur + " tidak punya controller/clip aktif. Periksa Animator di scene sumber.", aktif);
    }

    Quaternion ArahPanel()
    {
        // Pada scene tangan, tangan kiri dan kanan huruf A terpisah sepanjang
        // sumbu Z. Arah +X menampilkannya berdampingan, bukan bertumpuk.
        if (modeKamera == TampilanKamera.Manual) return Quaternion.Euler(sudut);
        Vector3 depan = Vector3.right;
        if (modeKamera == TampilanKamera.DepanTetap && putaranDekoratif && aktif)
        {
            Vector3 arah = aktif.transform.right;
            arah.y = 0f;
            if (arah.sqrMagnitude > .0001f) depan = arah.normalized;
        }
        return Quaternion.LookRotation(depan, Vector3.up);
    }

    void OnApplicationFocus(bool fokus) { if(fokus) berikut = 0; }

    void LateUpdate()
    {
        if (!siap || !kameraUtama || !preview) return;
        int w = Mathf.Max(1,Screen.width), h = Mathf.Max(1,Screen.height);
        batas = Mathf.RoundToInt(w*(1-lebarPanel));
        // Pertahankan layout webcam terbaru: memenuhi tinggi layar,
        // tanpa masuk ke kolom panduan di sebelah kanan.
        Rect area = new Rect(0f, 0f, (float)batas / w, 1f);
        if (kameraUtama.rect != area) kameraUtama.rect = area;

        if (Time.unscaledTime - waktuTrackingTerakhir > tahanPosisi)
            targetHandY = 0.5f;
        float blend = 1f - Mathf.Exp(-Mathf.Max(0.1f,kecepatanMengikuti) *
            Time.unscaledDeltaTime);
        smoothHandY = Mathf.Lerp(smoothHandY, targetHandY, blend);
        // Layar tetap diperbarui setiap frame. Hanya kamera kedua yang dijadwalkan.
        bool tutup = jedaSaatDemo && DemoTerbuka();
        if (tertutup != tutup)
        {
            tertutup = tutup;
            if (aktif) aktif.SetActive(!tutup);
            if (!tutup) MulaiPose();
            berikut = 0;
        }
        if (!aktif || tutup)
        {
            if (preview.enabled) preview.enabled = false;
            return;
        }
        if (KelirBerubah) PerbaruiWarna();
        if (!target.IsCreated())
        {
            punyaGambar = false;
            if (!target.Create()) { preview.enabled = false; return; }
        }
#if UNITY_EDITOR
        AmatiJ();
#endif
        Quaternion q = ArahPanel();
        bool modeBaru = modeKamera != modeTerakhir;
        bool setelanBaru = modeBaru || (modeKamera == TampilanKamera.Manual && arahTerakhir != q);
        if (setelanBaru) { pusatValid = false; radius = 0f; }
        bool paksa = !punyaGambar || setelanBaru || ruangTerakhir != ruangModel || berikut <= 0;
        bool butuh = paksa || !simpanPoseStatis || bergerak;
        if (!butuh || !BisindoPreviewBudget.Waktunya(ref berikut, fpsPanduan, paksa))
        {
            if (preview.enabled) preview.enabled = false;
            return;
        }
        Bounds b = new Bounds();
        bool ada = false;
        foreach (var r in bagian)
        {
            if (!r || !r.enabled || !r.gameObject.activeInHierarchy || r.forceRenderingOff) continue;
            Bounds rb = r.bounds;
            if (!Aman(rb.center) || !Aman(rb.extents)) continue;
            if (!ada) b = rb; else b.Encapsulate(rb);
            ada = true;
        }
        if (!ada)
        {
            preview.enabled = false; punyaGambar = false; return;
        }
        // Jangan ikut menggeser kamera setiap frame: perpindahan tangan
        // pada klip sumber harus terlihat, bukan selalu kembali ke tengah.
        Vector3 pusat = b.center;
        if (label == "J" || label.Length > 1)
        {
            if (!pusatValid) { pusatPosePertama = b.center; pusatValid = true; }
            pusat = pusatPosePertama;
        }
        Vector3 kanan = q * Vector3.right, atas = q * Vector3.up;
        Vector3 e = b.extents, offset = b.center - pusat;
        float Batas(Vector3 arah) => Mathf.Abs(arah.x)*e.x + Mathf.Abs(arah.y)*e.y +
            Mathf.Abs(arah.z)*e.z + Mathf.Abs(Vector3.Dot(offset, arah));
        float perlu = Mathf.Max(Batas(kanan), Batas(atas));
        perlu = Mathf.Max(.0001f, perlu);
        // Jangan mengunci bounds impor yang terlalu besar pada frame pertama.
        if (radius < perlu) radius = perlu;
        else radius = Mathf.Lerp(radius, perlu, 1f - Mathf.Exp(-2f * Time.unscaledDeltaTime));
        preview.orthographicSize = radius*ruangModel;
        float d = Mathf.Max(Mathf.Max(1f, radius*3f), Batas(q * Vector3.forward) + 0.1f);
        Vector3 posisi = pusat - q * Vector3.forward * d;
        if (modeKamera != TampilanKamera.Manual) posisi.y = pusat.y;
        preview.transform.SetPositionAndRotation(posisi, q);
        preview.nearClipPlane = .001f;
        preview.farClipPlane = 2*d+1;
        if (!preview.enabled) preview.enabled = true;
        punyaGambar = true;
        modeTerakhir = modeKamera;
        arahTerakhir = q;
        ruangTerakhir = ruangModel;
    }

    static void Kotak(Rect r, Color warna)
    {
        if (r.width <= 0 || r.height <= 0) return;
        GUI.color = warna;
        GUI.DrawTexture(r,Texture2D.whiteTexture);
        GUI.color = Color.white;
    }
    float TinggiKolom()
    {
        float h = Screen.height;
        if (!panelBawah) return h * 0.79f;
        panelBawah.GetWorldCorners(sudutPanel);
        if (!canvasBawah) canvasBawah = panelBawah.GetComponentInParent<Canvas>();
        Canvas root = canvasBawah ? canvasBawah.rootCanvas : null;
        Camera cam = root && root.renderMode != RenderMode.ScreenSpaceOverlay
            ? (root.worldCamera ? root.worldCamera : kameraUtama)
            : null;
        float atas = RectTransformUtility.WorldToScreenPoint(cam, sudutPanel[1]).y;
        if (float.IsNaN(atas) || float.IsInfinity(atas) || atas <= 0 || atas >= h)
            return h * 0.79f;
        return Mathf.Clamp(h - atas, 1f, h);
    }

    void OnGUI()
    {
        if (!siap || Event.current.type != EventType.Repaint || !kameraUtama) return;
        Color old = GUI.color;
        int depth = GUI.depth;
        GUI.depth = 10;
        try
        {
            float w = Screen.width - batas;
            float h = Screen.height;
            float tinggi = TinggiKolom();
            if (w <= 16f || tinggi <= 16f) return;
            Color bg = new Color32(10,26,41,255);
            Color biru = new Color32(46,134,193,255);

            // Latar tetap di kolom kanan. Tidak menutupi webcam.
            Kotak(new Rect(batas,0,w,tinggi),bg);

            float margin = Mathf.Min(6f, tinggi * 0.025f);
            float cardWidth = w - margin * 2f;
            float cardHeight = handLocked
                ? Mathf.Min(tinggi * Mathf.Clamp(rasioTinggiPanduan,0.45f,0.85f),
                            tinggi - margin * 2f)
                : tinggi - margin * 2f;
            float cardX = batas + margin;

            // Kamera utama memiliki viewport terpisah dari kolom kanan.
            // Proyeksikan koordinat vertikal sensor ke koordinat IMGUI.
            Rect viewport = kameraUtama.pixelRect;
            float handY = h - viewport.yMax + smoothHandY * viewport.height;
            float cardY = handLocked
                ? Mathf.Clamp(handY - cardHeight * 0.5f, margin,
                    Mathf.Max(margin, tinggi-cardHeight-margin))
                : margin;

            Kotak(new Rect(cardX-1,cardY-1,cardWidth+2,cardHeight+2),biru);
            Kotak(new Rect(cardX,cardY,cardWidth,cardHeight),
                new Color32(16,39,57,255));
            Kotak(new Rect(cardX,cardY,cardWidth,cardHeight*0.15f),biru);

            if (gaya == null) gaya = new GUIStyle(GUI.skin.label);
            var style = gaya;
            style.wordWrap = false;
            style.alignment = TextAnchor.MiddleCenter;
            style.normal.textColor = Color.white;
            style.fontStyle = FontStyle.Bold;
            style.fontSize = Mathf.Clamp((int)(cardWidth*0.075f),10,22);
            GUI.Label(new Rect(cardX,cardY,cardWidth,cardHeight*0.15f),
                "PANDUAN 3D", style);

            Rect foto = new Rect(cardX+cardWidth*0.05f, cardY+cardHeight*0.18f,
                                 cardWidth*0.90f,cardHeight*0.52f);
            GUI.color = Color.white;
            if (punyaGambar && target && target.IsCreated())
                GUI.DrawTexture(foto,target,ScaleMode.ScaleToFit,false);
            else
                GUI.Label(foto,"—",style);

            // Sesuaikan font jika label berupa kata panjang.
            style.fontSize = Mathf.Clamp((int)(cardWidth/Mathf.Max(5,label.Length)),10,30);
            while (style.fontSize > 9 &&
                   style.CalcSize(teksLabel).x > cardWidth - 6f)
                style.fontSize--;
            GUI.Label(new Rect(cardX,cardY+cardHeight*0.72f,cardWidth,cardHeight*0.14f),
                label,style);

            style.fontSize = Mathf.Clamp((int)(cardWidth*0.065f),10,18);
            style.fontStyle = FontStyle.Normal;
            style.wordWrap = true;
            GUI.Label(new Rect(cardX+3,cardY+cardHeight*0.86f,cardWidth-6,cardHeight*0.12f),
                info,style);

            Kotak(new Rect(batas,0,2f,tinggi),biru);
            Kotak(new Rect(batas,tinggi-2f,w,2f),biru);
        }
        finally
        {
            GUI.color = old;
            GUI.depth = depth;
        }
    }

    bool keluar;
    void OnApplicationQuit() { keluar = true; }

    void OnDisable()
    {
#if UNITY_EDITOR
        tahanUji = 0;
        pengamatan = null;
#endif
        if (receiver) receiver.onPacketReceived.RemoveListener(Terima);
        if (!siap) return;
        siap = false;
        generasi++;
        dimuat = false;
        if (!keluar && sumber.IsValid() && sumber.isLoaded)
        {
            foreach (var root in sumber.GetRootGameObjects()) root.SetActive(false);
            if (Application.isPlaying && SceneManager.sceneCount > 1) SceneManager.UnloadSceneAsync(sumber);
        }
        sumber = default;
        daftar.Clear();
        aktif = null;
        asli.Clear();
        if (cadangan) Destroy(cadangan);
        cadangan = null;
        punyaGambar = false;
        gaya = null;
        if (kameraUtama) { kameraUtama.rect=awal; kameraUtama.cullingMask=maskAwal; }
        if (preview) { preview.enabled=false; preview.targetTexture=null; Destroy(preview.gameObject); }
        if (target) { target.Release(); Destroy(target); }
    }
    [ContextMenu("Tes A saat Play")] void TesA() => Tampil("A","Uji manual");
    [ContextMenu("Tes B saat Play")] void TesB() => Tampil("B","Uji manual");
#if UNITY_EDITOR
    const string Log = Versi;
    [MenuItem("Tools/BISINDO/Pilih Scene Tangan")]
    static void Pilih()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            EditorUtility.DisplayDialog("Panduan LIVE", "Hentikan Play dahulu.", "OK");
            return;
        }
        var main = SceneManager.GetActiveScene();
        var pilihan = Selection.activeObject as SceneAsset;
        if (!pilihan || AssetDatabase.GetAssetPath(pilihan) == main.path)
        {
            EditorUtility.DisplayDialog("Panduan LIVE", "Klik sekali file scene tangan di Project, lalu pilih menu ini.", "OK");
            return;
        }
        var panels = main.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<PanduanBisindo>(true)).ToArray();
        if (panels.Length != 1)
        {
            EditorUtility.DisplayDialog("Panduan LIVE", "Main Scene harus memiliki tepat satu PanduanBisindo.", "OK");
            return;
        }
        var p = panels[0];
        Undo.RecordObject(p, "Pilih scene sumber");
        p.sceneTangan = pilihan;
        p.jalurPilihan = AssetDatabase.GetAssetPath(pilihan);
        EditorUtility.SetDirty(p);
        if (PrefabUtility.IsPartOfPrefabInstance(p)) PrefabUtility.RecordPrefabInstancePropertyModifications(p);
        EditorSceneManager.MarkSceneDirty(main);
        Selection.activeGameObject = p.gameObject;
        Debug.Log(Versi + p.jalurPilihan + " dipilih. Simpan Main Scene, lalu Play.", p);
    }

    // Khusus Editor. Saat uji, hasil UDP tidak mengganti panel selama 6 detik.
    // Periksa perubahan aktual pada tulang/objek, bukan sekadar status enabled.
    float tahanUji, selesaiUjiJ;
    Transform[] pengamatan;
    Quaternion[] rotasiAwal;
    Vector3[] posisiAwal;
    void MulaiUjiJ()
    {
        var daftarAnimator = pemain.Where(a => a && a.isActiveAndEnabled && a.runtimeAnimatorController)
            .Select(a => a.name + " -> " + a.runtimeAnimatorController.name).ToArray();
        var warna = bagian.Where(AdaMesh).SelectMany(r => r.sharedMaterials)
            .Select(m => m ? m.name + " [" + AssetDatabase.GetAssetPath(m) + "]" : "MISSING").Distinct();
        Debug.Log(Log + "Tes J | " + jalur + " | " + string.Join(", ", daftarAnimator)
            + " | material: " + string.Join(", ", warna), aktif);
        pengamatan = aktif.GetComponentsInChildren<Transform>(true);
        rotasiAwal = pengamatan.Select(t => t.localRotation).ToArray();
        posisiAwal = pengamatan.Select(t => t.localPosition).ToArray();
        selesaiUjiJ = Time.unscaledTime + 4f;
    }
    void AmatiJ()
    {
        if (pengamatan == null) return;
        if (label != "J" || !aktif) { pengamatan = null; return; }
        for (int i = 0; i < pengamatan.Length; i++)
        {
            var t = pengamatan[i];
            if (!t || !t.gameObject.activeInHierarchy) continue;
            if (Quaternion.Angle(rotasiAwal[i], t.localRotation) > 0.1f ||
                (posisiAwal[i] - t.localPosition).sqrMagnitude > 1e-9f)
            {
                Debug.Log(Log + "J: perubahan transform terukur pada " +
                    AnimationUtility.CalculateTransformPath(t, aktif.transform), aktif);
                pengamatan = null;
                return;
            }
        }
        if (Time.unscaledTime < selesaiUjiJ) return;
        Debug.LogWarning(Log + "J: transform tidak berubah dalam 4 detik. Periksa default state, transisi, dan jalur bone pada clip sumber.", aktif);
        pengamatan = null;
    }

    // Uji hanya panel: tidak menyimulasikan UDP, suara, atau balok.
    // Alternatif bila tampilan Inspector tidak menampilkan seluruh field.
    [MenuItem("Tools/BISINDO/Kamera Panel/Sejajar")]
    static void LihatSejajar() => AturKamera(TampilanKamera.Sejajar);
    [MenuItem("Tools/BISINDO/Kamera Panel/Depan Tetap")]
    static void LihatDepan() => AturKamera(TampilanKamera.DepanTetap);
    [MenuItem("Tools/BISINDO/Kamera Panel/Manual")]
    static void LihatManual() => AturKamera(TampilanKamera.Manual);
    static void AturKamera(TampilanKamera mode)
    {
        var panel = SceneManager.GetActiveScene().GetRootGameObjects()
            .SelectMany(o => o.GetComponentsInChildren<PanduanBisindo>(true))
            .FirstOrDefault(p => p.isActiveAndEnabled);
        if (!panel) { Debug.LogWarning(Log + "Buka Main Scene dan aktifkan PanduanBisindo."); return; }
        if (!Application.isPlaying) Undo.RecordObject(panel, "Mode Kamera Panduan");
        panel.modeKamera = mode;
        if (mode != TampilanKamera.Manual) panel.sudut = new Vector3(0f,90f,0f);
        panel.berikut = 0;
        if (!Application.isPlaying)
        {
            if (PrefabUtility.IsPartOfPrefabInstance(panel)) PrefabUtility.RecordPrefabInstancePropertyModifications(panel);
            EditorUtility.SetDirty(panel);
            EditorSceneManager.MarkSceneDirty(panel.gameObject.scene);
        }
        Debug.Log(Log + "Kamera panel: " + mode, panel);
    }

    [MenuItem("Tools/BISINDO/Tes Model/A")] static void UjiA() => Uji("A");
    [MenuItem("Tools/BISINDO/Tes Model/J")] static void TesJ() => Uji("J");
    [MenuItem("Tools/BISINDO/Tes Model/HALO")] static void TesHalo() => Uji("HALO");
    [MenuItem("Tools/BISINDO/Tes Model/PERKENALKAN")] static void TesKenalan() => Uji("PERKENALKAN");
    [MenuItem("Tools/BISINDO/Tes Model/NAMA")] static void TesNama() => Uji("NAMA");
    [MenuItem("Tools/BISINDO/Tes Model/Z")] static void TesZ() => Uji("Z");

    static void Uji(string key)
    {
        if (!Application.isPlaying)
        {
            EditorUtility.DisplayDialog("Tes Model", "Tekan Play dahulu.", "OK");
            return;
        }
        var panels = SceneManager.GetActiveScene().GetRootGameObjects()
            .SelectMany(x => x.GetComponentsInChildren<PanduanBisindo>(true))
            .Where(p => p.isActiveAndEnabled && p.siap).ToArray();
        if (panels.Length != 1)
        {
            Debug.LogError(Log + "Periksa PanduanBisindo, Receiver dan Kamera Utama. Panel siap: " + panels.Length);
            return;
        }
        var panel = panels[0];
        if (panel.jedaSaatDemo && panel.DemoTerbuka())
        {
            Debug.LogWarning(Log + "Tutup Panduan Pengguna dahulu.", panel);
            return;
        }
        if (!panel.dimuat) { Debug.LogWarning(Log + "Scene tangan belum siap. Cek Console.", panel); return; }
        panel.tahanUji = Time.unscaledTime + 6f;
        panel.pengamatan = null;
        panel.Tampil(key, "Uji manual");
        if (key == "J" && panel.aktif) panel.MulaiUjiJ();
        if (!panel.aktif) return;
        if (!panel.aktif.GetComponentsInChildren<Renderer>().Any(r => AdaMesh(r) && r.enabled && !r.forceRenderingOff))
            Debug.LogWarning(Log + key + " tidak punya mesh aktif. Periksa objek di koleksi.", panel.aktif);
        else Debug.Log(Log + key + " aktif. Cek tampilan di Game.", panel.aktif);
    }
#endif
}

// Dipakai hanya oleh kedua kamera RenderTexture. Kamera AR dan webcam tidak diubah.
internal static class BisindoPreviewBudget
{
    internal static void Siapkan(Camera cam)
    {
        cam.allowHDR = false;
        cam.allowMSAA = false;
        cam.useOcclusionCulling = false;
        var urp = cam.GetUniversalAdditionalCameraData();
        urp.renderShadows = false;
        urp.renderPostProcessing = false;
        urp.requiresColorOption = CameraOverrideOption.Off;
        urp.requiresDepthOption = CameraOverrideOption.Off;
    }

    // Deadline absolut menghindari 24 fps turun ke 20 fps pada layar 60 Hz.
    // Setelah tersendat, lewati jatah yang tertinggal; jangan merender beruntun.
    internal static bool Waktunya(ref double berikut, int fps, bool paksa)
    {
        double sekarang = Time.unscaledTimeAsDouble;
        if (fps <= 0) { berikut = sekarang + 1e-6; return true; }
        if (!paksa && sekarang + 1e-6 < berikut) return false;
        double periode = 1.0 / fps;
        berikut = paksa || berikut <= 0 || sekarang - berikut >= periode
            ? sekarang + periode : berikut + periode;
        return true;
    }
}
