// BISINDO | Unity 2022.3. Ganti isi Assets/Scripts/Integration/WebcamBackground.cs.
// Pertahankan .meta dan referensi Inspector. Hanya satu sumber kamera aktif.
// V3: Build Windows menunggu Start dan membatasi render. F6 hanya di mode Unity.
// Launcher opsi dshow/msmf: satu sumber OpenCV, tanpa akses webcam kedua dari Unity.
using System;
using System.Runtime.InteropServices;
using System.Threading;
using UnityEngine;
using UnityEngine.UI;

public class WebcamBackground : MonoBehaviour
{
    public RawImage targetRawImage;
    public string preferredDeviceName = "";
    public bool mirrorHorizontal = true;
    public int requestedWidth = 1280, requestedHeight = 720, requestedFps = 30;
    [Header("Uji kamera Windows")]
    [Tooltip("Minta 640x480 @30, crop tengah 16:9. Matikan untuk setelan Requested di atas.")]
    public bool modeRinganWindows = true;
    [Tooltip("Catat jumlah frame dan jeda, tanpa menyimpan gambar.")]
    public bool logKamera = true;
    [SerializeField] string activeDevice;
    [SerializeField] int framesDelivered;
    // V3.1: field serialisasi harus sama di Editor dan Player. Hanya penggunaannya khusus Windows.
    [Header("Khusus build Windows")]
    [Tooltip("Batas render aplikasi, BUKAN FPS webcam. 0 = biarkan setelan proyek.")]
    [Range(0,120)] public int batasRenderPC = 60;
    WebCamTexture cam;
    const int W = 640, H = 360, Header = 16;
    const string MapName = @"Local\BisindoSensor640_v1";
    int lastWidth, lastHeight;
    bool lastMirror, lastFlip, stalled, firstFrame, pauseBridge;
    double lastFrame, lastLoop, window, peakGap, peakLoop, peakCopy;
    int windowFrames, windowSent;
    static double Now => Time.realtimeSinceStartupAsDouble;

#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode, ExactSpelling=true, SetLastError=true)]
    static extern IntPtr OpenFileMappingW(uint desired, bool inherit, string name);
    [DllImport("kernel32.dll", SetLastError=true)]
    static extern IntPtr MapViewOfFile(IntPtr file,uint access,uint hi,uint lo,UIntPtr length);
    [DllImport("kernel32.dll")] static extern bool UnmapViewOfFile(IntPtr ptr);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr file);
    IntPtr map, view;
    Color32[] pixels;
    readonly byte[] bytes = new byte[W * H * 4];
    readonly int[] col = new int[W], row = new int[H];
    int seq, lastError = -1;
    double nextTry;
#endif

    void Info(string text)
    {
        if (logKamera) Debug.Log($"[KameraPC] t={Now:F2} {text}", this);
    }

