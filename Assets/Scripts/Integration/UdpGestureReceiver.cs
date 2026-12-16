using System;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using UnityEngine;
using UnityEngine.Events;

[Serializable]
public class LightingInfo
{
    public float brightness;
    public string state;
    public string advice;
}

[Serializable]
public class AgentPacket
{
    public string status;
    public string label;
    public bool new_label;
    public float confidence;
    public float margin;
    public string[] warnings;
    public string message;
    public bool suggest_fallback;
    public LightingInfo lighting;
    public float[] hand_pos;
    public float[] hand_bounds;
    public int hand_count;
}

public class UdpGestureReceiver : MonoBehaviour
{
    [Header("Konfigurasi Jaringan")]
    public int listenPort = 5052;
    public string remoteHost = "127.0.0.1";
    public int commandPort = 5053;

    [Header("Status Koneksi (Read-Only)")]
    public int packetsReceived;
    public string lastStatus = "-";
    public string lastLabel = "-";

    public UnityEvent<AgentPacket> onPacketReceived = new UnityEvent<AgentPacket>();

    private UdpClient _rx;
    private UdpClient _tx;
    private Thread _thread;
    private volatile bool _running;
    private readonly ConcurrentQueue<string> _queue = new ConcurrentQueue<string>();

    private void Start()
    {
        _tx = new UdpClient();
        _running = true;
        _thread = new Thread(ReceiveLoop) { IsBackground = true };
        _thread.Start();
    }

    private void ReceiveLoop()
    {
        try
        {
            _rx = new UdpClient(listenPort);
            IPEndPoint ep = new IPEndPoint(IPAddress.Any, 0);

            while (_running)
            {
                byte[] data = _rx.Receive(ref ep);
                string json = Encoding.UTF8.GetString(data);
                _queue.Enqueue(json);
            }
        }
        catch (SocketException ex)
        {
            if (_running)
                Debug.LogError($"[UdpGestureReceiver] Gagal mendengar port {listenPort}: {ex.Message}");
        }
        catch (Exception ex)
        {
            if (_running)
                Debug.LogError($"[UdpGestureReceiver] Error receive: {ex.Message}");
        }
    }

    private void Update()
    {
        while (_queue.TryDequeue(out string json))
        {
            try
            {
                AgentPacket pkt = JsonUtility.FromJson<AgentPacket>(json);
                if (pkt == null) continue;

                packetsReceived++;
                lastStatus = pkt.status;
                lastLabel = string.IsNullOrEmpty(pkt.label) ? "-" : pkt.label;
                onPacketReceived?.Invoke(pkt);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[UdpGestureReceiver] Gagal parse JSON: {ex.Message}");
            }
        }
    }

    public void SendCancel()
    {
        if (_tx == null) return;
        byte[] bytes = Encoding.UTF8.GetBytes("CANCEL");
        _tx.Send(bytes, bytes.Length, remoteHost, commandPort);
    }

    private void OnDestroy()
    {
        _running = false;
        _rx?.Close();
        _tx?.Close();
        _thread?.Join(200);
    }
}