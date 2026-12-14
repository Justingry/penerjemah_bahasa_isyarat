using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Alat bantu 1-klik di Unity Editor untuk kebutuhan Issue #21:
/// 1. Membuat Prefab BalokHuruf dengan material Warna Utama (#2E86C1) dan TMP 3D.
/// 2. Memasang BoardBounds, LetterSpawner, dan WordReader di scene aktif
///    (mendukung Main Scene bersama SignAppController maupun Projek Translate Bahasa Isyarat).
/// </summary>
public static class Issue21SetupTools
{
    const string PrefabFolder = "Assets/Prefabs";
    const string PrefabPath = "Assets/Prefabs/BalokHuruf.prefab";
    const string MaterialPath = "Assets/Materials/Warna Utama.mat";

    [MenuItem("Tools/Issue 21/1. Buat Prefab BalokHuruf")]
    public static void CreateLetterBlockPrefab()
    {
        EnsureFolder(PrefabFolder);

        const float size = 0.8f;
        var mat = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
        var font = TMP_Settings.defaultFontAsset;

        var root = new GameObject("BalokHuruf");
        try
        {
            // Visual kubus tanpa collider agar collider tunggal berada di root
            var visual = GameObject.CreatePrimitive(PrimitiveType.Cube);
            visual.name = "Kubus";
            visual.transform.SetParent(root.transform, false);
            visual.transform.localScale = Vector3.one * size;
            Object.DestroyImmediate(visual.GetComponent<Collider>());
            if (mat != null) visual.GetComponent<MeshRenderer>().sharedMaterial = mat;

            // Teks huruf 3D menghadap kamera (-Z), tanpa rotasi 180
            var textGo = new GameObject("Huruf");
            textGo.transform.SetParent(root.transform, false);
            textGo.transform.localPosition = new Vector3(0f, 0f, -size * 0.51f);
            textGo.transform.localRotation = Quaternion.identity;

            var tmp = textGo.AddComponent<TextMeshPro>();
            if (font != null)
            {
                tmp.font = font;
                if (font.material != null) tmp.fontSharedMaterial = font.material;
            }
            tmp.text = "A";
            tmp.fontSize = size * 10f;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.enableWordWrapping = false;
            tmp.overflowMode = TextOverflowModes.Overflow;
            tmp.color = Color.white;
            tmp.rectTransform.sizeDelta = new Vector2(size, size);

            // Fisika di root
            var col = root.AddComponent<BoxCollider>();
            col.size = Vector3.one * size;

            var rb = root.AddComponent<Rigidbody>();
            rb.mass = 1f;
            rb.drag = 0.5f;
            rb.angularDrag = 5f;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.constraints = RigidbodyConstraints.FreezeRotation | RigidbodyConstraints.FreezePositionZ;

            var block = root.AddComponent<LetterBlock>();
            block.labelText = tmp;

            var prefabAsset = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            var prefabBlock = prefabAsset != null ? prefabAsset.GetComponent<LetterBlock>() : null;
            var spawner = Object.FindObjectOfType<LetterSpawner>();
            if (spawner != null && prefabBlock != null)
            {
                Undo.RecordObject(spawner, "Assign BalokHuruf Prefab");
                spawner.blockPrefab = prefabBlock;
                if (spawner.blockMaterial == null && mat != null) spawner.blockMaterial = mat;
                EditorUtility.SetDirty(spawner);
                EditorSceneManager.MarkSceneDirty(spawner.gameObject.scene);
            }

            if (prefabAsset != null)
            {
                Selection.activeObject = prefabAsset;
                EditorGUIUtility.PingObject(prefabAsset);
            }

            Debug.Log($"[Issue 21] Prefab berhasil dibuat di {PrefabPath}" +
                      (spawner != null ? " dan langsung dipasang ke LetterSpawner." : "."));
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    [MenuItem("Tools/Issue 21/2. Pasang Fisika Papan & Komponen di Scene")]
    public static void SetupScenePhysicsAndComponents()
    {
        var prefabBlock = AssetDatabase.LoadAssetAtPath<LetterBlock>(PrefabPath);
        var mat = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);

        var signApp = Object.FindObjectOfType<SignAppController>();
        if (signApp != null)
        {
            SetupMainScene(signApp, prefabBlock, mat);
            return;
        }

        // Fallback untuk scene standalone (Projek Translate Bahasa Isyarat.unity)
        var lantai = GameObject.Find("lantai");
        if (lantai != null)
        {
            if (lantai.GetComponent<BoardBounds>() == null)
            {
                Undo.AddComponent<BoardBounds>(lantai);
            }
        }
        else
        {
            Debug.LogWarning("[Issue 21] GameObject 'lantai' tidak ditemukan di scene aktif.");
        }

        var gm = GameObject.Find("GameManager");
        if (gm == null)
        {
            var existingSpawner = Object.FindObjectOfType<LetterSpawner>();
            gm = existingSpawner != null ? existingSpawner.gameObject : new GameObject("GameManager");
            if (existingSpawner == null) Undo.RegisterCreatedObjectUndo(gm, "Buat GameManager");
        }

        var spawner = gm.GetComponent<LetterSpawner>() ?? Undo.AddComponent<LetterSpawner>(gm);
        var reader = gm.GetComponent<WordReader>() ?? Undo.AddComponent<WordReader>(gm);

        Undo.RecordObject(spawner, "Configure LetterSpawner");
        if (prefabBlock != null) spawner.blockPrefab = prefabBlock;
        if (spawner.blockMaterial == null && mat != null) spawner.blockMaterial = mat;
        if (lantai != null)
        {
            Vector3 floorPos = lantai.transform.position;
            spawner.spawnOrigin = new Vector3(floorPos.x, floorPos.y + 4.0f, floorPos.z - 2.1f);
        }
        EditorUtility.SetDirty(spawner);
        EditorUtility.SetDirty(reader);
        EditorSceneManager.MarkSceneDirty(gm.scene);

        Debug.Log("[Issue 21] Fisika papan (BoardBounds) dan komponen GameManager siap. Simpan scene dengan Ctrl+S.");
    }

    static void SetupMainScene(SignAppController signApp, LetterBlock prefabBlock, Material mat)
    {
        // 1. Buat papan susun tak terlihat tepat di atas UI bar bawah & di depan WebcamCanvas (z=0)
        var papan = GameObject.Find("PapanSusun");
        if (papan == null)
        {
            papan = new GameObject("PapanSusun");
            Undo.RegisterCreatedObjectUndo(papan, "Buat PapanSusun");
        }
        Undo.RecordObject(papan.transform, "Posisikan PapanSusun");
        papan.transform.position = new Vector3(0f, -1.50f, -2.5f);

        var bounds = papan.GetComponent<BoardBounds>() ?? Undo.AddComponent<BoardBounds>(papan);
        Undo.RecordObject(bounds, "Atur BoardBounds PapanSusun");
        bounds.boardSize = new Vector2(8.8f, 2.4f);
        EditorUtility.SetDirty(bounds);

        // 2. Pasang LetterSpawner & WordReader pada _Managers bersama SignAppController
        var managerGo = signApp.gameObject;
        var spawner = managerGo.GetComponent<LetterSpawner>() ?? Undo.AddComponent<LetterSpawner>(managerGo);
        var reader = managerGo.GetComponent<WordReader>() ?? Undo.AddComponent<WordReader>(managerGo);

        Undo.RecordObject(spawner, "Konfigurasi LetterSpawner Main Scene");
        if (prefabBlock != null) spawner.blockPrefab = prefabBlock;
        if (spawner.blockMaterial == null && mat != null) spawner.blockMaterial = mat;
        spawner.spawnOrigin = new Vector3(0f, 3.2f, -2.5f);
        spawner.spawnSpacing = 0.9f;
        spawner.spawnHalfWidth = 3.6f;
        spawner.allowKeyboardTest = true;
        EditorUtility.SetDirty(spawner);

        Undo.RecordObject(reader, "Hubungkan WordReader ke SentenceText");
        if (signApp.sentenceText != null) reader.wordText = signApp.sentenceText;
        EditorUtility.SetDirty(reader);

        Undo.RecordObject(signApp, "Hubungkan SignAppController ke Issue 21");
        signApp.letterSpawner = spawner;
        signApp.wordReader = reader;
        EditorUtility.SetDirty(signApp);

        EditorSceneManager.MarkSceneDirty(managerGo.scene);
        Debug.Log("[Issue 21] Terpasang di Main Scene (_Managers + PapanSusun) dan terhubung ke SignAppController & SentenceText. Simpan scene dengan Ctrl+S.");
    }

    static void EnsureFolder(string folderPath)
    {
        if (AssetDatabase.IsValidFolder(folderPath)) return;
        string[] parts = folderPath.Split('/');
        string current = parts[0];
        for (int i = 1; i < parts.Length; i++)
        {
            string next = current + "/" + parts[i];
            if (!AssetDatabase.IsValidFolder(next))
            {
                AssetDatabase.CreateFolder(current, parts[i]);
            }
            current = next;
        }
    }
}
