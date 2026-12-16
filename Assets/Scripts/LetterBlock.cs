using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

/// <summary>
/// Balok huruf fisik (issue #21). Kubus dengan Rigidbody + BoxCollider
/// sehingga bisa jatuh, bertabrakan, dan digeser tanpa saling menembus (clipping).
///
/// Struktur yang dipakai (baik dari Prefab maupun dibuat lewat kode):
///   Balok_A        (Rigidbody + BoxCollider + script ini)
///    ├─ Kubus      (mesh + material, tanpa collider)
///    └─ Huruf      (TextMeshPro 3D)
/// </summary>
[RequireComponent(typeof(Rigidbody))]
[RequireComponent(typeof(BoxCollider))]
public class LetterBlock : MonoBehaviour
{
    public char Letter { get; private set; }

    [Header("Referensi Prefab")]
    [Tooltip("Komponen TMP_Text anak untuk menampilkan huruf.")]
    public TMP_Text labelText;

    [Header("Fisika Geser (Anti-Clipping)")]
    [Tooltip("Kecepatan balok mengejar posisi kursor saat digeser.")]
    public float dragFollowSpeed = 18f;
    [Tooltip("Batas kecepatan maksimal saat digeser agar tidak menembus tembok/balok lain.")]
    public float maxDragSpeed = 15f;
    [Tooltip("Hambatan udara normal saat balok jatuh bebas.")]
    public float normalDrag = 0.5f;
    [Tooltip("Hambatan saat digeser agar gerakan tidak memantul liar.")]
    public float dragModeDrag = 10f;
    [Tooltip("Kunci rotasi agar huruf tetap tegak menghadap kamera.")]
    public bool keepUpright = true;
    [Tooltip("Kunci sumbu Z agar balok tetap sejajar di depan papan dan tidak terdorong ke belakang KubusAlfabet.")]
    public bool lockZAxis = true;

    static readonly RaycastHit[] _rayHits = new RaycastHit[16];

    Rigidbody _rb;
    Camera _cam;
    Plane _dragPlane;
    Vector3 _grabOffset;
    Vector3 _targetPos;
    bool _dragging;

    /// <summary>Bangun balok lengkap lewat kode (fallback jika prefab belum dipasang).</summary>
    public static LetterBlock Create(char letter, Vector3 pos, Material mat, float size = 0.8f)
    {
        var root = new GameObject("Balok_" + letter);
        root.transform.position = pos;

        // visual: kubus tanpa collider (collider ditaruh di root agar rapi)
        var visual = GameObject.CreatePrimitive(PrimitiveType.Cube);
        visual.name = "Kubus";
        visual.transform.SetParent(root.transform, false);
        visual.transform.localScale = Vector3.one * size;
        Destroy(visual.GetComponent<Collider>());
        if (mat != null) visual.GetComponent<MeshRenderer>().sharedMaterial = mat;

        // huruf di sisi -Z menghadap kamera (kamera melihat ke arah +Z);
        // jangan diputar 180 derajat karena TMP satu sisi dan akan tidak terlihat
        var textGo = new GameObject("Huruf");
        textGo.transform.SetParent(root.transform, false);
        textGo.transform.localPosition = new Vector3(0f, 0f, -size * 0.51f);
        textGo.transform.localRotation = Quaternion.identity;
        // Isi font dan fontSharedMaterial secara eksplisit agar TextMeshPro 3D
        // langsung memakai material bersama tanpa membuat salinan material per balok.
        var font = TMP_Settings.defaultFontAsset;
        var tmp = textGo.AddComponent<TextMeshPro>();
        if (font != null)
        {
            tmp.font = font;
            if (font.material != null) tmp.fontSharedMaterial = font.material;
        }
        tmp.text = letter.ToString();
        tmp.fontSize = size * 10f;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.enableWordWrapping = false;
        tmp.overflowMode = TextOverflowModes.Overflow;
        tmp.color = Color.white;
        tmp.rectTransform.sizeDelta = new Vector2(size, size);

        var col = root.AddComponent<BoxCollider>();
        col.size = Vector3.one * size;

        var rb = root.AddComponent<Rigidbody>();
        rb.mass = 1f;
        rb.drag = 0.5f;          // redam gesekan agar tidak meluncur terus
        rb.angularDrag = 5f;     // redam putaran
        // catatan: Unity 2022 masih pakai rb.velocity / rb.drag.
        // Unity 6 mengganti nama jadi linearVelocity / linearDamping.

        var block = root.AddComponent<LetterBlock>();
        block.labelText = tmp;
        block.Setup(letter, mat, size);
        return block;
    }

