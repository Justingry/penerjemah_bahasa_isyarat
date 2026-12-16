using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Indikator AR yang membaca paket keputusan yang sudah diterima Unity.
/// Pasang pada GameObject pengelola yang selalu aktif, bukan pada AR_HandAnchor.
/// Tidak membuka kamera atau socket baru, dan tidak mengubah keputusan agen.
/// </summary>
[DisallowMultipleComponent]
public sealed class HandConfidenceIndicator : MonoBehaviour
{
    [Header("Referensi scene (boleh dikosongkan untuk pencarian otomatis)")]
    public SignAppController controller;
    public UdpGestureReceiver receiver;
    public Transform handAnchor;
    public Camera viewCamera;
    public TMP_FontAsset font;

    [Header("Posisi dan ukuran relatif terhadap tinggi gambar")]
    [Range(0.08f, 0.35f)] public float diameter = 0.13f;
    [Range(0.01f, 0.15f)] public float handGap = 0.025f;
    [Range(0.04f, 0.15f)] public float labelHeight = 0.075f;
    [Range(0f, 0.3f)] public float bottomHudReserve = 0.18f;
    public bool hideOriginalHud = true;
    [Range(1f, 40f)] public float trackingSpeed = 22f;

    [Header("Diagnostik (otomatis saat Play Mode)")]
    public int trackedHands;
    public bool geometryPacketReceived;
    public Vector2 receivedCenter;
    [Min(0.1f)] public float packetTimeout = 0.6f;
    [Min(0.1f)] public float fallbackDepth = 2.5f;

    [Header("Warna status")]
    public Color readingColor = new Color32(46, 134, 193, 255); // #2E86C1
    public Color confirmingColor = new Color32(255, 193, 71, 255);
    public Color confirmedColor = new Color32(67, 224, 149, 255);
    public Color uncertainColor = new Color32(250, 106, 106, 255);

    const float CanvasSize = 200f;
    GameObject visual;
    GameObject labelVisual;
    TextMeshProUGUI labelText;
    TextMeshProUGUI labelCaption;
    string lastConfirmedLabel = "";
    readonly System.Collections.Generic.Dictionary<Graphic, bool> hiddenGraphics =
        new System.Collections.Generic.Dictionary<Graphic, bool>();
    Image progress;
    TextMeshProUGUI valueText;
    TextMeshProUGUI statusText;
    Texture2D ringTexture;
    Sprite ringSprite;
    UdpGestureReceiver subscribedReceiver;
    AgentPacket packet;
    float receivedAt = float.NegativeInfinity;
    bool warned;
    float nextBindAt;
    float nextHudLookup;
    bool hasSmoothedCenter;
    Vector2 smoothedCenter;
    int previousHandCount = -1;
    bool warnedLegacySender;

    void OnEnable()
    {
        packet = null;
        lastConfirmedLabel = "";
        hasSmoothedCenter = false;
        previousHandCount = -1;
        trackedHands = 0;
        geometryPacketReceived = false;
        warnedLegacySender = false;
        receivedAt = float.NegativeInfinity;
        nextBindAt = 0f;
        ResolveReferences();
        BindReceiver();
    }

    void Start()
    {
        ResolveReferences();
        BindReceiver();
        CreateVisual();
        HideOriginalHud();
        if (subscribedReceiver == null && !warned)
        {
            warned = true;
            Debug.LogWarning("[HandConfidenceIndicator] Hubungkan UdpGestureReceiver dari scene.", this);
        }
    }

    void ResolveReferences()
    {
        if (controller == null)
            controller = GetComponent<SignAppController>();
        if (controller == null)
            controller = FindObjectOfType<SignAppController>();

        if (controller != null)
        {
            if (receiver == null) receiver = controller.receiver;
            if (handAnchor == null) handAnchor = controller.arAnchorObject;
            if (viewCamera == null) viewCamera = controller.mainCamera;
        }
        if (receiver == null) receiver = GetComponent<UdpGestureReceiver>();
        if (receiver == null) receiver = FindObjectOfType<UdpGestureReceiver>();
        if (handAnchor == null)
        {
            GameObject anchor = GameObject.Find("AR_HandAnchor");
            if (anchor != null) handAnchor = anchor.transform;
        }
        if (viewCamera == null) viewCamera = Camera.main;
        if (font == null) font = TMP_Settings.defaultFontAsset;
    }

