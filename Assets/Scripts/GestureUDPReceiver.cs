
using System;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using UnityEngine;

public class GestureUDPReceiver : MonoBehaviour
{
    private UdpClient udpClient;
    private Thread receiveThread;

    private volatile string receivedData = "";
    private readonly object dataLock = new object();

    [Header("Data Tangan")]
    public bool handDetected;
    public float handX;
    public float handY;
    public float handZ;

    void Start()
    {
        try
        {
            udpClient = new UdpClient(5052);

            receiveThread = new Thread(ReceiveData);
            receiveThread.IsBackground = true;
            receiveThread.Start();

            Debug.Log("UDP Receiver aktif di port 5052.");
        }
        catch (Exception e)
        {
            Debug.LogError("Gagal membuka UDP: " + e.Message);
        }
    }

    void ReceiveData()
    {
        IPEndPoint remoteEndPoint = new IPEndPoint(IPAddress.Any, 0);

        while (udpClient != null)
        {
            try
            {
                byte[] data = udpClient.Receive(ref remoteEndPoint);
                string message = Encoding.UTF8.GetString(data);

                lock (dataLock)
                {
                    receivedData = message;
                }
            }
            catch (ObjectDisposedException)
            {
                break;
            }
            catch (Exception e)
            {
                Debug.LogWarning("UDP Error: " + e.Message);
                break;
            }
        }
    }

    void Update()
    {
        string message;

        lock (dataLock)
        {
            message = receivedData;
            receivedData = "";
        }

        if (string.IsNullOrEmpty(message))
            return;

        try
        {
            HandData data = JsonUtility.FromJson<HandData>(message);

            handDetected = data.hand_detected;

            if (handDetected)
            {
                handX = data.x;
                handY = data.y;
                handZ = data.z;
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning("Gagal membaca data: " + e.Message);
        }
    }

    void OnApplicationQuit()
    {
        if (udpClient != null)
        {
            udpClient.Close();
            udpClient = null;
        }

        if (receiveThread != null && receiveThread.IsAlive)
        {
            receiveThread.Join(100);
        }
    }

    [Serializable]
    public class HandData
    {
        public bool hand_detected;
        public float x;
        public float y;
        public float z;
    }
}