    /// <summary>Inisialisasi instance balok (dipakai oleh Prefab maupun Create).</summary>
    public void Setup(char letter, Material mat = null, float size = 0.8f)
    {
        Letter = char.ToUpperInvariant(letter);
        gameObject.name = "Balok_" + Letter;

        var col = GetComponent<BoxCollider>();
        if (col != null) col.size = Vector3.one * size;

        // Atur skala dan material pada visual kubus
        var cubeTransform = transform.Find("Kubus");
        MeshRenderer cubeRenderer = null;
        if (cubeTransform != null)
        {
            cubeRenderer = cubeTransform.GetComponent<MeshRenderer>();
        }
        else
        {
            foreach (var mr in GetComponentsInChildren<MeshRenderer>())
            {
                if (mr.GetComponent<TMP_Text>() == null)
                {
                    cubeRenderer = mr;
                    cubeTransform = mr.transform;
                    break;
                }
            }
        }
        if (cubeTransform != null) cubeTransform.localScale = Vector3.one * size;
        if (cubeRenderer != null && mat != null) cubeRenderer.sharedMaterial = mat;
        if (cubeRenderer != null) {
            cubeRenderer.shadowCastingMode = ShadowCastingMode.Off;
            cubeRenderer.receiveShadows = false;
        }

        // Atur teks huruf di sisi depan (-Z)
        if (labelText == null) labelText = GetComponentInChildren<TMP_Text>();
        if (labelText != null)
        {
            labelText.text = Letter.ToString();
            labelText.fontSize = size * 10f;
            labelText.enableWordWrapping = false;
            labelText.overflowMode = TextOverflowModes.Overflow;
            labelText.alignment = TextAlignmentOptions.Center;
            labelText.transform.localPosition = new Vector3(0f, 0f, -size * 0.51f);
            labelText.transform.localRotation = Quaternion.identity;
            labelText.rectTransform.sizeDelta = new Vector2(size, size);
        }

        ConfigurePhysics();
    }

    void Awake()
    {
        _rb = GetComponent<Rigidbody>();
        if (labelText == null) labelText = GetComponentInChildren<TMP_Text>();
        ConfigurePhysics();
    }

    void ConfigurePhysics()
    {
        if (_rb == null) _rb = GetComponent<Rigidbody>();
        if (_rb == null) return;

        // ContinuousDynamic + Interpolate mencegah balok menembus lantai atau balok lain saat bergerak cepat
        _rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        _rb.interpolation = RigidbodyInterpolation.Interpolate;
        _rb.drag = normalDrag;
        _rb.angularDrag = 5f;
        var constraints = RigidbodyConstraints.None;
        if (keepUpright) constraints |= RigidbodyConstraints.FreezeRotation;
        if (lockZAxis) constraints |= RigidbodyConstraints.FreezePositionZ;
        _rb.constraints = constraints;
    }

    // --- geser pakai mouse / sentuhan (berbasis velocity agar tidak clipping) ---
    // OnMouseDown tidak dipakai karena project mengaktifkan Input System baru
    // (activeInputHandler = 2). Jadi raycast manual memakai Pointer.current.

    void Update()
    {
        var pointer = Pointer.current;
        if (pointer == null) return;

        if (pointer.press.wasPressedThisFrame)
        {
            TryGrab(pointer.position.ReadValue());
        }
        else if (_dragging && pointer.press.isPressed)
        {
            UpdateDragTarget(pointer.position.ReadValue());
        }
        else if (_dragging)
        {
            Release();
        }
    }

    void FixedUpdate()
    {
        if (!_dragging || _rb == null) return;

        // Gerakkan balok lewat velocity (tetap non-kinematic) supaya collider terus aktif
        // dan balok tidak bisa menembus lantai, pagar pembatas, atau balok huruf lain.
        Vector3 delta = _targetPos - _rb.position;
        _rb.velocity = Vector3.ClampMagnitude(delta * dragFollowSpeed, maxDragSpeed);
    }

    void TryGrab(Vector2 screenPos)
    {
        _cam = Camera.main;
        if (_cam == null) return;

        var ray = _cam.ScreenPointToRay(screenPos);
        int count = Physics.RaycastNonAlloc(ray, _rayHits, 100f);
        if (count == 0) return;

        // Pilih balok terdekat yang terkena raycast; abaikan pagar/objek lain di depannya
        LetterBlock closestBlock = null;
        float closestDist = float.PositiveInfinity;
        for (int i = 0; i < count; i++)
        {
            var hit = _rayHits[i];
            if (hit.distance >= closestDist) continue;
            var block = hit.collider.GetComponentInParent<LetterBlock>();
            if (block == null) continue;
            closestDist = hit.distance;
            closestBlock = block;
        }
        if (closestBlock != this) return;

        _dragging = true;
        _rb.isKinematic = false;
        _rb.useGravity = false;
        _rb.drag = dragModeDrag;

        // bidang geser: sejajar layar, melewati posisi balok
        _dragPlane = new Plane(-_cam.transform.forward, transform.position);
        _grabOffset = transform.position - PointOnPlane(ray);
        _targetPos = _rb.position;
    }

    void UpdateDragTarget(Vector2 screenPos)
    {
        if (_cam == null) return;
        var ray = _cam.ScreenPointToRay(screenPos);
        _targetPos = PointOnPlane(ray) + _grabOffset;
    }

    void Release()
    {
        _dragging = false;
        if (_rb == null) return;

        _rb.isKinematic = false;
        _rb.useGravity = true;
        _rb.drag = normalDrag;
        _rb.velocity = Vector3.zero;        // jangan terbang saat dilepas
        _rb.angularVelocity = Vector3.zero;
    }

    void OnDisable()
    {
        if (_dragging) Release();
    }

    Vector3 PointOnPlane(Ray ray)
    {
        return _dragPlane.Raycast(ray, out float d) ? ray.GetPoint(d) : transform.position;
    }
}
