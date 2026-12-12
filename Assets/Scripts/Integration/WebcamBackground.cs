using UnityEngine;
using UnityEngine.UI;

public class WebcamBackground : MonoBehaviour
{
    [Tooltip("Kosongkan untuk kamera default, atau isi sebagian nama kamera (misal 'OBS' / 'SplitCam' / 'Iriun').")]
    public string preferredDeviceName = "";
    public RawImage targetRawImage;
    public bool mirrorHorizontal = true;
    public int requestedWidth = 640;
    public int requestedHeight = 480;
    public int requestedFps = 30;

    private WebCamTexture _camTex;

    private void Start()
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
            Debug.Log($"[Camera] Tersedia: {d.name}");
            if (!string.IsNullOrEmpty(preferredDeviceName) &&
                d.name.ToLowerInvariant().Contains(preferredDeviceName.ToLowerInvariant()))
            {
                chosen = d.name;
            }
        }

        _camTex = new WebCamTexture(chosen, requestedWidth, requestedHeight, requestedFps);
        targetRawImage.texture = _camTex;

        // Mirror horizontal agar koordinat selaras dengan cv2.flip(frame, 1) dari Python
        targetRawImage.uvRect = mirrorHorizontal
            ? new Rect(1f, 0f, -1f, 1f)
            : new Rect(0f, 0f, 1f, 1f);

        _camTex.Play();
    }

    private void OnDestroy()
    {
        if (_camTex != null && _camTex.isPlaying)
            _camTex.Stop();
    }
}