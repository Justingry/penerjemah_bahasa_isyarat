// Unity 2022.3, AR Foundation 5.x. Tambahkan pada AR Camera, hanya di scene Android.
using System;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using Unity.Collections;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

[RequireComponent(typeof(ARCameraManager))]
public class ArFoundationLanCamera : MonoBehaviour
{
    [Header("IP Wi-Fi laptop (sama dengan --bind di Python)")]
    public string laptopIp = "192.168.1.10";
    public int cameraPort = 5054;
    public UdpGestureReceiver receiver;
    [Range(5, 20)] public int fps = 12;
    [Range(35, 90)] public int jpegQuality = 65;
    public bool mirrorY = true;
    [SerializeField] private string status = "Belum aktif";
    [SerializeField] private int framesSent;

    private ARCameraManager manager;
    private Texture2D texture;
    private float nextCapture;
    private Worker worker;
    private Thread thread;

    private sealed class Worker
    {
        public volatile bool stop;
        public volatile string status = "Menunggu kamera";
        public int sent;
        public byte[] latest;
        public readonly AutoResetEvent signal = new AutoResetEvent(false);
        public readonly IPAddress host;
        public readonly int port;
        public Worker(IPAddress host, int port) { this.host = host; this.port = port; }
        public void Run()
        {
            TcpClient client = null;
            try
            {
                while (!stop)
                {
                    signal.WaitOne(200);
                    if (stop) break;
                    var data = Interlocked.Exchange(ref latest, null);
                    if (data == null) continue;
                    try
                    {
                        if (client == null)
                        {
                            client = new TcpClient(AddressFamily.InterNetwork);
                            client.SendTimeout = 1000;
                            client.NoDelay = true;
                            var pending = client.BeginConnect(host, port, null, null);
                            using (var handle = pending.AsyncWaitHandle)
                            {
                                if (!handle.WaitOne(1200))
                                    throw new TimeoutException("Timeout ke laptop");
                                client.EndConnect(pending);
                            }
                        }
                        var stream = client.GetStream();
                        byte[] header = new byte[4];
                        int n = data.Length;
                        header[0] = (byte)(n >> 24);
                        header[1] = (byte)(n >> 16);
                        header[2] = (byte)(n >> 8);
                        header[3] = (byte)n;
                        stream.Write(header, 0, 4);
                        stream.Write(data, 0, n);
                        Interlocked.Increment(ref sent);
                        status = "Frame terkirim";
                    }
                    catch (Exception ex)
                    {
                        status = "Sambungan gagal: " + ex.Message;
                        client?.Close();
                        client = null;
                        if (!stop) Thread.Sleep(300);
                    }
                }
            }
            finally { client?.Close(); }
        }
    }

    private void OnEnable()
    {
        manager = GetComponent<ARCameraManager>();
        if (!IPAddress.TryParse(laptopIp, out var ip) ||
            ip.AddressFamily != AddressFamily.InterNetwork || cameraPort < 1 || cameraPort > 65535)
        {
            Debug.LogError("[AR LAN] Isi IPv4 laptop dan port yang valid.", this);
            return;
        }
        if (!receiver) receiver = FindObjectOfType<UdpGestureReceiver>();
        if (receiver) receiver.remoteHost = laptopIp;
        worker = new Worker(ip, cameraPort);
        thread = new Thread(worker.Run) { IsBackground = true };
        thread.Start();
        nextCapture = 0f;
    }

    private void Update()
    {
        if (worker == null) return;
        status = worker.status;
        framesSent = Volatile.Read(ref worker.sent);
        if (Time.unscaledTime < nextCapture) return;
        nextCapture = Time.unscaledTime + 1f / Mathf.Max(1, fps);
        if (!manager.TryAcquireLatestCpuImage(out var image)) return;

        try
        {
            // Pertahankan rasio sensor; rotasi/crop bisa dikalibrasi di Python.
            int width = Mathf.Min(640, image.width);
            int height = Mathf.Max(2, Mathf.RoundToInt(image.height * (float)width / image.width));
            var conversion = new XRCpuImage.ConversionParams
            {
                inputRect = new RectInt(0, 0, image.width, image.height),
                outputDimensions = new Vector2Int(width, height),
                outputFormat = TextureFormat.RGB24,
                transformation = mirrorY ? XRCpuImage.Transformation.MirrorY : XRCpuImage.Transformation.None
            };
            if (!texture || texture.width != width || texture.height != height)
            {
                if (texture) Destroy(texture);
                texture = new Texture2D(width, height, TextureFormat.RGB24, false);
            }
            using (var buffer = new NativeArray<byte>(image.GetConvertedDataSize(conversion), Allocator.Temp))
            {
                image.Convert(conversion, new NativeSlice<byte>(buffer));
                texture.LoadRawTextureData(buffer);
                texture.Apply(false, false);
            }
            var jpg = texture.EncodeToJPG(jpegQuality);
            if (jpg != null && jpg.Length > 0)
            {
                Interlocked.Exchange(ref worker.latest, jpg);
                worker.signal.Set();
            }
        }
        catch (Exception ex) { Debug.LogWarning("[AR LAN] " + ex.Message, this); }
        finally { image.Dispose(); }
    }

    private void OnDisable()
    {
        var w = worker;
        worker = null;
        if (w != null)
        {
            w.stop = true;
            w.signal.Set();
            // Jangan blokir render selama jaringan sedang timeout.
            var oldThread = thread;
            ThreadPool.QueueUserWorkItem(_ => { oldThread?.Join(); w.signal.Dispose(); });
        }
        thread = null;
        if (texture) Destroy(texture);
        texture = null;
    }
}
