using UnityEngine;

/// <summary>
/// Pembatas area/papan susun balok huruf (issue #21).
/// Membuat 4 pagar BoxCollider tak terlihat dan 1 Lantai_Tebal BoxCollider di bawah permukaan
/// agar balok tidak jatuh keluar papan atau menembus Plane MeshCollider yang tipis.
/// Menggunakan BoxCollider saja (0 segitiga tambahan).
/// </summary>
public class BoardBounds : MonoBehaviour
{
    [Header("Ukuran Area Papan")]
    [Tooltip("Lebar (X) dan kedalaman (Z) area susun. Plane standar Unity 10x10.")]
    public Vector2 boardSize = new Vector2(9.4f, 9.4f);
    [Tooltip("Tinggi dinding pagar pembatas.")]
    public float wallHeight = 10f;
    [Tooltip("Ketebalan dinding pagar.")]
    public float wallThickness = 0.5f;
    [Tooltip("Ketebalan collider lantai cadangan di bawah permukaan Plane.")]
    public float floorThickness = 0.5f;

    bool _initialized;

    void Awake()
    {
        BuildBounds();
    }

    void BuildBounds()
    {
        if (_initialized) return;
        _initialized = true;

        float halfX = boardSize.x * 0.5f;
        float halfZ = boardSize.y * 0.5f;
        float wallCenterY = wallHeight * 0.5f;

        CreateBox("Pagar_Kiri",
            new Vector3(-halfX - wallThickness * 0.5f, wallCenterY, 0f),
            new Vector3(wallThickness, wallHeight, boardSize.y + wallThickness * 2f));

        CreateBox("Pagar_Kanan",
            new Vector3(halfX + wallThickness * 0.5f, wallCenterY, 0f),
            new Vector3(wallThickness, wallHeight, boardSize.y + wallThickness * 2f));

        CreateBox("Pagar_Depan",
            new Vector3(0f, wallCenterY, -halfZ - wallThickness * 0.5f),
            new Vector3(boardSize.x + wallThickness * 2f, wallHeight, wallThickness));

        CreateBox("Pagar_Belakang",
            new Vector3(0f, wallCenterY, halfZ + wallThickness * 0.5f),
            new Vector3(boardSize.x + wallThickness * 2f, wallHeight, wallThickness));

        CreateBox("Lantai_Tebal",
            new Vector3(0f, -floorThickness * 0.5f, 0f),
            new Vector3(boardSize.x + wallThickness * 2f, floorThickness, boardSize.y + wallThickness * 2f));
    }

    void CreateBox(string childName, Vector3 localPos, Vector3 size)
    {
        if (transform.Find(childName) != null) return;

        var go = new GameObject(childName);
        go.layer = 2; // Ignore Raycast agar Pagar_Depan tidak menghalangi klik/drag balok
        go.transform.SetParent(transform, false);
        go.transform.localPosition = localPos;
        go.transform.localRotation = Quaternion.identity;

        var box = go.AddComponent<BoxCollider>();
        box.size = size;
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0.18f, 0.85f, 0.45f, 0.8f);
        Vector3 center = transform.TransformPoint(new Vector3(0f, wallHeight * 0.5f, 0f));
        Vector3 size = new Vector3(boardSize.x, wallHeight, boardSize.y);
        Gizmos.DrawWireCube(center, size);
    }
}
