// Unity 2022.3 / Windows. Replace the existing file; keep its .meta.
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
    [SerializeField] string activeDevice;
    [SerializeField] int framesDelivered;
    WebCamTexture cam;
    Color32[] pixels;
    readonly byte[] bytes = new byte[W * H * 4];
    const int W = 640, H = 360, Header = 16;
    const string MapName = @"Local\BisindoSensor640_v1";
    float nextTry, deadline;
    bool received, warned;
    int seq;
    Rect crop;

#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode, ExactSpelling=true, SetLastError=true)]
    static extern IntPtr OpenFileMappingW(uint access, bool inherit, string name);
    [DllImport("kernel32.dll", SetLastError=true)]
    static extern IntPtr MapViewOfFile(IntPtr file, uint access, uint hi, uint lo, UIntPtr length);
    [DllImport("kernel32.dll")] static extern bool UnmapViewOfFile(IntPtr ptr);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr file);
#endif

    void OnEnable()
    {
        if (!targetRawImage) targetRawImage = GetComponentInChildren<RawImage>(true);
        if (!targetRawImage) { Debug.LogError("WebcamBackground: isi Target Raw Image."); return; }
        var list = WebCamTexture.devices;
        foreach (var d in list) Debug.Log("[Webcam] Tersedia: " + d.name);
        int i = string.IsNullOrWhiteSpace(preferredDeviceName) ? 0 :
            Array.FindIndex(list, d => d.name.IndexOf(preferredDeviceName, StringComparison.OrdinalIgnoreCase)>=0);
        if (list.Length==0 || i<0) { Debug.LogError("Periksa Preferred Device Name dan izin kamera."); return; }
        activeDevice = list[i].name;
        cam = new WebCamTexture(activeDevice,requestedWidth,requestedHeight,requestedFps);
        targetRawImage.texture = cam;
        targetRawImage.color = Color.white;
        targetRawImage.raycastTarget = false;
        received = warned = false;
        nextTry = 0; framesDelivered = 0;
        deadline = Time.realtimeSinceStartup + 6;
        cam.Play();
        Debug.Log("[WebCamTexture] " + activeDevice);
    }

    void Update()
    {
        if (!cam) return;
        if (!cam.didUpdateThisFrame || cam.width<32 || cam.height<32)
        {
            if (!received && !warned && Time.realtimeSinceStartup>deadline)
            {
                warned=true;
                Debug.LogError("Tidak ada frame webcam. Tutup pemakai kamera lain dan periksa nama perangkat.");
            }
            return;
        }
        received=true;
        int w=cam.width, h=cam.height;
        float ratio=(float)w/h;
        float sx=Mathf.Min(1f, (16f/9f)/ratio);
        float sy=Mathf.Min(1f, ratio/(16f/9f));
        if (mirrorHorizontal) sx=-sx;
        if (cam.videoVerticallyMirrored) sy=-sy;
        crop=new Rect((1-sx)/2,(1-sy)/2,sx,sy);
        targetRawImage.uvRect=crop;
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
        if (Time.realtimeSinceStartup < nextTry) return;
        // Python creates the mapping. Never open a second camera or send video over UDP.
        IntPtr file=OpenFileMappingW(6,false,MapName);
        if (file==IntPtr.Zero) { nextTry=Time.realtimeSinceStartup+0.5f; return; }
        IntPtr view=IntPtr.Zero;
        try
        {
            view=MapViewOfFile(file,6,0,0,new UIntPtr((uint)(Header+bytes.Length)));
            if (view==IntPtr.Zero) { nextTry=Time.realtimeSinceStartup+1; return; }
            if (pixels==null || pixels.Length!=w*h) pixels=new Color32[w*h];
            pixels=cam.GetPixels32(pixels);
            // Sample the same UV rectangle as RawImage, with top row first.
            for (int y=0; y<H; y++)
            {
                int row=Mathf.Clamp((int)((crop.y+crop.height*(1f-(y+.5f)/H))*h),0,h-1)*w;
                for (int x=0; x<W; x++)
                {
                    int col=Mathf.Clamp((int)((crop.x+crop.width*((x+.5f)/W))*w),0,w-1);
                    Color32 p=pixels[row+col];
                    int j=(y*W+x)*4;
                    bytes[j]=p.r; bytes[j+1]=p.g; bytes[j+2]=p.b; bytes[j+3]=255;
                }
            }
            seq = seq>=2147483644 ? 2 : seq+2;
            Marshal.WriteInt32(view,0,seq-1);
            Thread.MemoryBarrier();
            Marshal.WriteInt32(view,4,W);
            Marshal.WriteInt32(view,8,H);
            Marshal.WriteInt32(view,12,0x42495331);
            Marshal.Copy(bytes,0,IntPtr.Add(view,Header),bytes.Length);
            Thread.MemoryBarrier();
            Marshal.WriteInt32(view,0,seq);
            if (++framesDelivered==1) Debug.Log("[Sensor] Frame pertama ditulis ke memori lokal.");
        }
        finally
        {
            if (view!=IntPtr.Zero) UnmapViewOfFile(view);
            CloseHandle(file);
        }
#endif
    }

    void OnDisable()
    {
        if (!cam) return;
        if (targetRawImage && targetRawImage.texture==cam) targetRawImage.texture=null;
        cam.Stop();
        Destroy(cam);
        cam=null;
    }
}
