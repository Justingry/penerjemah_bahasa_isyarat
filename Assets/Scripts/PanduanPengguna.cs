// Unity 2022.3 - simpan di Assets/Scripts, BUKAN Assets/Editor.
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using TMPro;
using System.Linq;
using System.Collections.Generic;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
#endif

[DisallowMultipleComponent]
public sealed class PanduanPengguna : MonoBehaviour
{
    public Button batal;
    public GameObject model;
    public bool gunakanKameraAsal;
    public Vector3 posisiKamera;
    public bool ortografis;
    public float ukuran=5, fov=60;
    Animator[] pemain;
    public Vector3 sudut;
    [Range(.4f,1.5f)] public float kecepatan = 1;
    [Range(.6f,2f)] public float ruang = 1.15f;
    public bool bukaSaatMulai;
    [Header("Optimasi animasi perkenalan")]
    [Range(320,800)] public int lebarTeksturDemo = 512;
    [Tooltip("Batas pembaruan kamera demo saja. 0 = setiap frame.")]
    [Range(0,60)] public int fpsDemo = 30;
    public bool SedangTerbuka => modal && modal.activeInHierarchy;
    double berikut;
    bool gambarDemo;
    Canvas canvasBatal;
    readonly GUIContent konten = new GUIContent();
    static readonly string[] judul = {"1. Siapkan kamera","2. Peragakan isyarat","3. Periksa hasil"};
    static readonly string[] cara = {"Pastikan tangan terlihat jelas dan cukup terang.",
        "Tahan pose atau selesaikan gerakan di depan kamera.",
        "Tunggu balok muncul. Tekan Batal untuk menghapus hasil terakhir."};
    static readonly Color biru = new Color32(46,134,193,255);
    static readonly Color gelap = new Color32(13,32,48,255);
    GameObject ui, modal;
    RectTransform tombol, kartu, ulangArea, tutupArea;
    TMP_FontAsset font;
    string status="";
    GUIStyle tulisan;
    RenderTexture rt;
    Camera kamera;
    Renderer[] renderers;
    bool siap;
    readonly Vector3[] pojok = new Vector3[4];

    RectTransform Kotak(Transform induk,string nama,float x,float y,float w,float h)
    {
        var r = new GameObject(nama,typeof(RectTransform)).GetComponent<RectTransform>();
        r.SetParent(induk,false);
        r.anchorMin=new Vector2(x,y);
        r.anchorMax=new Vector2(x+w,y+h);
        r.offsetMin=r.offsetMax=Vector2.zero;
        return r;
    }
    Image Latar(RectTransform r, Color warna)
    {
        var g=r.gameObject.AddComponent<Image>();
        g.color=warna;
        return g;
    }
    TMP_Text Teks(Transform parent,string s,float x,float y,float w,float h,int ukuran,bool tebal=false)
    {
        var t=Kotak(parent,"Teks",x,y,w,h).gameObject.AddComponent<TextMeshProUGUI>();
        if(font) t.font=font;
        t.text=s;
        t.raycastTarget=false;
        t.alignment=TextAlignmentOptions.Center;
        t.fontStyle=tebal ? FontStyles.Bold : FontStyles.Normal;
        t.enableAutoSizing=true;
        t.fontSizeMin=8;
        t.fontSizeMax=ukuran;
        return t;
    }
    RectTransform Tombol(Transform parent,string judul,float x,float y,float w,float h,UnityEngine.Events.UnityAction klik)
    {
        var r=Kotak(parent,judul,x,y,w,h);
        var g=Latar(r,biru);
        var b=r.gameObject.AddComponent<Button>();
        b.targetGraphic=g;
        b.onClick.AddListener(klik);
        Teks(r,judul,.04f,.06f,.92f,.88f,19,true);
        return r;
    }
#if UNITY_EDITOR || UNITY_STANDALONE_WIN
    [Header("Klik PC - Panduan dan Batal")]
    [Tooltip("Hanya untuk mouse. Pakai onClick cadangan jika Unity tidak mengirim klik normal.")]
    public bool klikCadanganPC = true;
    [Tooltip("Tampilkan hasil pemeriksaan di Console Editor dengan awalan [KlikUI]. F8 untuk menguji Panduan.")]
    public bool logKlikEditor = true;

