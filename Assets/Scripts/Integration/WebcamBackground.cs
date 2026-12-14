using System.Net;
using System.Net.Sockets;
using System.Threading;
using UnityEngine;
using UnityEngine.UI;

public class WebcamBackground : MonoBehaviour
{
    [Header("Mode Sumber Kamera")]
    [Tooltip("Centang untuk menerima gambar langsung dari run_pipeline.py (port 5054) tanpa bentrok webcam / OBS.")]
    public bool usePythonUdpStream = true;
    public int videoPort = 5054;

    [Header("Mode WebCamTexture (jika Use Python Udp Stream dimatikan)")]
    [Tooltip("Kosongkan untuk kamera default, atau isi sebagian nama kamera.")]
    public string preferredDeviceName = "";
    public bool mirrorHorizontal = true;
    public int requestedWidth = 640;
    public int requestedHeight = 480;
    public int requestedFps = 30;

    [Header("Target UI")]
    public RawImage targetRawImage;

    private WebCamTexture _camTex;
    private Texture2D _streamTex;
    private UdpClient _rx;
    private Thread _thread;
    private volatile bool _running;
    private readonly object _lock = new object();
    private byte[] _latestFrame;
    private bool _hasNewFrame;

    private void Start()
    {
        if (targetRawImage == null)
        {
            Debug.LogError("[WebcamBackground] Target Raw Image belum diisi di Inspector!");
            return;
        }

        if (usePythonUdpStream)
        {
            StartUdpVideo();
        }
        else
        {
            StartLocalWebcam();
        }
    }

    private void StartUdpVideo()
    {
        _streamTex = new Texture2D(2, 2, TextureFormat.RGB24, false);
        targetRawImage.texture = _streamTex;
        // Frame dari run_pipeline.py sudah di-flip (cv2.flip), jadi jangan di-mirror dua kali
        targetRawImage.uvRect = new Rect(0f, 0f, 1f, 1f);

        _running = true;
        _thread = new Thread(ReceiveVideoLoop) { IsBackground = true };
        _thread.Start();
    }

    private void ReceiveVideoLoop()
    {
        try
        {
            _rx = new UdpClient(videoPort);
            IPEndPoint ep = new IPEndPoint(IPAddress.Any, 0);

            while (_running)
            {
                byte[] data = _rx.Receive(ref ep);
                lock (_lock)
                {
                    _latestFrame = data;
                    _hasNewFrame = true;
                }
            }
        }
        catch (SocketException)
        {
            // Socket ditutup saat Play berhenti
        }
    }

    private void Update()
    {
        if (!usePythonUdpStream || _streamTex == null) return;

        byte[] frameBytes = null;
        lock (_lock)
        {
            if (_hasNewFrame)
            {
                frameBytes = _latestFrame;
                _hasNewFrame = false;
            }
        }

        if (frameBytes != null && frameBytes.Length > 0)
        {
            _streamTex.LoadImage(frameBytes, false);
        }
    }

    private void StartLocalWebcam()
    {
        WebCamDevice[] devices = WebCamTexture.devices;
        if (devices.Length == 0)
        {
            Debug.LogWarning("Tidak ada perangkat kamera yang terdeteksi oleh Unity.");
            return;
        }

        string chosen = devices[0].name;
        foreach (var d in devices)
        {
            if (!string.IsNullOrEmpty(preferredDeviceName) &&
                d.name.ToLowerInvariant().Contains(preferredDeviceName.ToLowerInvariant()))
            {
                chosen = d.name;
            }
        }

        _camTex = new WebCamTexture(chosen, requestedWidth, requestedHeight, requestedFps);
        targetRawImage.texture = _camTex;
        targetRawImage.uvRect = mirrorHorizontal
            ? new Rect(1f, 0f, -1f, 1f)
            : new Rect(0f, 0f, 1f, 1f);

        _camTex.Play();
    }

    private void OnDestroy()
    {
        _running = false;
        _rx?.Close();
        _thread?.Join(200);

        if (_camTex != null && _camTex.isPlaying)
            _camTex.Stop();
    }
}