#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
    int beforeSync, beforeFPS, lastRemote;
    bool ownPacing, externalPreview;
    Texture2D preview;
    const int BridgeId = 0x42495333;
    System.Collections.IEnumerator StartPlayerCamera()
    {
        // Tunggu Start komponen lain (termasuk PerformanceHUD) selesai.
        yield return null;
        if (!isActiveAndEnabled) yield break;
        if (batasRenderPC > 0)
        {
            beforeSync = QualitySettings.vSyncCount;
            beforeFPS = Application.targetFrameRate;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = Mathf.Clamp(batasRenderPC, 30, 120);
            ownPacing = true;
        }
        yield return new WaitForSecondsRealtime(0.3f);
        if (!isActiveAndEnabled) yield break;
        Info($"V3.1 renderTarget={Application.targetFrameRate} vsync={QualitySettings.vSyncCount}");
        string tag = Environment.GetEnvironmentVariable("BISINDO_PREVIEW_V3");
        if (string.IsNullOrEmpty(tag)) { OpenUnityCamera(); yield break; }

        // Dalam mode eksternal Unity tidak mengakses WebCamTexture.devices atau membuka kamera.
        if (!tag.StartsWith(@"Local\BISINDO_PC_", StringComparison.Ordinal))
        {
            Debug.LogError("[KameraPC] Nama kanal pratinjau tidak valid.", this);
            yield break;
        }
        map = OpenFileMappingW(6,false,tag);
        if (map != IntPtr.Zero)
            view = MapViewOfFile(map,6,0,0,new UIntPtr((uint)(Header+bytes.Length)));
        if (view == IntPtr.Zero || Marshal.ReadInt32(view,0) != BridgeId)
        {
            CloseMapping();
            Debug.LogError("[KameraPC] Kanal pratinjau tidak tersedia. Periksa launcher V3.",this);
            yield break;
        }
        preview = new Texture2D(W,H,TextureFormat.RGBA32,false);
        preview.filterMode = FilterMode.Bilinear;
        preview.wrapMode = TextureWrapMode.Clamp;
        targetRawImage.color = Color.white;
        targetRawImage.raycastTarget = false;
        targetRawImage.texture = preview;
        // Python mengirim RGBA baris teratas dahulu, gambar sudah dicerminkan jika dipilih.
        targetRawImage.uvRect = new Rect(0,1,1,-1);
        lastRemote = 0;
        lastFrame = lastLoop = Now;
        firstFrame = stalled = false;
        ResetWindow(Now);
        externalPreview = true;
        Thread.MemoryBarrier();
        // Handshake: hanya diizinkan setelah Unity secara eksplisit memilih preview eksternal.
        Marshal.WriteInt32(view,4,mirrorHorizontal ? 2 : 1);
        Info("V3 mode=OpenCV; Unity hanya menampilkan gambar dari memori.");
    }

    void UpdatePreview()
    {
        double now=Now;
        peakLoop=Math.Max(peakLoop,now-lastLoop);
        lastLoop=now;
        peakGap=Math.Max(peakGap,now-lastFrame);
        int stamp=Marshal.ReadInt32(view,8);
        if (stamp>0 && (stamp & 1)==0 && stamp!=lastRemote)
        {
            Thread.MemoryBarrier();
            Marshal.Copy(IntPtr.Add(view,Header),bytes,0,bytes.Length);
            Thread.MemoryBarrier();
            if (Marshal.ReadInt32(view,8)==stamp)
            {
                preview.LoadRawTextureData(bytes);
                preview.Apply(false,false);
                if (!firstFrame || stalled) Info("OpenCV: gambar diterima.");
                firstFrame=true;
                stalled=false;
                lastRemote=stamp;
                lastFrame=now;
                windowFrames++;
            }
        }
        if (!stalled && now-lastFrame>(firstFrame ? 1.5 : 12.0))
        {
            stalled=true;
            Info("OpenCV: tidak ada gambar baru. Periksa AI.log.");
        }
        if (logKamera && now-window>=5)
        {
            Info($"mode=OpenCV dt={now-window:F1}s tampil={windowFrames} jedaGambar={peakGap*1000:F0}ms jedaUnity={peakLoop*1000:F0}ms");
            ResetWindow(now);
        }
    }