    void BindReceiver()
    {
        if (subscribedReceiver == receiver) return;
        UnbindReceiver();
        subscribedReceiver = receiver;
        if (subscribedReceiver != null)
            subscribedReceiver.onPacketReceived.AddListener(OnPacket);
    }

    void UnbindReceiver()
    {
        if (subscribedReceiver != null)
            subscribedReceiver.onPacketReceived.RemoveListener(OnPacket);
        subscribedReceiver = null;
    }

    void OnPacket(AgentPacket data)
    {
        packet = data;
        trackedHands = data != null ? data.hand_count : 0;
        bool validPosition = data != null && ValidHand(data.hand_pos);
        geometryPacketReceived = validPosition && trackedHands >= 1 &&
            trackedHands <= 2 && ValidBounds(data.hand_bounds);
        if (validPosition)
        {
            receivedCenter = new Vector2(data.hand_pos[0], data.hand_pos[1]);
            if (!geometryPacketReceived && !warnedLegacySender)
            {
                warnedLegacySender = true;
                Debug.LogWarning("[AR CENTER] Posisi diterima tanpa hand_count/hand_bounds yang valid. " +
                    "Jalankan run_pipeline.py yang sudah dipatch (AR_CENTER_V2).", this);
            }
            if (trackedHands != previousHandCount)
            {
                previousHandCount = trackedHands;
                hasSmoothedCenter = false;
                Debug.Log("[AR CENTER] Tracked Hands = " + trackedHands +
                    " | Center = " + receivedCenter.ToString("F3"), this);
            }
        }
        else
        {
            hasSmoothedCenter = false;
            previousHandCount = -1;
        }

        if (data != null)
        {
            if (data.status == "CANCELLED") lastConfirmedLabel = "";
            else if ((data.new_label || data.status == "CONFIRMED") &&
                !string.IsNullOrWhiteSpace(data.label) && data.label != "NETRAL")
                lastConfirmedLabel = data.label;
        }
        receivedAt = Time.unscaledTime;
    }

