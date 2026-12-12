using System;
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
}

public class UdpGestureReceiver : MonoBehaviour
{
    [Header("Konfigurasi Jaringan")]
    public int listenPort = 5052;
    public string remoteHost = "127.0.0.1";
    public int commandPort = 5053;

    public UnityEvent<AgentPacket> onPacketReceived;

    private UdpClient _rx;
    private UdpClient _tx;
    private Thread _thread;
    private volatile bool _running;

    private readonly object _lock = new object();
    private AgentPacket _latest;
    private bool _dirty;

    private void Start()
    {
        _tx = new UdpClient();
        _running = true;
        _thread = new Thread(ReceiveLoop) { IsBackground = true };
        _thread.Start();
    }

    private void ReceiveLoop()
    {
        _rx = new UdpClient(listenPort);
        IPEndPoint ep = new IPEndPoint(IPAddress.Any, 0);

        while (_running)
        {
            try
            {
                byte[] data = _rx.Receive(ref ep);
                string json = Encoding.UTF8.GetString(data);
                AgentPacket pkt = JsonUtility.FromJson<AgentPacket>(json);
                lock (_lock)
                {
                    _latest = pkt;
                    _dirty = true;
                }
            }
            catch (SocketException)
            {
                // Socket ditutup saat berhenti
            }
        }
    }

    private void Update()
    {
        AgentPacket pkt = null;
        lock (_lock)
        {
            if (_dirty)
            {
                pkt = _latest;
                _dirty = false;
            }
        }

        if (pkt != null)
            onPacketReceived?.Invoke(pkt);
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