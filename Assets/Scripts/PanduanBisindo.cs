// Unity 2022.3 | Assets/Scripts (bukan Editor)
// Buka Main Scene -> Tools/BISINDO/Pasang Panduan Kanan.
using UnityEngine;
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
    public Transform koleksi;
    [Range(.18f,.32f)] public float lebarPanel = .23f;
    public Vector3 sudut = new Vector3(41.47f,90,0);
    [Range(1.02f,2f)] public float ruangModel = 1.18f;
    public string contohAwal = "A";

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

    void OnEnable()
    {
        if (!kameraUtama || !koleksi || !receiver)
        {
            Debug.LogError("[Panduan] Referensi kurang. Jalankan ulang menu pemasangan.",this);
            return;
        }
        targetHandY = smoothHandY = 0.5f;
        waktuTrackingTerakhir = -100f;
        if (!panelBawah)
        {
            var panel = GameObject.Find("UI_BottomPanel");
            if (panel) panelBawah = panel.GetComponent<RectTransform>();
        }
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
        foreach (Transform t in koleksi)
        {
            t.gameObject.SetActive(false);
            daftar[Kunci(t.name)] = t.gameObject;
            foreach (Transform c in t.GetComponentsInChildren<Transform>(true))
                c.gameObject.layer = layer;
        }
        kameraUtama.cullingMask = maskAwal & ~(1 << layer);
        var go = new GameObject("Kamera Panduan (otomatis)");
        go.transform.SetParent(transform,false);
        preview = go.AddComponent<Camera>();
        preview.enabled = false;
        preview.cullingMask = 1 << layer;
        preview.clearFlags = CameraClearFlags.SolidColor;
        preview.backgroundColor = new Color32(14,35,52,255);
        preview.orthographic = true;
        target = new RenderTexture(640,640,24);
        target.Create();
        preview.targetTexture = target;
        koleksi.gameObject.SetActive(true);
        receiver.onPacketReceived.AddListener(Terima);
        siap = true;
        Tampil(contohAwal,"Contoh awal");
        LateUpdate();
    }

    void Terima(AgentPacket p)
    {
        if (p == null) return;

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

        if (p.status == "CANCELLED") { Tampil(contohAwal,"Contoh awal"); return; }
        if (p.new_label && !string.IsNullOrWhiteSpace(p.label))
            Tampil(p.label,"Confidence: " + Mathf.RoundToInt(100*Mathf.Clamp01(p.confidence)) + "%");
    }

    void Tampil(string nama, string pesan)
    {
        if (!siap) return;
        if (aktif) aktif.SetActive(false);
        label = Kunci(nama);
        info = pesan;
        radius = 0;
        preview.enabled = false;
        if (!daftar.TryGetValue(label, out aktif) || !aktif)
        {
            info = "Model belum tersedia";
            Debug.LogWarning("[Panduan] Tidak ada model: " + label);
            return;
        }
        aktif.SetActive(true);
        bagian = aktif.GetComponentsInChildren<Renderer>(true);
        foreach (var a in aktif.GetComponentsInChildren<Animator>(true))
            a.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        foreach (var r in bagian)
            if (r is SkinnedMeshRenderer sk) sk.updateWhenOffscreen = true;
        Debug.Log("[Panduan] " + label + " | " + pesan);
    }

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
        if (!aktif) return;
        Bounds b = new Bounds();
        bool ada = false;
        foreach (var r in bagian)
        {
            if (!r || !r.enabled || !r.gameObject.activeInHierarchy) continue;
            if (!ada) b = r.bounds; else b.Encapsulate(r.bounds);
            ada = true;
        }
        if (!ada) { preview.enabled = false; return; }
        radius = Mathf.Max(radius, Mathf.Max(.0001f,b.extents.magnitude));
        preview.orthographicSize = radius*ruangModel;
        float d = Mathf.Max(1,radius*3);
        Quaternion q = Quaternion.Euler(sudut);
        preview.transform.SetPositionAndRotation(b.center - q*Vector3.forward*d,q);
        preview.nearClipPlane = .001f;
        preview.farClipPlane = d+radius*3+1;
        preview.enabled = true;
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
        Canvas canvas = panelBawah.GetComponentInParent<Canvas>();
        Canvas root = canvas ? canvas.rootCanvas : null;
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

            var style = new GUIStyle(GUI.skin.label);
            style.alignment = TextAnchor.MiddleCenter;
            style.normal.textColor = Color.white;
            style.fontStyle = FontStyle.Bold;
            style.fontSize = Mathf.Clamp((int)(cardWidth*0.075f),10,22);
            GUI.Label(new Rect(cardX,cardY,cardWidth,cardHeight*0.15f),
                "PANDUAN 3D", style);

            Rect foto = new Rect(cardX+cardWidth*0.05f, cardY+cardHeight*0.18f,
                                 cardWidth*0.90f,cardHeight*0.52f);
            if (preview && preview.enabled)
                GUI.DrawTexture(foto,target,ScaleMode.ScaleToFit,false);
            else
                GUI.Label(foto,"—",style);

            // Sesuaikan font jika label berupa kata panjang.
            style.fontSize = Mathf.Clamp((int)(cardWidth/Mathf.Max(5,label.Length)),10,30);
            while (style.fontSize > 9 &&
                   style.CalcSize(new GUIContent(label)).x > cardWidth - 6f)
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

    void OnDisable()
    {
        if (receiver) receiver.onPacketReceived.RemoveListener(Terima);
        if (!siap) return;
        siap = false;
        if (kameraUtama) { kameraUtama.rect=awal; kameraUtama.cullingMask=maskAwal; }
        if (koleksi) koleksi.gameObject.SetActive(false);
        if (preview) { preview.enabled=false; preview.targetTexture=null; Destroy(preview.gameObject); }
        if (target) { target.Release(); Destroy(target); }
    }
    [ContextMenu("Tes A saat Play")] void TesA() => Tampil("A","Uji manual");
    [ContextMenu("Tes B saat Play")] void TesB() => Tampil("B","Uji manual");