    void LateUpdate()
    {
        if (Time.unscaledTime >= nextBindAt &&
            (subscribedReceiver == null || handAnchor == null || viewCamera == null ||
             subscribedReceiver != receiver))
        {
            nextBindAt = Time.unscaledTime + 0.5f;
            ResolveReferences();
            BindReceiver();
        }

        if (visual == null || labelVisual == null) return;
        HideOriginalHud();

        // Jangan mempertahankan angka di layar saat Python berhenti mengirim
        // atau ketika tangan tidak lagi terdeteksi.
        if (viewCamera == null || packet == null ||
            Time.unscaledTime - receivedAt > packetTimeout ||
            !ValidHand(packet.hand_pos) || packet.status == "IDLE")
        {
            hasSmoothedCenter = false;
            if (packet == null || Time.unscaledTime - receivedAt > packetTimeout)
            {
                trackedHands = 0;
                geometryPacketReceived = false;
            }
            SetVisible(false);
            return;
        }

        // Gunakan langsung titik tengah dari paket Python. Jangan membaca
        // transform AR_HandAnchor yang mungkin masih mengikuti tangan pertama.
        float depth = controller != null ? controller.anchorDepth : fallbackDepth;
        float near = viewCamera.nearClipPlane + 0.01f;
        float far = Mathf.Max(near, viewCamera.farClipPlane - 0.01f);
        depth = Mathf.Clamp(depth, near, far);
        if (!hasSmoothedCenter)
        {
            smoothedCenter = receivedCenter;
            hasSmoothedCenter = true;
        }
        else
        {
            float t = 1f - Mathf.Exp(-trackingSpeed * Time.unscaledDeltaTime);
            smoothedCenter = Vector2.Lerp(smoothedCenter, receivedCenter, t);
        }
        Vector3 viewport = new Vector3(smoothedCenter.x, 1f - smoothedCenter.y, depth);

        // hand_pos adalah rata-rata posisi telapak. hand_bounds adalah
        // gabungan batas landmark asli, baik satu maupun dua tangan.
        // Kedua indikator berbagi posisi X dari data Python.
        float highest = viewport.y + 0.13f;
        float lowest = viewport.y - 0.13f;
        if (geometryPacketReceived)
        {
            highest = viewport.y + (packet.hand_pos[1] - packet.hand_bounds[1]);
            lowest = viewport.y + (packet.hand_pos[1] - packet.hand_bounds[3]);
        }
        // Kecilkan bila ruang antara tangan dan HUD sempit, supaya indikator
        // tidak menutupi telapak. Jika tangan menyentuh tepi, tetap terbaca.
        float preferredDiameter = Mathf.Max(diameter, 0.17f);
        float preferredLabelHeight = Mathf.Max(labelHeight, 0.11f);
        float ringSize = Mathf.Clamp(
            (lowest - handGap - bottomHudReserve) / 1.33f,
            0.14f,
            preferredDiameter
        );
        float wordSize = Mathf.Clamp(
            1f - highest - handGap - 0.015f,
            0.075f,
            preferredLabelHeight
        );
        float aspect = Mathf.Max(0.01f, viewCamera.aspect);
        // Teks kata selebar 2,2x tinggi area label.
        float edge = Mathf.Max(ringSize * 0.75f, wordSize * 1.1f) / aspect + 0.015f;
        edge = Mathf.Min(edge, 0.45f);
        float centerX = Mathf.Clamp(viewport.x, edge, 1f - edge);
        float labelY = Mathf.Clamp(highest + handGap + wordSize * 0.5f,
            0.08f, 1f - wordSize * 0.5f - 0.015f);
        float ringY = Mathf.Clamp(lowest - handGap - ringSize * 0.5f,
            Mathf.Min(bottomHudReserve + ringSize * 0.83f, 0.75f),
            1f - ringSize * 0.5f - 0.015f);

        Vector3 bottom = viewCamera.ViewportToWorldPoint(new Vector3(0.5f, 0f, viewport.z));
        Vector3 top = viewCamera.ViewportToWorldPoint(new Vector3(0.5f, 1f, viewport.z));
        float viewHeight = Vector3.Distance(bottom, top);
        Place(labelVisual, centerX, labelY, viewport.z, viewHeight * wordSize / 100f);
        Place(visual, centerX, ringY, viewport.z, viewHeight * ringSize / CanvasSize);

        labelText.text = string.IsNullOrEmpty(lastConfirmedLabel) ? "—" : lastConfirmedLabel;
        labelCaption.text = string.IsNullOrEmpty(lastConfirmedLabel) ? "MENUNGGU" :
            packet.status == "CONFIRMED" ? "TERKONFIRMASI" : "TERJEMAHAN TERAKHIR";

        float confidence = packet.confidence;
        bool scoreValid = !float.IsNaN(confidence) && !float.IsInfinity(confidence);
        confidence = scoreValid ? Mathf.Clamp01(confidence) : 0f;
        GetPresentation(packet, scoreValid, out Color color, out string caption);

        // Panjang busur dan angka berasal dari field confidence yang sama.
        progress.fillAmount = confidence;
        progress.color = color;
        valueText.text = scoreValid ? Mathf.RoundToInt(confidence * 100f) + "%" : "--";
        float margin = packet.margin;
        string marginValue = float.IsNaN(margin) || float.IsInfinity(margin) ? "--" :
            Mathf.RoundToInt(margin * 100f) + "%";
        statusText.text = geometryPacketReceived ?
            caption + "\n" + trackedHands + " tangan · Margin " + marginValue :
            "PIPELINE LAMA\nPerbarui Python";
        statusText.color = geometryPacketReceived ? color : uncertainColor;
        SetVisible(true);
    }