    Button panduanPC, ulangPC, tutupPC, ditekanPC;
    int klikTerakhir = -1;
    bool lewatCadangan;
    readonly List<RaycastResult> hasilKlik = new List<RaycastResult>(8);

    [System.Diagnostics.Conditional("UNITY_EDITOR")]
    void CatatKlik(string pesan)
    {
        if(logKlikEditor) Debug.Log("[KlikUI] " + pesan, this);
    }

    void SiapkanKlikPC()
    {
        panduanPC = tombol.GetComponent<Button>();
        ulangPC = ulangArea.GetComponent<Button>();
        tutupPC = tutupArea.GetComponent<Button>();
        foreach(var b in new[]{panduanPC, ulangPC, tutupPC})
            b.onClick.AddListener(() => SudahKlik(b));
        batal.onClick.AddListener(CatatBatal);
#if UNITY_EDITOR
        int jumlah = UnityEngine.Object.FindObjectsOfType<EventSystem>().Count(e => e.isActiveAndEnabled);
        CatatKlik($"Siap. EventSystem aktif: {jumlah}. F8 = buka/tutup panduan. " +
            $"Listener Inspector Batal: {batal.onClick.GetPersistentEventCount()}.");
#endif
    }

    void CatatBatal() => SudahKlik(batal);
    void SudahKlik(Button b)
    {
        klikTerakhir = Time.frameCount;
        ditekanPC = null;
        CatatKlik((lewatCadangan ? "Cadangan: " : "onClick normal: ") + b.name);
    }

    static bool DiTombol(Button b, Vector2 pos)
    {
        if(!b || !b.isActiveAndEnabled || !b.IsInteractable()) return false;
        var c = b.GetComponentInParent<Canvas>();
        if(!c || !c.isActiveAndEnabled) return false;
        c = c.rootCanvas;
        Camera cam = c.renderMode == RenderMode.ScreenSpaceOverlay ? null : c.worldCamera;
        if(!RectTransformUtility.RectangleContainsScreenPoint((RectTransform)b.transform,pos,cam)) return false;
        var g = b.targetGraphic;
        return g && g.isActiveAndEnabled && g.raycastTarget && g.Raycast(pos,cam);
    }

    Button CariKlik(Vector2 pos)
    {
        Button a = SedangTerbuka ? ulangPC : panduanPC;
        Button b = SedangTerbuka ? tutupPC : batal;
        Button kandidat = DiTombol(a,pos) ? a : DiTombol(b,pos) ? b : null;
        var es = EventSystem.current;
        GameObject atas = null;
        if(es && es.isActiveAndEnabled)
        {
            hasilKlik.Clear();
            es.RaycastAll(new PointerEventData(es){ position = pos },hasilKlik);
            if(hasilKlik.Count > 0) atas = hasilKlik[0].gameObject;
            hasilKlik.Clear();
        }
        string modul = es && es.currentInputModule ? es.currentInputModule.GetType().Name : "tidak aktif";
        CatatKlik($"Mouse {pos}, modul={modul}, sasaran={(kandidat ? kandidat.name : "-")}, " +
            $"teratas={(atas ? atas.name : "-")}.");
        // Jangan meneruskan klik ke tombol di belakang panel atau dialog lain.
        if(kandidat && atas && atas.GetComponentInParent<Button>() != kandidat)
        {
            CatatKlik("Tertutup oleh " + atas.name + ". Periksa Raycast Target objek ini.");
            return null;
        }
        return kandidat;
    }

