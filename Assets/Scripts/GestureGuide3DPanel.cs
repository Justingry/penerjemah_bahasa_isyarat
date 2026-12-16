using System;
using System.Collections.Generic;
using UnityEngine;
using TMPro;

namespace SignTranslator.UI
{
    public class GestureGuide3DPanel : MonoBehaviour
    {
        [Serializable]
        public class LetterModel
        {
            public string letter;

            public GameObject prefab;

            public Vector3 localPosition =
                Vector3.zero;

            public Vector3 localEulerAngles =
                Vector3.zero;

            public float localScale = 1f;
        }

        [Header("Panggung Model")]
        [SerializeField]
        private Transform modelAnchor;

        [SerializeField]
        private Camera guideCamera;

        [SerializeField]
        private float rotateSpeedDegPerSecond = 20f;

        [Header("Pengaturan Kamera")]
        [SerializeField]
        private bool autoFrame = true;

        [Range(1f, 3f)]
        [SerializeField]
        private float cameraPadding = 1.25f;

        [Header("Teks")]
        [SerializeField]
        private TMP_Text captionText;

        [Header("Daftar Model")]
        [SerializeField]
        private LetterModel[] models;

        private readonly Dictionary<string, GameObject>
            spawned =
                new Dictionary<string, GameObject>(
                    StringComparer.OrdinalIgnoreCase
                );

        private GameObject currentModel;
        private string currentLetter = "";

        private void Awake()
        {
            Clear();
        }

        private void Update()
        {
            if (currentModel == null ||
                modelAnchor == null)
                return;

            modelAnchor.Rotate(
                0f,
                rotateSpeedDegPerSecond *
                Time.deltaTime,
                0f,
                Space.Self
            );
        }

        public void ShowLetter(string letter)
        {
            TryShowLetter(letter);
        }

        public bool TryShowLetter(string letter)
        {
            if (string.IsNullOrWhiteSpace(letter))
            {
                Clear();
                return false;
            }

            if (modelAnchor == null)
            {
                Debug.LogError(
                    "[Guide3D] Model Anchor belum diisi."
                );

                return false;
            }

            if (guideCamera == null ||
                guideCamera == Camera.main)
            {
                Debug.LogError(
                    "[Guide3D] Isi Guide Camera " +
                    "dengan kamera khusus model."
                );

                return false;
            }

            if (guideCamera.targetTexture == null)
            {
                Debug.LogError(
                    "[Guide3D] GuideCamera belum " +
                    "memiliki RenderTexture."
                );

                return false;
            }

            letter = letter.Trim().ToUpperInvariant();

            if (currentLetter == letter &&
                currentModel != null)
            {
                return true;
            }

            LetterModel entry = FindModel(letter);

            if (entry == null || entry.prefab == null)
            {
                Debug.LogWarning(
                    $"[Guide3D] Prefab {letter} belum tersedia."
                );

                Clear();
                return false;
            }

            HideAll();

            modelAnchor.localRotation =
                Quaternion.identity;

            if (!spawned.TryGetValue(
                letter,
                out GameObject instance
            ) || instance == null)
            {
                instance = Instantiate(
                    entry.prefab,
                    modelAnchor
                );

                instance.name =
                    "GuideModel_" + letter;

                instance.transform.localPosition =
                    entry.localPosition;

                instance.transform.localEulerAngles =
                    entry.localEulerAngles;

                instance.transform.localScale =
                    entry.prefab.transform.localScale *
                    Mathf.Max(0.001f, entry.localScale);

                spawned[letter] = instance;
            }

            instance.SetActive(true);

            currentModel = instance;
            currentLetter = letter;

            // Gunakan layer GuideModel jika tersedia.
            int guideLayer =
                LayerMask.NameToLayer("GuideModel");

            if (guideLayer >= 0)
            {
                SetLayerRecursively(
                    instance,
                    guideLayer
                );

                guideCamera.cullingMask =
                    1 << guideLayer;
            }

            guideCamera.enabled = true;

            if (autoFrame)
            {
                FrameModel(instance);
            }

            if (captionText != null)
            {
                captionText.text =
                    "Contoh gestur " + letter;
            }

            Debug.Log(
                $"[Guide3D] Model {letter} ditampilkan."
            );

            return true;
        }

        private void FrameModel(GameObject model)
        {
            Renderer[] renderers =
                model.GetComponentsInChildren<Renderer>();

            if (renderers.Length == 0)
            {
                Debug.LogWarning(
                    "[Guide3D] Renderer model tidak ditemukan."
                );

                return;
            }

            Bounds bounds = renderers[0].bounds;

            for (int i = 1; i < renderers.Length; i++)
            {
                bounds.Encapsulate(
                    renderers[i].bounds
                );
            }

            float radius =
                Mathf.Max(
                    bounds.extents.magnitude,
                    0.001f
                );

            float aspect = Mathf.Max(
                guideCamera.aspect,
                0.01f
            );

            guideCamera.orthographic = true;

            guideCamera.orthographicSize =
                radius *
                cameraPadding /
                Mathf.Min(1f, aspect);

            float cameraDistance =
                Mathf.Max(1f, radius * 3f);

            guideCamera.transform.position =
                bounds.center -
                guideCamera.transform.forward *
                cameraDistance;

            guideCamera.nearClipPlane = 0.001f;

            guideCamera.farClipPlane =
                cameraDistance + radius * 4f + 1f;
        }

        private LetterModel FindModel(string letter)
        {
            if (models == null)
                return null;

            foreach (LetterModel model in models)
            {
                if (model == null ||
                    string.IsNullOrWhiteSpace(
                        model.letter
                    ))
                    continue;

                if (string.Equals(
                    model.letter.Trim(),
                    letter,
                    StringComparison.OrdinalIgnoreCase))
                {
                    return model;
                }
            }

            return null;
        }

        private void SetLayerRecursively(
            GameObject obj,
            int layer)
        {
            obj.layer = layer;

            foreach (Transform child in obj.transform)
            {
                SetLayerRecursively(
                    child.gameObject,
                    layer
                );
            }
        }

        private void HideAll()
        {
            foreach (var pair in spawned)
            {
                if (pair.Value != null)
                {
                    pair.Value.SetActive(false);
                }
            }
        }

        public void Clear()
        {
            HideAll();

            currentLetter = "";
            currentModel = null;

            if (captionText != null)
            {
                captionText.text = "";
            }

            if (guideCamera != null &&
                guideCamera != Camera.main)
            {
                guideCamera.enabled = false;
            }
        }
    }
}