#if UNITY_EDITOR
    [MenuItem("Tools/BISINDO/Pasang Panduan Kanan")]
    static void Pasang()
    {
        Scene main = SceneManager.GetActiveScene();
        if (EditorApplication.isPlayingOrWillChangePlaymode || main.name != "Main Scene")
        {
            EditorUtility.DisplayDialog("BISINDO","Keluar dari Play Mode dan buka Main Scene.","OK");
            return;
        }
        const string path = "Assets/Scenes/tangan.unity";
        if (!AssetDatabase.LoadAssetAtPath<SceneAsset>(path))
        {
            Debug.LogError("[Panduan] Tidak ditemukan: "+path);
            return;
        }
        var roots = main.GetRootGameObjects();
        var semua = roots.SelectMany(x=>x.GetComponentsInChildren<MonoBehaviour>(true))
            .Where(x=>x!=null).ToArray();
        var udp = semua.OfType<UdpGestureReceiver>().FirstOrDefault(x=>x.isActiveAndEnabled);
        var cam = roots.SelectMany(x=>x.GetComponentsInChildren<Camera>(true))
            .FirstOrDefault(x=>x.name=="Main Camera" && x.isActiveAndEnabled);
        if (!cam || !udp)
        {
            Debug.LogError("[Panduan] Main Camera atau UdpGestureReceiver aktif tidak ditemukan.");
            return;
        }
        if (!EditorUtility.DisplayDialog("Pasang Panduan Kanan",
            "Salin model tangan ke Main Scene dan nonaktifkan panel panduan lama. Tidak menyimpan otomatis. Gunakan Undo untuk membatalkan.","Pasang","Batal")) return;
        Scene sumber = SceneManager.GetSceneByPath(path);
        bool buka = !sumber.isLoaded;
        if (buka) sumber = EditorSceneManager.OpenScene(path,OpenSceneMode.Additive);
        Undo.IncrementCurrentGroup();
        int grup = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Pasang Panduan Kanan");
        try
        {
            SceneManager.SetActiveScene(main);
            var daftarObj = sumber.GetRootGameObjects().SelectMany(x=>x.GetComponentsInChildren<Transform>(true)).ToArray();
            string[] kata = {"HALO","HAI","AKU","SAYA","NAMA","PERKENALKAN","MANTAP","KURANG MANTAP","OK","KAMU","SELAMAT PAGI"};
            var model = new Dictionary<string,Transform>();
            foreach (var obj in daftarObj)
            {
                string key = Kunci(obj.name);
                bool huruf = key.Length==1 && key[0]>='A' && key[0]<='Z';
                if (!huruf && !kata.Contains(key)) continue;
                if (!obj.GetComponentsInChildren<Renderer>(true).Any(r=>r is MeshRenderer || r is SkinnedMeshRenderer)) continue;
                if (!model.ContainsKey(key)) model.Add(key,obj);
            }
            if (model.Count==0) { Debug.LogError("[Panduan] Tidak ada model bernama A-Z atau kata di tangan.unity."); return; }
            var lama = semua.OfType<PanduanBisindo>().FirstOrDefault(x=>x.name=="BISINDO_PanduanKanan");
            var root = new GameObject("BISINDO_PanduanKanan");
            Undo.RegisterCreatedObjectUndo(root,"Buat panduan");
            var p = Undo.AddComponent<PanduanBisindo>(root);
            p.receiver=udp;
            p.kameraUtama=cam;
            var kameraAsal = daftarObj.FirstOrDefault(t=>t.name=="Main Camera" && t.GetComponent<Camera>());
            if (kameraAsal) p.sudut=kameraAsal.eulerAngles;
            p.contohAwal = model.ContainsKey("A") ? "A" : model.Keys.First();
            var wadah = new GameObject("Koleksi (otomatis)");
            wadah.SetActive(false);
            wadah.transform.SetParent(root.transform,false);
            wadah.transform.localPosition=new Vector3(150,150,150);
            p.koleksi=wadah.transform;
            foreach (var pair in model)
            {
                var copy=Object.Instantiate(pair.Value.gameObject,wadah.transform,false);
                copy.name=pair.Key;
                copy.SetActive(false);
                copy.transform.localPosition=Vector3.zero;
                copy.transform.localRotation=pair.Value.rotation;
                copy.transform.localScale=pair.Value.lossyScale;
                foreach (var x in copy.GetComponentsInChildren<MonoBehaviour>(true)) if(x) x.enabled=false;
                foreach (var x in copy.GetComponentsInChildren<Collider>(true)) x.enabled=false;
                foreach (var x in copy.GetComponentsInChildren<Rigidbody>(true)) x.isKinematic=true;
                foreach (var x in copy.GetComponentsInChildren<Camera>(true)) x.enabled=false;
                foreach (var x in copy.GetComponentsInChildren<AudioSource>(true)) x.enabled=false;
            }
            if(lama) Undo.DestroyObjectImmediate(lama.gameObject);
            foreach(var x in semua)
            {
                if(!x) continue;
                string n=x.GetType().Name;
                if(n=="PanelDebugTester" || n=="MainSceneTriggerBridge" ||
                   n=="TranslationPanelUI" || n=="GestureGuide3DPanel")
                {
                    Undo.RecordObject(x,"Matikan panduan lama");
                    x.enabled=false;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(x);
                }
            }
            foreach(var x in roots)
            {
                if(!x || (x.name!="PanelCanvas_BodyLocked" && x.name!="GuideModelStage")) continue;
                if(cam.transform.IsChildOf(x.transform) || udp.transform.IsChildOf(x.transform)) continue;
                Undo.RecordObject(x,"Sembunyikan panel lama");
                x.SetActive(false);
                PrefabUtility.RecordPrefabInstancePropertyModifications(x);
            }
            EditorUtility.SetDirty(p);
            EditorSceneManager.MarkSceneDirty(main);
            Selection.activeGameObject=root;
            Debug.Log("[Panduan] "+model.Count+" model: "+string.Join(", ",model.Keys)+". Tekan Play.");
        }
        catch(System.Exception ex)
        {
            Undo.RevertAllDownToGroup(grup);
            Debug.LogException(ex);
        }
        finally
        {
            if(buka && sumber.isLoaded) EditorSceneManager.CloseScene(sumber,true);
            Undo.CollapseUndoOperations(grup);
        }
    }
#endif
}