#endif

    void OnEnable()
    {
        if (!targetRawImage) targetRawImage = GetComponentInChildren<RawImage>(true);
        if (!targetRawImage) { Debug.LogError("[KameraPC] Target Raw Image belum diisi.",this); return; }
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        StartCoroutine(StartPlayerCamera());
#else
        OpenUnityCamera();
#endif
    }

    void OpenUnityCamera()
    {
        var list = WebCamTexture.devices;
        string pref = (preferredDeviceName ?? "").Trim();
        int i = pref.Length == 0 ? 0 : Array.FindIndex(list,
            d => string.Equals(d.name,pref,StringComparison.OrdinalIgnoreCase));
        if (i < 0) i = Array.FindIndex(list,d => d.name.IndexOf(pref,StringComparison.OrdinalIgnoreCase)>=0);
        if (list.Length == 0 || i < 0)
        {
            Debug.LogError("[KameraPC] Kamera tidak ditemukan. Cek Preferred Device Name dan izin Windows.",this);
            return;
        }
        activeDevice = list[i].name;
        int width=requestedWidth, height=requestedHeight, fps=requestedFps;
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
        if (modeRinganWindows) { width=640; height=480; fps=30; }
        nextTry=0; lastError=-1;
#endif
        lastWidth=lastHeight=0;
        firstFrame=stalled=pauseBridge=false;
        framesDelivered=0;
        lastFrame=lastLoop=Now;
        ResetWindow(lastFrame);
        Info($"START {activeDevice}; minta={width}x{height}@{fps}");
        cam = new WebCamTexture(activeDevice,width,height,fps);
        targetRawImage.texture=cam;
        targetRawImage.color=Color.white;
        targetRawImage.raycastTarget=false;
        cam.Play();
    }

    void ResetWindow(double now)
    {
        window=now;
        windowFrames=windowSent=0;
        peakGap=peakLoop=peakCopy=0;
    }

    void Update()
    {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        if (externalPreview) { UpdatePreview(); return; }
#endif
        if (!cam) return;
        double now=Now;
        peakLoop=Math.Max(peakLoop,now-lastLoop);
        lastLoop=now;
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
        bool toggle=false;
#if ENABLE_INPUT_SYSTEM
        var kb=UnityEngine.InputSystem.Keyboard.current;
        toggle=kb!=null && kb.f6Key.wasPressedThisFrame;
#elif ENABLE_LEGACY_INPUT_MANAGER
        toggle=Input.GetKeyDown(KeyCode.F6);
#endif
        if (toggle)
        {
            pauseBridge=!pauseBridge;
            if (pauseBridge) CloseMapping();
            nextTry=0;
            ResetWindow(now);
            Info(pauseBridge ? "F6: PREVIEW, pengiriman AI dijeda" : "F6: pengiriman AI dilanjutkan");
        }
#endif
        double gap=now-lastFrame;
        peakGap=Math.Max(peakGap,gap);
        if (cam.didUpdateThisFrame && cam.width>=32 && cam.height>=32)
        {
            if (stalled || (firstFrame && gap>=1.0))
                Info($"PULIH setelah jeda {gap:F2}s");
            firstFrame=true;
            stalled=false;
            lastFrame=now;
            windowFrames++;
            int w=cam.width, h=cam.height;
            bool flip=cam.videoVerticallyMirrored;
            if (w!=lastWidth || h!=lastHeight || lastMirror!=mirrorHorizontal || lastFlip!=flip)
                ConfigureCrop(w,h,flip);
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
            if (!pauseBridge && now>=nextTry && Connect(now))
            {
                double begin=Now;
                try { Publish(w,h); }
                catch (Exception ex)
                {
                    CloseMapping();
                    nextTry=Now+2;
                    Debug.LogWarning("[KameraPC] SALIN GAGAL: "+ex.Message,this);
                }
                peakCopy=Math.Max(peakCopy,Now-begin);
            }
#endif
        }
        else if (!stalled && gap >= (firstFrame ? 1.0 : 6.0))
        {
            stalled=true;
            Info($"MACET: tidak ada frame kamera selama {gap:F2}s; playing={cam.isPlaying} ukuran={cam.width}x{cam.height}");
        }
        if (logKamera && now-window>=5.0)
        {
            double dt=now-window;
            Info($"mode={(pauseBridge ? "PREVIEW" : "AI")} fokus={Application.isFocused} playing={cam.isPlaying} " +
                 $"dt={dt:F1}s kamera={windowFrames} kirim={windowSent} jedaKamera={peakGap*1000:F0}ms " +
                 $"jedaUnity={peakLoop*1000:F0}ms salinMaks={peakCopy*1000:F1}ms");
            ResetWindow(now);
        }
    }

    void ConfigureCrop(int w,int h,bool flip)
    {
        lastWidth=w; lastHeight=h; lastMirror=mirrorHorizontal; lastFlip=flip;
        float ratio=(float)w/h;
        float sx=Mathf.Min(1f,(16f/9f)/ratio);
        float sy=Mathf.Min(1f,ratio/(16f/9f));
        if (mirrorHorizontal) sx=-sx;
        if (flip) sy=-sy;
        Rect crop=new Rect((1-sx)/2,(1-sy)/2,sx,sy);
        targetRawImage.uvRect=crop;
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
        // Sama dengan koordinat dan orientasi pengirim lama, dihitung hanya jika berubah.
        for (int y=0;y<H;y++)
            row[y]=Mathf.Clamp((int)((crop.y+crop.height*(1f-(y+.5f)/H))*h),0,h-1)*w;
        for (int x=0;x<W;x++)
            col[x]=Mathf.Clamp((int)((crop.x+crop.width*((x+.5f)/W))*w),0,w-1);
#endif
        Info($"FORMAT aktual={w}x{h} mirror={mirrorHorizontal} flipY={flip}");
    }

