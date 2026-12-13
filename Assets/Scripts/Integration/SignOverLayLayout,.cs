using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Merapikan tata letak OverlayCanvas secara otomatis ke bar bawah bertema Kelompok 5 (#2E86C1)
/// agar teks tidak bertabrakan satu sama lain maupun dengan PerformanceHUD di kiri atas.
/// </summary>
[ExecuteAlways]
public class SignOverlayLayout : MonoBehaviour
{
    static readonly Color32 PrimaryBlue = new Color32(46, 134, 193, 255);     // #2E86C1
    static readonly Color32 PanelDark = new Color32(13, 27, 42, 215);         // Latar gelap transparan
    static readonly Color32 SoftBlueText = new Color32(169, 214, 245, 255);   // Status & confidence

    private void OnEnable()
    {
        ApplyLayout();
    }

    [ContextMenu("Rapikan Layout Sekarang")]
    public void ApplyLayout()
    {
        Canvas canvas = GetComponent<Canvas>();
        if (canvas != null)
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;

        CanvasScaler scaler = GetComponent<CanvasScaler>();
        if (scaler != null)
        {
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
        }

        // 1. Panel latar bar bawah + garis aksen #2E86C1 + kotak badge huruf
        RectTransform bottomPanel = EnsurePanel("UI_BottomPanel", transform, PanelDark);
        bottomPanel.SetSiblingIndex(0);
        SetStretchBottom(bottomPanel, 0f, 0f, 0f, 210f);

        RectTransform accentLine = EnsurePanel("UI_AccentLine", bottomPanel, PrimaryBlue);
        accentLine.anchorMin = new Vector2(0f, 1f);
        accentLine.anchorMax = new Vector2(1f, 1f);
        accentLine.pivot = new Vector2(0.5f, 1f);
        accentLine.offsetMin = new Vector2(0f, -5f);
        accentLine.offsetMax = new Vector2(0f, 0f);
        ResetZAndScale(accentLine);

        RectTransform labelBadge = EnsurePanel("UI_LabelBadge", bottomPanel, PrimaryBlue);
        SetCornerBottomLeft(labelBadge, 24f, 20f, 130f, 120f);

        // 2. MessageText (baris atas kiri dalam bar bawah)
        Transform msgObj = FindChildIgnoreCase("MessageText");
        if (msgObj != null)
        {
            RectTransform rt = msgObj.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 0f);
            rt.anchorMax = new Vector2(0.55f, 0f);
            rt.pivot = new Vector2(0f, 0f);
            rt.offsetMin = new Vector2(24f, 152f);
            rt.offsetMax = new Vector2(-12f, 196f);
            ResetZAndScale(rt);

            StyleText(msgObj, 24f, Color.white, TextAlignmentOptions.MidlineLeft, FontStyles.Normal, false);
        }

        // 3. ConfidenceText (baris atas kanan dalam bar bawah)
        Transform confObj = FindChildIgnoreCase("ConfidenceText");
        if (confObj != null)
        {
            RectTransform rt = confObj.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.55f, 0f);
            rt.anchorMax = new Vector2(1f, 0f);
            rt.pivot = new Vector2(1f, 0f);
            rt.offsetMin = new Vector2(12f, 152f);
            rt.offsetMax = new Vector2(-24f, 196f);
            ResetZAndScale(rt);

            StyleText(confObj, 22f, SoftBlueText, TextAlignmentOptions.MidlineRight, FontStyles.Normal, false);
        }

        // 4. labelText (huruf besar tepat di dalam kotak biru kiri bawah)
        Transform lblObj = FindChildIgnoreCase("labelText");
        if (lblObj != null)
        {
            RectTransform rt = lblObj.GetComponent<RectTransform>();
            SetCornerBottomLeft(rt, 24f, 20f, 130f, 120f);
            StyleText(lblObj, 72f, Color.white, TextAlignmentOptions.Center, FontStyles.Bold, false);
        }

        // 5. SentenceText (tengah bar bawah, antara kotak huruf dan tombol Batal)
        Transform sentObj = FindChildIgnoreCase("SentenceText");
        if (sentObj != null)
        {
            RectTransform rt = sentObj.GetComponent<RectTransform>();
            SetStretchBottom(rt, 176f, 250f, 20f, 140f);
            StyleText(sentObj, 38f, Color.white, TextAlignmentOptions.MidlineLeft, FontStyles.Bold, true);
        }

        // 6. Btn_Batal (pojok kanan bawah)
        Transform btnObj = FindChildIgnoreCase("Btn_Batal");
        if (btnObj != null)
        {
            RectTransform rt = btnObj.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(1f, 0f);
            rt.anchorMax = new Vector2(1f, 0f);
            rt.pivot = new Vector2(1f, 0f);
            rt.anchoredPosition = new Vector2(-24f, 30f);
            rt.sizeDelta = new Vector2(200f, 100f);
            ResetZAndScale(rt);

            Image img = btnObj.GetComponent<Image>();
            if (img != null) img.color = PrimaryBlue;

            TMP_Text btnText = btnObj.GetComponentInChildren<TMP_Text>();
            if (btnText != null)
            {
                RectTransform trt = btnText.GetComponent<RectTransform>();
                trt.anchorMin = Vector2.zero;
                trt.anchorMax = Vector2.one;
                trt.offsetMin = Vector2.zero;
                trt.offsetMax = Vector2.zero;
                ResetZAndScale(trt);

                btnText.text = "Batal";
                btnText.fontSize = 32f;
                btnText.fontStyle = FontStyles.Bold;
                btnText.color = Color.white;
                btnText.alignment = TextAlignmentOptions.Center;
            }
        }
    }

    private Transform FindChildIgnoreCase(string targetName)
    {
        for (int i = 0; i < transform.childCount; i++)
        {
            Transform child = transform.GetChild(i);
            if (string.Equals(child.name, targetName, System.StringComparison.OrdinalIgnoreCase))
                return child;
        }
        return null;
    }

    private RectTransform EnsurePanel(string panelName, Transform parent, Color32 color)
    {
        Transform existing = parent.Find(panelName);
        GameObject go;
        if (existing != null)
        {
            go = existing.gameObject;
        }
        else
        {
            go = new GameObject(panelName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.transform.SetParent(parent, false);
        }

        Image img = go.GetComponent<Image>();
        img.color = color;
        img.raycastTarget = false;
        return go.GetComponent<RectTransform>();
    }

    private static void StyleText(
        Transform obj,
        float fontSize,
        Color color,
        TextAlignmentOptions alignment,
        FontStyles style,
        bool wrap)
    {
        TMP_Text tmp = obj.GetComponent<TMP_Text>();
        if (tmp == null) return;
        tmp.fontSize = fontSize;
        tmp.color = color;
        tmp.alignment = alignment;
        tmp.fontStyle = style;
        tmp.enableWordWrapping = wrap;
        tmp.overflowMode = TextOverflowModes.Ellipsis;
        tmp.raycastTarget = false;
    }

    private static void SetStretchBottom(RectTransform rt, float left, float right, float bottom, float top)
    {
        rt.anchorMin = new Vector2(0f, 0f);
        rt.anchorMax = new Vector2(1f, 0f);
        rt.pivot = new Vector2(0.5f, 0f);
        rt.offsetMin = new Vector2(left, bottom);
        rt.offsetMax = new Vector2(-right, top);
        ResetZAndScale(rt);
    }

    private static void SetCornerBottomLeft(RectTransform rt, float x, float y, float w, float h)
    {
        rt.anchorMin = new Vector2(0f, 0f);
        rt.anchorMax = new Vector2(0f, 0f);
        rt.pivot = new Vector2(0f, 0f);
        rt.anchoredPosition = new Vector2(x, y);
        rt.sizeDelta = new Vector2(w, h);
        ResetZAndScale(rt);
    }

    private static void ResetZAndScale(RectTransform rt)
    {
        Vector3 pos = rt.anchoredPosition3D;
        pos.z = 0f;
        rt.anchoredPosition3D = pos;
        rt.localRotation = Quaternion.identity;
        rt.localScale = Vector3.one;
    }
}