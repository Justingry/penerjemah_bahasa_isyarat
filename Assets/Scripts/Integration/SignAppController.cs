using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

public class SignAppController : MonoBehaviour
{
    [Header("Referensi Komponen (Otomatis dicari jika kosong)")]
    public UdpGestureReceiver receiver;
    public FeedbackController feedback;
    public Camera mainCamera;
    public LetterSpawner letterSpawner;
    public WordReader wordReader;

    [Header("Registrasi AR (Menempel pada Tangan)")]
    public Transform arAnchorObject;
    public float anchorDepth = 2.5f;
    public float anchorSmoothSpeed = 18f;

    [Header("UI Tambahan")]
    public TMP_Text confidenceText;
    public TMP_Text sentenceText;
    public GameObject fallbackHintObject;

    private string _sentence = "";

    private void Awake()
    {
        if (receiver == null) receiver = GetComponent<UdpGestureReceiver>();
        if (feedback == null) feedback = GetComponent<FeedbackController>();
        if (mainCamera == null) mainCamera = Camera.main;
        if (letterSpawner == null) letterSpawner = GetComponent<LetterSpawner>();
        if (letterSpawner == null) letterSpawner = FindObjectOfType<LetterSpawner>();
        if (wordReader == null) wordReader = GetComponent<WordReader>();
        if (wordReader == null) wordReader = FindObjectOfType<WordReader>();
        if (wordReader != null && wordReader.wordText == null && sentenceText != null)
            wordReader.wordText = sentenceText;
        if (arAnchorObject == null)
        {
            GameObject anchorObj = GameObject.Find("AR_HandAnchor");
            if (anchorObj != null) arAnchorObject = anchorObj.transform;
        }
    }

    private void OnEnable()
    {
        if (receiver != null)
            receiver.onPacketReceived.AddListener(HandlePacket);
    }

    private void OnDisable()
    {
        if (receiver != null)
            receiver.onPacketReceived.RemoveListener(HandlePacket);
    }

    private void Update()
    {
        var kb = Keyboard.current;
        if (kb != null && kb[Key.Backspace].wasPressedThisFrame)
            CancelLast();
    }

    private void HandlePacket(AgentPacket pkt)
    {
        // 1. Registrasi AR: tempelkan objek maya pada koordinat jangkar dari run_pipeline.py
        UpdateAnchor(pkt.hand_pos);

        // 2. Tampilkan ukuran kelayakan nyata di layar
        if (confidenceText != null)
            confidenceText.text = $"Status: {pkt.status} | Kelayakan: {(pkt.confidence * 100f):F0}% | Margin: {(pkt.margin * 100f):F0}%";

        // 3. Sorot saran jalan lain (fallback manual) bila masalah berlanjut
        if (fallbackHintObject != null)
            fallbackHintObject.SetActive(pkt.suggest_fallback);

        // 4. Trigger umpan balik teks + audio pseudo-haptic dari run_pipeline.py
        if (feedback != null)
            feedback.Apply(pkt.label, pkt.new_label, pkt.message);

        // 5. Munculkan balok huruf fisik & susun kalimat saat label baru terkunci
        if (pkt.new_label && !string.IsNullOrEmpty(pkt.label))
        {
            Debug.Log($"[Trigger run_pipeline] Label terkunci: {pkt.label} (conf={pkt.confidence:F2})");
            if (letterSpawner != null)
                letterSpawner.Spawn(pkt.label);

            if (wordReader == null)
            {
                _sentence += pkt.label;
                if (sentenceText != null)
                    sentenceText.text = _sentence;
            }
        }
    }

    private void UpdateAnchor(float[] pos)
    {
        if (arAnchorObject == null || mainCamera == null) return;

        bool hasAnchor = pos != null && pos.Length >= 2;
        arAnchorObject.gameObject.SetActive(hasAnchor);
        if (!hasAnchor) return;

        // Sumbu Y gambar (0=atas, 1=bawah) dibalik ke Viewport Unity (0=bawah, 1=atas)
        Vector3 viewportPoint = new Vector3(pos[0], 1f - pos[1], anchorDepth);
        Vector3 worldPos = mainCamera.ViewportToWorldPoint(viewportPoint);
        arAnchorObject.position = Vector3.Lerp(
            arAnchorObject.position,
            worldPos,
            anchorSmoothSpeed * Time.deltaTime
        );
    }

    /// <summary>Sambungkan ke tombol UI "Batal / Undo".</summary>
    public void CancelLast()
    {
        if (receiver != null)
            receiver.SendCancel();

        if (letterSpawner != null)
            letterSpawner.RemoveLast();

        if (wordReader == null && _sentence.Length > 0)
        {
            _sentence = _sentence.Substring(0, _sentence.Length - 1);
            if (sentenceText != null)
                sentenceText.text = _sentence;
        }
    }
}