#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
    bool Connect(double now)
    {
        if (view!=IntPtr.Zero) return true;
        map=OpenFileMappingW(6,false,MapName);
        if (map!=IntPtr.Zero)
            view=MapViewOfFile(map,6,0,0,new UIntPtr((uint)(Header+bytes.Length)));
        if (view==IntPtr.Zero)
        {
            int err=Marshal.GetLastWin32Error();
            CloseMapping();
            nextTry=now+0.5;
            if (lastError!=err) Info($"MEMORI belum tersedia, Win32={err}. Normal jika Python belum berjalan.");
            lastError=err;
            return false;
        }
        lastError=-1;
        seq=Marshal.ReadInt32(view,0) & 0x7ffffffe;
        Info("MEMORI terhubung");
        return true;
    }

    void Publish(int w, int h)
    {
        if (pixels==null || pixels.Length!=w*h) pixels=new Color32[w*h];
        pixels=cam.GetPixels32(pixels);
        if (pixels==null || pixels.Length!=w*h)
            throw new InvalidOperationException("Ukuran piksel berubah.");
        int j=0;
        for (int y=0;y<H;y++)
        {
            int line=row[y];
            for (int x=0;x<W;x++)
            {
                Color32 p=pixels[line+col[x]];
                bytes[j++]=p.r; bytes[j++]=p.g; bytes[j++]=p.b; bytes[j++]=255;
            }
        }
        // Header 16 byte dan urutan ganjil/genap cocok dengan camera_manager.py.
        seq=seq>=2147483644 ? 2 : seq+2;
        Marshal.WriteInt32(view,0,seq-1);
        Thread.MemoryBarrier();
        Marshal.WriteInt32(view,4,W);
        Marshal.WriteInt32(view,8,H);
        Marshal.WriteInt32(view,12,0x42495331);
        Marshal.Copy(bytes,0,IntPtr.Add(view,Header),bytes.Length);
        Thread.MemoryBarrier();
        Marshal.WriteInt32(view,0,seq);
        framesDelivered++;
        windowSent++;
    }

    void CloseMapping()
    {
        if (view!=IntPtr.Zero) { UnmapViewOfFile(view); view=IntPtr.Zero; }
        if (map!=IntPtr.Zero) { CloseHandle(map); map=IntPtr.Zero; }
    }
#endif

    void OnApplicationFocus(bool focus) { if (cam) Info("FOKUS="+focus); }

    void OnDisable()
    {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        StopAllCoroutines();
        if (externalPreview && view!=IntPtr.Zero) Marshal.WriteInt32(view,4,0);
        externalPreview=false;
        if (preview)
        {
            if (targetRawImage && targetRawImage.texture==preview) targetRawImage.texture=null;
            Destroy(preview);
            preview=null;
        }
        if (ownPacing)
        {
            QualitySettings.vSyncCount=beforeSync;
            Application.targetFrameRate=beforeFPS;
            ownPacing=false;
        }
#endif
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
        CloseMapping();
#endif
        if (!cam) return;
        Info("STOP; terkirim="+framesDelivered);
        if (targetRawImage && targetRawImage.texture==cam) targetRawImage.texture=null;
        cam.Stop();
        Destroy(cam);
        cam=null;
    }
}
