using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Alat bantu 1-klik untuk memasang semua klip suara Issue #19
/// (26 huruf A-Z serta gestur & kata demo: MANTAP, KURANG MANTAP, OK, HALO, SELAMAT PAGI, AKU, KAMU, SAYA)
/// ke FeedbackController.
/// </summary>
public static class Issue19SetupTools
{
    const string HurufTable = "ABCDEFGHIKLMNOPQRSTUVWXYZ";
    const string HurufDir = "Assets/Audio/Huruf";
    const string GesturDir = "Assets/Audio/Gestur";

    static readonly (string label, string file)[] ExtraAudioEntries =
    {
        ("MANTAP", "MANTAP.wav"),
        ("KURANG MANTAP", "KURANG_MANTAP.wav"),
        ("OK", "OK.wav"),
        ("HALO", "HALO.wav"),
        ("SELAMAT PAGI", "SELAMAT_PAGI.wav"),
        ("AKU", "AKU.wav"),
        ("KAMU", "KAMU.wav"),
        ("SAYA", "SAYA.wav"),
    };

    [MenuItem("Tools/Issue 19/Pasang Audio Lengkap ke FeedbackController")]
    public static void SetupFeedbackAudio()
    {
        var fc = Object.FindObjectOfType<FeedbackController>();
        if (fc == null)
        {
            Debug.LogWarning("[Issue 19] Komponen FeedbackController tidak ditemukan di scene aktif.");
            return;
        }

        Undo.RecordObject(fc, "Pasang Audio Lengkap Issue 19");

        if (fc.letterClips == null || fc.letterClips.Length != HurufTable.Length)
            fc.letterClips = new AudioClip[HurufTable.Length];

        for (int i = 0; i < HurufTable.Length; i++)
        {
            char c = HurufTable[i];
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>($"{HurufDir}/{c}.wav");
            if (clip != null) fc.letterClips[i] = clip;
        }

        var jClip = AssetDatabase.LoadAssetAtPath<AudioClip>($"{HurufDir}/J.wav");
        if (jClip != null) fc.jClip = jClip;

        var extras = new List<FeedbackController.ExtraAudioClip>();
        foreach (var (label, file) in ExtraAudioEntries)
        {
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>($"{GesturDir}/{file}");
            if (clip != null)
            {
                extras.Add(new FeedbackController.ExtraAudioClip { label = label, clip = clip });
            }
        }
        fc.extraClips = extras.ToArray();

        var audioSource = fc.GetComponent<AudioSource>();
        if (audioSource != null)
        {
            Undo.RecordObject(audioSource, "Atur AudioSource FeedbackController");
            audioSource.playOnAwake = false;
            audioSource.loop = false;
            audioSource.spatialBlend = 0f;
            fc.source = audioSource;
            EditorUtility.SetDirty(audioSource);
        }

        var signApp = fc.GetComponent<SignAppController>();
        if (signApp != null)
        {
            Undo.RecordObject(signApp, "Hubungkan FeedbackController di SignAppController");
            signApp.feedback = fc;
            EditorUtility.SetDirty(signApp);
        }

        EditorUtility.SetDirty(fc);
        EditorSceneManager.MarkSceneDirty(fc.gameObject.scene);
        Debug.Log($"[Issue 19] 26 klip huruf (A-Z) + {extras.Count} klip gestur/kalimat berhasil dipasang ke FeedbackController. Simpan scene dengan Ctrl+S.");
    }
}