    static bool ValidBounds(float[] bounds)
    {
        if (bounds == null || bounds.Length < 4) return false;
        foreach (float v in bounds)
            if (float.IsNaN(v) || float.IsInfinity(v) || v < 0f || v > 1f) return false;
        return bounds[0] <= bounds[2] && bounds[1] <= bounds[3];
    }

    void Place(GameObject obj, float x, float y, float depth, float scale)
    {
        obj.transform.SetPositionAndRotation(
            viewCamera.ViewportToWorldPoint(new Vector3(x, y, depth)),
            viewCamera.transform.rotation);
        obj.transform.localScale = Vector3.one * scale;
    }

    void SetVisible(bool visible)
    {
        if (visual != null) visual.SetActive(visible);
        if (labelVisual != null) labelVisual.SetActive(visible);
    }

    void HideGraphic(Graphic graphic)
    {
        if (graphic == null || hiddenGraphics.ContainsKey(graphic)) return;
        hiddenGraphics.Add(graphic, graphic.enabled);
        graphic.enabled = false;
    }

    void HideOriginalHud()
    {
        if (!hideOriginalHud)
        {
            RestoreOriginalHud();
            return;
        }
        if (controller != null)
        {
            HideGraphic(controller.confidenceText);
            if (controller.feedback != null)
                HideGraphic(controller.feedback.labelText);
        }
        // UI_LabelBadge hanya latar kotak huruf lama, bukan panel maupun tombol.
        if (hiddenGraphics.Count < 3 && Time.unscaledTime >= nextHudLookup)
        {
            nextHudLookup = Time.unscaledTime + 0.5f;
            GameObject badge = GameObject.Find("UI_LabelBadge");
            if (badge != null) HideGraphic(badge.GetComponent<Image>());
        }
    }

    void RestoreOriginalHud()
    {
        foreach (var item in hiddenGraphics)
            if (item.Key != null) item.Key.enabled = item.Value;
        hiddenGraphics.Clear();
    }

    static bool ValidHand(float[] hand)
    {
        if (hand == null || hand.Length < 2) return false;
        for (int i = 0; i < 2; i++)
            if (float.IsNaN(hand[i]) || float.IsInfinity(hand[i])) return false;
        return hand[0] >= 0f && hand[0] <= 1f && hand[1] >= 0f && hand[1] <= 1f;
    }

    void GetPresentation(AgentPacket p, bool valid, out Color color, out string caption)
    {
        // Status berasal dari keputusan agen, jadi confidence tinggi saja
        // tidak langsung membuat lingkaran hijau.
        if (!valid || p.status == "UNCERTAIN" || p.status == "CANCELLED")
        {
            color = uncertainColor;
            caption = p.status == "CANCELLED" ? "DIBATALKAN" : "ULANGI GESTUR";
            return;
        }
        if (p.status == "CONFIRMED")
        {
            color = confirmedColor;
            caption = "TERKONFIRMASI";
            return;
        }

        if (p.warnings != null)
        {
            foreach (string warning in p.warnings)
            {
                if (warning == "LIGHT_DARK" || warning == "LIGHT_BRIGHT")
                {
                    color = confirmingColor;
                    caption = warning == "LIGHT_DARK" ? "TAMBAH CAHAYA" : "KURANGI CAHAYA";
                    return;
                }
            }
        }

        color = p.status == "CONFIRMING" ? confirmingColor : readingColor;
        caption = p.status == "CONFIRMING" ? "TAHAN GESTUR" : "MEMBACA";
    }

