using UnityEngine;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using System.Linq;
using System.IO;

public static class FixBisindoAnimation
{
    [MenuItem("Tools/BISINDO/Fix Animation")]
    public static void FixAnimation()
    {
        if (Application.isPlaying)
        {
            Debug.LogWarning("Hentikan Play Mode terlebih dahulu!");
            return;
        }

        foreach (string nama in new[] { "NAMA", "PERKENALKAN" })
        {
            GameObject target = GameObject.Find(nama);

            if (target == null)
            {
                Debug.LogWarning(nama + " tidak ditemukan.");
                continue;
            }

            string fbxPath = "Assets/Object/" + nama + ".fbx";

            AnimationClip sourceClip =
                AssetDatabase.LoadAllAssetsAtPath(fbxPath)
                .OfType<AnimationClip>()
                .FirstOrDefault(c => c.name == "Scene");

            if (sourceClip == null)
            {
                Debug.LogError("Animasi tidak ditemukan: " + fbxPath);
                continue;
            }

            string folder = "Assets/Scenes/animasi";

            Directory.CreateDirectory(folder);
            AssetDatabase.Refresh();

            // Membuat klip yang dapat diedit.
            AnimationClip clip = Object.Instantiate(sourceClip);
            clip.name = nama + "_FIX";

            var settings =
                AnimationUtility.GetAnimationClipSettings(clip);

            settings.loopTime = true;

            AnimationUtility.SetAnimationClipSettings(
                clip, settings
            );

            string animPath = AssetDatabase.GenerateUniqueAssetPath(
                folder + "/" + nama + "_FIX.anim"
            );

            AssetDatabase.CreateAsset(clip, animPath);

            // Membuat controller baru.
            string controllerPath =
                AssetDatabase.GenerateUniqueAssetPath(
                    folder + "/" + nama + "_FIX.controller"
                );

            AnimatorController controller =
                AnimatorController.CreateAnimatorControllerAtPath(
                    controllerPath
                );

            AnimatorStateMachine machine =
                controller.layers[0].stateMachine;

            AnimatorState state =
                machine.AddState("Demonstrasi");

            state.motion = clip;
            state.speed = 1f;

            machine.defaultState = state;

            Animator animator = target.GetComponent<Animator>();

            if (animator == null)
                animator = Undo.AddComponent<Animator>(target);

            Undo.RecordObject(animator, "Fix BISINDO Animation");

            animator.enabled = true;
            animator.runtimeAnimatorController = controller;
            animator.applyRootMotion = false;
            animator.cullingMode =
                AnimatorCullingMode.AlwaysAnimate;

            EditorUtility.SetDirty(animator);

            PrefabUtility.RecordPrefabInstancePropertyModifications(
                animator
            );

            EditorSceneManager.MarkSceneDirty(target.scene);

            Debug.Log(
                nama + " berhasil dipasang! Durasi: " +
                clip.length + " detik."
            );
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
    }
}