    // EventSystem memproses klik di Update. Periksa hasilnya setelah itu, di LateUpdate.
    void PeriksaKlikPC()
    {
        if(!Application.isFocused || !ui.activeInHierarchy)
        {
            ditekanPC = null;
            return;
        }
        bool turun=false, naik=false, uji=false;
        Vector2 pos=Vector2.zero;
#if ENABLE_INPUT_SYSTEM
        var mouse=UnityEngine.InputSystem.Mouse.current;
        if(mouse!=null)
        {
            turun=mouse.leftButton.wasPressedThisFrame;
            naik=mouse.leftButton.wasReleasedThisFrame;
            if(turun || naik) pos=mouse.position.ReadValue();
        }
#if UNITY_EDITOR
        var kb=UnityEngine.InputSystem.Keyboard.current;
        uji=kb!=null && kb.f8Key.wasPressedThisFrame;
#endif
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        if(!turun && !naik)
        {
            turun=Input.GetMouseButtonDown(0);
            naik=Input.GetMouseButtonUp(0);
            if(turun || naik) pos=Input.mousePosition;
        }
#if UNITY_EDITOR
        uji = uji || Input.GetKeyDown(KeyCode.F8);
#endif
#endif
        if(klikTerakhir == Time.frameCount) return;
        if(uji && logKlikEditor)
        {
            ditekanPC=null;
            CatatKlik("F8: menguji panel tanpa mouse.");
            if(SedangTerbuka) Tutup(); else Buka();
            return;
        }
        if(turun) ditekanPC=CariKlik(pos);
        if(!naik) return;
        var b=ditekanPC;
        ditekanPC=null;
        if(!b || CariKlik(pos)!=b || !klikCadanganPC) return;
        lewatCadangan=true;
        try { b.onClick.Invoke(); }
        finally { lewatCadangan=false; }
    }
#endif

    void Start()
    {
        if(!batal){ Debug.LogError("[Panduan] Isi referensi tombol Batal."); return; }
        var asal=batal.GetComponentInChildren<TMP_Text>(true);
        if(asal) font=asal.font;
        ui=new GameObject("UI Panduan Pengguna",typeof(RectTransform),typeof(Canvas),typeof(GraphicRaycaster));
        var c=ui.GetComponent<Canvas>();
        c.renderMode=RenderMode.ScreenSpaceOverlay;
        c.sortingOrder=32767;
        tombol=Tombol(ui.transform,"Panduan",0,0,0,0,Buka);
        var layar=Kotak(ui.transform,"Panduan Awal",0,0,1,1);
        modal=layar.gameObject;
        // Canvas menangani klik; IMGUI menggambar di depan HUD dan Panduan 3D.
        Latar(layar,new Color(0,0,0,0));
        kartu=Kotak(layar,"Cara pakai",0,0,1,1);
        ulangArea=AreaKlik("Putar ulang",.49f,Ulang);
        tutupArea=AreaKlik("Tutup",.732f,Tutup);
        modal.SetActive(false);
        siap=model && model.GetComponentsInChildren<Animator>(true).Any(a=>a.enabled && a.runtimeAnimatorController);
        if(model) model.SetActive(false); // Alokasi kamera dan tekstur hanya saat dibuka.
        Posisi();
#if UNITY_EDITOR || UNITY_STANDALONE_WIN
        SiapkanKlikPC();
#endif
        if(bukaSaatMulai) Buka();
    }