    void CreateVisual()
    {
        if (visual != null) return;
        visual = new GameObject("AR_ConfidenceVisual", typeof(RectTransform), typeof(Canvas));
        Canvas canvas = visual.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.sortingOrder = 20;
        RectTransform root = (RectTransform)visual.transform;
        root.sizeDelta = new Vector2(CanvasSize, CanvasSize);

        // Sprite cincin transparan dibentuk sekali saat mulai, tanpa aset eksternal.
        const int size = 256;
        ringTexture = new Texture2D(size, size, TextureFormat.RGBA32, false);
        ringTexture.wrapMode = TextureWrapMode.Clamp;
        ringTexture.filterMode = FilterMode.Bilinear;
        Color32[] pixels = new Color32[size * size];
        float center = (size - 1) * 0.5f;
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float r = new Vector2(x - center, y - center).magnitude;
            float opacity = Mathf.Clamp01(Mathf.Min(125f - r, r - 107f));
            pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(opacity * 255));
        }
        ringTexture.SetPixels32(pixels);
        ringTexture.Apply(false, false);
        ringSprite = Sprite.Create(ringTexture, new Rect(0, 0, size, size),
            new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);

        Image track = CreateRing("Track", root);
        track.color = new Color(0.04f, 0.10f, 0.17f, 0.65f);
        progress = CreateRing("Confidence", root);
        progress.type = Image.Type.Filled;
        progress.fillMethod = Image.FillMethod.Radial360;
        progress.fillOrigin = (int)Image.Origin360.Top;
        progress.fillClockwise = true;
        progress.fillAmount = 0f;

        valueText = CreateText("Percentage", root, Vector2.zero, new Vector2(180, 80), 50f);
        valueText.color = Color.white;
        statusText = CreateText("Decision", root, new Vector2(0, -123),
            new Vector2(300, 60), 23f);

        // Canvas label terpisah agar posisi mengikuti batas atas kedua tangan.
        labelVisual = new GameObject("AR_TranslationVisual", typeof(RectTransform), typeof(Canvas));
        Canvas labelCanvas = labelVisual.GetComponent<Canvas>();
        labelCanvas.renderMode = RenderMode.WorldSpace;
        labelCanvas.sortingOrder = 20;
        RectTransform labelRoot = (RectTransform)labelVisual.transform;
        labelRoot.sizeDelta = new Vector2(220, 100);
        labelText = CreateText("Translation", labelRoot, new Vector2(0, 13),
            new Vector2(220, 68), 65f);
        labelText.color = Color.white;
        labelCaption = CreateText("TranslationCaption", labelRoot, new Vector2(0, -35),
            new Vector2(220, 26), 19f);
        labelCaption.color = new Color32(169, 214, 245, 255);
        SetVisible(false);
    }

    Image CreateRing(string objectName, RectTransform parent)
    {
        GameObject child = new GameObject(objectName, typeof(RectTransform), typeof(Image));
        RectTransform rect = (RectTransform)child.transform;
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = Vector2.zero;
        rect.sizeDelta = new Vector2(CanvasSize, CanvasSize);
        Image image = child.GetComponent<Image>();
        image.sprite = ringSprite;
        image.raycastTarget = false;
        return image;
    }

    TextMeshProUGUI CreateText(string objectName, RectTransform parent, Vector2 position,
        Vector2 size, float fontSize)
    {
        GameObject child = new GameObject(objectName, typeof(RectTransform), typeof(TextMeshProUGUI));
        RectTransform rect = (RectTransform)child.transform;
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;

        TextMeshProUGUI text = child.GetComponent<TextMeshProUGUI>();
        if (font != null) text.font = font;
        text.fontSize = fontSize;
        text.fontStyle = FontStyles.Bold;
        text.alignment = TextAlignmentOptions.Center;
        text.enableAutoSizing = true;
        text.fontSizeMin = fontSize * 0.55f;
        text.fontSizeMax = fontSize;
        text.enableWordWrapping = false;
        text.richText = false;
        text.overflowMode = TextOverflowModes.Truncate;
        text.raycastTarget = false;

        // Kontras untuk webcam terang maupun gelap; material teks ini milik
        // instance TMP, bukan modifikasi global pada aset font proyek.
        if (text.font != null)
        {
            text.outlineColor = new Color32(5, 13, 22, 255);
            text.outlineWidth = 0.24f;
        }
        return text;
    }

    void OnDisable()
    {
        UnbindReceiver();
        packet = null;
        RestoreOriginalHud();
        SetVisible(false);
    }

    void OnDestroy()
    {
        if (visual != null) Destroy(visual);
        if (labelVisual != null) Destroy(labelVisual);
        if (ringSprite != null) Destroy(ringSprite);
        if (ringTexture != null) Destroy(ringTexture);
    }
}