    void Posisi()
    {
        var r=(RectTransform)batal.transform;
        r.GetWorldCorners(pojok);
        if (!canvasBatal) canvasBatal = batal.GetComponentInParent<Canvas>();
        if (!canvasBatal) return;
        var canvas=canvasBatal.rootCanvas;
        Camera cam=canvas.renderMode==RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        Vector2 kiri=RectTransformUtility.WorldToScreenPoint(cam,pojok[0]);
        Vector2 kanan=RectTransformUtility.WorldToScreenPoint(cam,pojok[2]);
        float lebar=Mathf.Max(84,kanan.x-kiri.x);
        Vector2 ukuranTombol = new Vector2(lebar,Mathf.Max(28,kanan.y-kiri.y));
        Vector2 posisiTombol = new Vector2(kiri.x-10-lebar*.5f,(kiri.y+kanan.y)*.5f);
        if(tombol.sizeDelta != ukuranTombol) tombol.sizeDelta = ukuranTombol;
        if(tombol.anchoredPosition != posisiTombol) tombol.anchoredPosition = posisiTombol;
        bool tampil=batal.gameObject.activeInHierarchy;
        if(tombol.gameObject.activeSelf != tampil) tombol.gameObject.SetActive(tampil);
        if(kartu.anchorMin != new Vector2(.5f,.5f) || kartu.anchorMax != new Vector2(.5f,.5f))
        {
            kartu.anchorMin=kartu.anchorMax=new Vector2(.5f,.5f);
            kartu.anchoredPosition=Vector2.zero;
        }
        Vector2 ukuranBaru = UkuranKartu();
        if(kartu.sizeDelta != ukuranBaru) kartu.sizeDelta=ukuranBaru;
    }
    Vector2 UkuranKartu()
    {
        return new Vector2(Mathf.Min(Mathf.Min(Screen.width*.945f,Screen.height*2.1f),1480f),
                           Mathf.Min(Mathf.Min(Screen.height*.93f,Screen.width*.68f),850f));
    }
    RectTransform AreaKlik(string judul,float x,UnityEngine.Events.UnityAction aksi)
    {
        var r=Kotak(kartu,judul,x,.054f,.22f,.12f);
        var img=Latar(r,new Color(1,1,1,0));
        img.raycastTarget=true;
        var b=r.gameObject.AddComponent<Button>();
        b.transition=Selectable.Transition.None;
        b.targetGraphic=img;
        b.onClick.AddListener(aksi);
        return r;
    }
    static void Warna(Rect r,Color warna)
    {
        GUI.color=warna;
        GUI.DrawTexture(r,Texture2D.whiteTexture);
        GUI.color=Color.white;
    }
    void Label(Rect r,string isi,float ukuranTeks,bool tebal,bool tengah,Color warna)
    {
        if(tulisan==null)
            tulisan=new GUIStyle(GUI.skin.label) { padding=new RectOffset(0,0,0,0) };
        tulisan.alignment=tengah?TextAnchor.MiddleCenter:TextAnchor.MiddleLeft;
        tulisan.fontStyle=tebal?FontStyle.Bold:FontStyle.Normal;
        tulisan.wordWrap=true;
        tulisan.richText=false;
        tulisan.normal.textColor=warna;
        tulisan.fontSize=Mathf.Max(12,Mathf.RoundToInt(ukuranTeks));
        var teks=konten;
        teks.text=isi;
        while(tulisan.fontSize>12 && tulisan.CalcHeight(teks,r.width)>r.height)
            tulisan.fontSize--;
        GUI.Label(r,teks,tulisan);
    }
    void OnGUI()
    {
        GUI.depth=-32000;
        if(!modal || !modal.activeInHierarchy) return;
        if(Event.current.type!=EventType.Repaint) return;
        
        Color c=GUI.color, isi=GUI.contentColor;
        Matrix4x4 matriks=GUI.matrix;
        try
        {
            GUI.depth=-32000;
            GUI.matrix=Matrix4x4.identity;
            GUI.contentColor=Color.white;
            var size=UkuranKartu();
            float w=size.x,h=size.y,x=(Screen.width-w)/2,y=(Screen.height-h)/2;
            float u=Mathf.Min(w/900f,h/460f);
            Rect R(float a,float b,float l,float t)=>new Rect(x+w*a,y+h*b,w*l,h*t);
            Color terang=new Color32(135,211,255,255);
            Color putih=Color.white;
            Warna(new Rect(0,0,Screen.width,Screen.height),new Color(0.01f,.035f,.06f,.86f));
            Warna(R(0,0,1,1),gelap);
            Warna(R(0,0,1,.014f),biru);
            Label(R(.035f,.028f,.93f,.122f),"Panduan Pengguna",30*u,true,true,putih);
            Warna(R(.035f,.16f,.93f,.003f),new Color32(53,87,109,255));
            Warna(R(.462f,.204f,.002f,.74f),new Color32(53,87,109,255));
            for(int i=0;i<3;i++)
            {
                float a=.195f+.25f*i;
                Label(R(.04f,a,.397f,.075f),judul[i],21*u,true,false,terang);
                Label(R(.04f,a+.075f,.397f,.155f),cara[i],18*u,false,false,putih);
            }
            Label(R(.49f,.18f,.462f,.105f),"Perkenalkan, nama aku Daffa",21*u,true,true,putih);
            var area=R(.49f,.3f,.462f,.41f);
            Warna(area,new Color32(20,48,71,255));
            if(gambarDemo && rt && rt.IsCreated()) GUI.DrawTexture(area,rt,ScaleMode.ScaleToFit,false);
            Label(R(.49f,.711f,.462f,.096f),status,19*u,true,true,terang);
            var ulang=R(.49f,.826f,.22f,.12f);
            var tutup=R(.732f,.826f,.22f,.12f);
            Warna(ulang,new Color32(32,82,117,255));
            Warna(tutup,biru);
            Label(ulang,"Putar ulang",19*u,true,true,putih);
            Label(tutup,"Tutup",19*u,true,true,putih);
        }
        finally {GUI.matrix=matriks;GUI.contentColor=isi;GUI.color=c;}
    }
    void Siapkan()
    {
        int layer=29;
        while(layer>=8 && LayerMask.LayerToName(layer)!="") layer--;
        if(layer<8){siap=false; Debug.LogError("[Panduan] Tidak ada layer kosong.");return;}
        foreach(var t in model.GetComponentsInChildren<Transform>(true)) t.gameObject.layer=layer;
        pemain=model.GetComponentsInChildren<Animator>(true);
        renderers=model.GetComponentsInChildren<Renderer>(true).Where(x=>x is MeshRenderer || x is SkinnedMeshRenderer).ToArray();
        foreach(var r in renderers)
        {
            r.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows=false;
            if(r is SkinnedMeshRenderer sk) sk.updateWhenOffscreen=true;
        }
        var go=new GameObject("Kamera Demo Daffa");
        go.transform.SetParent(transform,false);
        kamera=go.AddComponent<Camera>();
        kamera.enabled=false;
        kamera.orthographic=true;
        kamera.cullingMask=1<<layer;
        kamera.clearFlags=CameraClearFlags.SolidColor;
        kamera.backgroundColor=new Color32(20,48,71,255);
        BisindoPreviewBudget.Siapkan(kamera);
        int w = Mathf.Clamp(lebarTeksturDemo,320,800);
        rt=new RenderTexture(w,w/2,24,RenderTextureFormat.ARGB32)
        {
            name="BISINDO - Demo Daffa", filterMode=FilterMode.Bilinear,
            useMipMap=false, autoGenerateMips=false, antiAliasing=1
        };
        rt.Create();
        kamera.targetTexture=rt;

    }
    public void Buka()
    {
        modal.transform.SetAsLastSibling();
        modal.SetActive(true);
        Ulang();
    }
    public void Tutup()
    {

        if(modal) modal.SetActive(false);
        gambarDemo=false;
        if(kamera) kamera.enabled=false;
        if(model) model.SetActive(false);
    }
    public void Ulang()
    {
        if(!SedangTerbuka) return;
        if(siap && !kamera) Siapkan();
        if(!siap || !kamera){status="Demo belum terpasang";return;}
        berikut = 0;
        gambarDemo = false;
        model.SetActive(false);
        model.SetActive(true);
        foreach(var a in pemain)
        {
            if(!a || !a.isActiveAndEnabled || !a.runtimeAnimatorController) continue;
            a.cullingMode=AnimatorCullingMode.AlwaysAnimate;
            a.updateMode=AnimatorUpdateMode.UnscaledTime;
            a.fireEvents=false; // Demo visual saja, jangan panggil event game asli.
            a.speed=kecepatan;
            a.Rebind();
            a.Update(0f);
        }
        // LateUpdate menyalakan kamera setelah posisi dan ukuran disiapkan.
        status="D – A – F – F – A";
    }
    void LateUpdate()
    {
        if(!ui || !batal) return;
        Posisi();
#if UNITY_EDITOR || UNITY_STANDALONE_WIN
        PeriksaKlikPC();
#endif
        if(!SedangTerbuka || !siap || !kamera || !rt)
        {
            if(kamera && kamera.enabled) kamera.enabled=false;
            return;
        }
        if(!rt.IsCreated())
        {
            gambarDemo=false;
            if(!rt.Create()){kamera.enabled=false;return;}
        }
        bool render = BisindoPreviewBudget.Waktunya(ref berikut, fpsDemo, !gambarDemo);
        if(kamera.enabled!=render) kamera.enabled=render;
        if(!render) return;
        gambarDemo=true;
        if(gunakanKameraAsal)
        {
            kamera.transform.SetPositionAndRotation(model.transform.TransformPoint(posisiKamera),Quaternion.Euler(sudut));
            kamera.orthographic=ortografis;
            kamera.orthographicSize=Mathf.Max(.001f,ukuran);
            kamera.fieldOfView=Mathf.Clamp(fov,1,179);
            kamera.nearClipPlane=.01f;
            kamera.farClipPlane=2000;
            return;
        }
        kamera.orthographic=true;
        Bounds b=new Bounds();
        bool ada=false;
        foreach(var r in renderers)
        {
            if(!r || !r.enabled || !r.gameObject.activeInHierarchy) continue;
            if(!ada) b=r.bounds; else b.Encapsulate(r.bounds);
            ada=true;
        }
        if(!ada) {status="Model tidak terlihat";kamera.enabled=false;gambarDemo=false;return;}
        status="D – A – F – F – A";
        float radius=Mathf.Max(.001f,b.extents.magnitude);
        var q=Quaternion.Euler(sudut);
        float d=radius*3+1;
        kamera.transform.SetPositionAndRotation(b.center-q*Vector3.forward*d,q);
        kamera.orthographicSize=ruang*radius;
        kamera.nearClipPlane=.001f;
        kamera.farClipPlane=d+radius*4+2;
    }
    void OnDisable()
    {
#if UNITY_EDITOR || UNITY_STANDALONE_WIN
        ditekanPC=null;
#endif
        Tutup();
        if(ui) ui.SetActive(false);
    }
    void OnEnable(){if(ui)ui.SetActive(true);}
    void OnDestroy()
    {
#if UNITY_EDITOR || UNITY_STANDALONE_WIN
        if(batal) batal.onClick.RemoveListener(CatatBatal);
#endif
        if(ui)Destroy(ui);
        if(kamera) {kamera.targetTexture=null;Destroy(kamera.gameObject);}
        if(rt){rt.Release();Destroy(rt);}
    }
#if UNITY_EDITOR
    [MenuItem("Tools/BISINDO/Pasang Panduan Pengguna")]
    static void Pasang()
    {
        var scene=SceneManager.GetActiveScene();
        if(EditorApplication.isPlayingOrWillChangePlaymode || scene.name!="Main Scene")
        {EditorUtility.DisplayDialog("Panduan","Buka Main Scene di luar Play Mode.","OK");return;}
        var roots=scene.GetRootGameObjects();
        var tombolBatal=roots.SelectMany(x=>x.GetComponentsInChildren<Button>(true))
            .FirstOrDefault(x=>x.name=="Btn_Batal") ??
            roots.SelectMany(x=>x.GetComponentsInChildren<Button>(true)).FirstOrDefault(x=>x.name.ToLowerInvariant().Contains("batal"));
        if(!tombolBatal){Debug.LogError("[Panduan] Button Btn_Batal tidak ditemukan.");return;}
        const string source="Assets/Scenes/Animasi Perkenalan.unity";
        if(!AssetDatabase.LoadAssetAtPath<SceneAsset>(source)){Debug.LogError("[Panduan] Tidak ditemukan: "+source);return;}
        var asal=SceneManager.GetSceneByPath(source);
        bool buka=!asal.isLoaded;
        if(buka) asal=EditorSceneManager.OpenScene(source, OpenSceneMode.Additive);
        Undo.IncrementCurrentGroup();
        int group=Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Pasang Panduan Pengguna");
        try
        {
            SceneManager.SetActiveScene(scene);
            var objek=asal.GetRootGameObjects().SelectMany(x=>x.GetComponentsInChildren<Transform>(true)).ToArray();
            // Pertahankan semua parent dan child dari tiap Animator, bukan hanya mesh.
            var animators=objek.Select(t=>t.GetComponent<Animator>())
                .Where(a=>a && a.enabled && a.runtimeAnimatorController).ToArray();
            var grup=animators.Select(a=>a.transform.root.gameObject).Distinct().ToArray();
            if(grup.Length==0)
                Debug.LogWarning("[Panduan] Tidak ada Animator aktif ber-controller di scene sumber. Petunjuk tetap dipasang.");
            foreach(var a in animators)
                Debug.Log("[Panduan] "+a.name+" memakai "+a.runtimeAnimatorController.name+" : "+
                    string.Join(", ",a.runtimeAnimatorController.animationClips.Where(c=>c).Select(c=>c.name)));
            var prev=roots.FirstOrDefault(x=>x.name=="BISINDO_PanduanPengguna" && x.GetComponent<PanduanPengguna>());
            var root=new GameObject("BISINDO_PanduanPengguna");
            root.SetActive(false);
            Undo.RegisterCreatedObjectUndo(root,"Buat panduan");
            root.transform.position=new Vector3(500,500,500);
            var p=Undo.AddComponent<PanduanPengguna>(root);
            p.batal=tombolBatal;
            var cam=CariKamera(objek);
            if(cam)
            {
                p.sudut=cam.transform.eulerAngles;
                p.posisiKamera=cam.transform.position;
                p.ortografis=cam.orthographic;
                p.ukuran=cam.orthographicSize;
                p.fov=cam.fieldOfView;
                p.gunakanKameraAsal=true;
            }
            p.model=new GameObject("Demo Daffa");
            p.model.transform.SetParent(root.transform,false);
            p.model.SetActive(false);
            foreach(var sumber in grup)
            {
                var copy=Object.Instantiate(sumber,p.model.transform,false);
                copy.name=sumber.name;
            }
            foreach(var x in p.model.GetComponentsInChildren<Behaviour>(true))
                if(x && !(x is Animator)) x.enabled=false;
            foreach(var x in p.model.GetComponentsInChildren<AudioSource>(true))
            {x.playOnAwake=false;x.enabled=false;}
            foreach(var x in p.model.GetComponentsInChildren<Collider>(true)) x.enabled=false;
            foreach(var x in p.model.GetComponentsInChildren<Rigidbody>(true)) x.isKinematic=true;
            if(prev)Undo.DestroyObjectImmediate(prev);
            root.SetActive(true);
            EditorUtility.SetDirty(p);
            EditorSceneManager.MarkSceneDirty(scene);
            Selection.activeGameObject=root;
            Debug.Log("[Panduan] Jumlah Animator: "+animators.Length+". Play lalu klik Panduan.");
        }
        catch(System.Exception e){Undo.RevertAllDownToGroup(group);Debug.LogException(e);}
        finally
        {
            if(buka && asal.isLoaded) EditorSceneManager.CloseScene(asal,true);
            Undo.CollapseUndoOperations(group);
        }
    }
    [MenuItem("Tools/BISINDO/Cek Event Kosong A")]
    static void CekEvent()
    {
        var cek=new HashSet<AnimationClip>();
        foreach(var a in Resources.FindObjectsOfTypeAll<Animator>())
        {
            if(!a || !a.gameObject.scene.IsValid() || !a.runtimeAnimatorController)continue;
            if(a.name!="A" && a.runtimeAnimatorController.name!="A")continue;
            foreach(var clip in a.runtimeAnimatorController.animationClips) if(clip)cek.Add(clip);
        }
        var putar=AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/Scenes/animasi/360.anim");
        if(putar)cek.Add(putar);
        int n=0;
        foreach(var clip in cek)
        foreach(var e in AnimationUtility.GetAnimationEvents(clip))
        {
            if(!string.IsNullOrWhiteSpace(e.functionName))continue;
            n++;
            Debug.LogWarning("[Panduan] Event kosong: "+AssetDatabase.GetAssetPath(clip)+" pada "+e.time.ToString("F3")+" detik",clip);
        }
        Debug.Log("[Panduan] "+cek.Count+" klip diperiksa, "+n+" event kosong. Tidak ada aset yang diubah.");
    }
    static Camera CariKamera(Transform[] list)
    {
        return list.Select(t=>t.GetComponent<Camera>()).Where(x=>x).OrderByDescending(x=>x.CompareTag("MainCamera")).FirstOrDefault();
    }
#endif
}
