using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using DesktopBoni.Character;
using DesktopBoni.Core;
using UniGLTF;
using UniVRM10;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class NigredouWaveSetup
{
    private const string Folder = "Assets/LocalOnly/Nigredou6101861";
    public const string BodyClip = Folder + "/Wave.anim";

    public static void Prepare()
    {
        const string root = "DownloadANI/小ジャンプ後手を振るモーション.zip";
        const string original = Folder + "/Original.anim";
        Directory.CreateDirectory(Folder);
        using (var archive = ZipFile.OpenRead(root))
        {
            var entry = archive.Entries.Single(item => Path.GetExtension(item.Name) == ".anim");
            if (entry.Length <= 0 || entry.Length > 32 * 1024 * 1024)
            { throw new InvalidDataException("Tamaño inesperado del clip de Nigredou."); }
            entry.ExtractToFile(original, true);
        }
        AssetDatabase.ImportAsset(original, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
        var source = AssetDatabase.LoadAssetAtPath<AnimationClip>(original);
        if (source == null || !source.humanMotion || source.legacy ||
            AnimationUtility.GetAnimationEvents(source).Length != 0 ||
            AnimationUtility.GetObjectReferenceCurveBindings(source).Length != 0)
        { throw new InvalidDataException("El saludo no es un clip Humanoid compatible."); }

        var copy = UnityEngine.Object.Instantiate(source);
        copy.name = CharacterAnimationController.NigredouWaveClipName;
        int faceCurves = 0;
        foreach (var binding in AnimationUtility.GetCurveBindings(copy))
        {
            if (binding.type == typeof(Animator) && binding.path.Length == 0) { continue; }
            if (binding.type != typeof(SkinnedMeshRenderer) || !binding.propertyName.StartsWith("blendShape.", StringComparison.Ordinal))
            { throw new InvalidDataException("Curva inesperada en el saludo: " + binding.propertyName); }
            AnimationUtility.SetEditorCurve(copy, binding, null);
            faceCurves++;
        }
        var settings = AnimationUtility.GetAnimationClipSettings(copy);
        settings.loopTime = false;
        settings.loopBlend = false;
        AnimationUtility.SetAnimationClipSettings(copy, settings);
        var saved = AssetDatabase.LoadAssetAtPath<AnimationClip>(BodyClip);
        if (saved == null) { AssetDatabase.CreateAsset(copy, BodyClip); saved = copy; }
        else
        {
            EditorUtility.CopySerialized(copy, saved);
            UnityEngine.Object.DestroyImmediate(copy);
            EditorUtility.SetDirty(saved);
        }
        AssetDatabase.SaveAssets();
        Debug.Log($"Nigredou: Humanoid, {saved.length:F2} s, {faceCurves} curvas faciales de Manuka retiradas.");
        Preview(saved, CompanionActivity.Wave, "Verification/NigredouWave");
        AnimationBundleExporter.Export(BodyClip, Path.GetFullPath("UserData/Animations/nigredou-wave-6101861.bonianim"));
    }

    internal static void Preview(AnimationClip clip, CompanionActivity activity, string evidence)
    {
        // This temporary scene is never saved. Use the same avatar and animation controller as the player.
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var model = Vrm10.LoadPathAsync(Path.GetFullPath("jufufu.vrm"), canLoadVrm0X: true,
            controlRigGenerationOption: ControlRigGenerationOption.None, showMeshes: true,
            awaitCaller: new ImmediateCaller()).GetAwaiter().GetResult();
        var owner = new GameObject("Local activity preview");
        model.transform.SetParent(owner.transform, false);
        var animation = owner.AddComponent<CharacterAnimationController>();
        var serialized = new SerializedObject(animation);
        serialized.FindProperty("controller").objectReferenceValue =
            AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(AnimationSetup.ControllerPath);
        serialized.FindProperty("profile").objectReferenceValue =
            AssetDatabase.LoadAssetAtPath<CharacterAnimationProfile>(AnimationSetup.ProfilePath);
        var slots = serialized.FindProperty("slotClips");
        slots.arraySize = 6;
        for (int index = 0; index < slots.arraySize; index++)
        {
            slots.GetArrayElementAtIndex(index).objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/Animations/Slots/" + AnimationSettingsView.SlotStates[index] + ".anim");
        }
        serialized.ApplyModifiedPropertiesWithoutUndo();
        var animator = model.GetComponent<Animator>();
        animation.Initialize(animator);
        var idle = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/LocalOnly/Momoseya8758810/Idle.anim");
        if (idle != null) { animation.Assign(AnimationSlot.Idle, idle); }
        animation.ConfigureBodyActivities(null, null, null, waveClip: activity == CompanionActivity.Wave ? clip : null,
            floorRestClip: activity == CompanionActivity.FloorRest ? clip : null);
        animator.Update(0.1f);
        animation.ApplyFacing();
        var hips = animator.GetBoneTransform(HumanBodyBones.Hips);
        var leftHand = animator.GetBoneTransform(HumanBodyBones.LeftHand);
        var rightHand = animator.GetBoneTransform(HumanBodyBones.RightHand);
        var forward = Vector3.ProjectOnPlane(hips.forward, Vector3.up).normalized;
        var renderers = model.GetComponentsInChildren<SkinnedMeshRenderer>();
        var bounds = renderers.Select(renderer => renderer.bounds)
            .Aggregate((combined, next) => { combined.Encapsulate(next); return combined; });
        var camera = new GameObject("Preview camera").AddComponent<Camera>();
        camera.orthographic = true;
        camera.orthographicSize = bounds.size.y * 0.67f;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(0.12f, 0.13f, 0.17f);
        Vector3 center = bounds.center + Vector3.up * bounds.size.y * 0.06f;
        camera.transform.position = center + forward * 3;
        camera.transform.LookAt(center);
        var light = new GameObject("Preview light").AddComponent<Light>();
        light.type = LightType.Directional;
        light.transform.rotation = camera.transform.rotation;
        var target = new RenderTexture(320, 460, 24);
        var previous = RenderTexture.active;
        var image = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
        Directory.CreateDirectory(evidence);
        try
        {
            camera.targetTexture = target;
            if (!animation.PlayBodyActivity(activity))
            { throw new InvalidOperationException("No se pudo iniciar la actividad en Ju Fufu."); }
            Vector3 root = model.transform.position;
            int frameCount = Mathf.CeilToInt(clip.length * 30);
            float minHip = float.PositiveInfinity, maxHip = float.NegativeInfinity, maxHandAboveHip = 0;
            for (int frame = 0; frame < frameCount; frame++)
            {
                animator.Update(1f / 30f);
                animation.ApplyFacing();
                if (Vector3.Distance(root, model.transform.position) > 0.001f ||
                    Vector3.Dot(forward, Vector3.ProjectOnPlane(hips.forward, Vector3.up).normalized) < 0.5f)
                { throw new InvalidDataException("La actividad desplaza la raíz o gira al personaje de espaldas."); }
                minHip = Mathf.Min(minHip, hips.position.y);
                maxHip = Mathf.Max(maxHip, hips.position.y);
                maxHandAboveHip = Mathf.Max(maxHandAboveHip, Mathf.Max(leftHand.position.y, rightHand.position.y) - hips.position.y);
                if (frame % 30 != 29 && frame != 89 && frame != 99 && frame != 110 && frame != 140) { continue; }
                // Bake the current pose because batch camera renders can reuse same-frame GPU skinning.
                float lowest = RenderPose(camera, renderers);
                if (activity == CompanionActivity.FloorRest)
                { Debug.Log($"Suelo {frame + 1:D3}: malla Y={lowest:F3}, referencia Y={bounds.min.y:F3}."); }
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                image.Apply();
                File.WriteAllBytes(Path.Combine(evidence, $"frame-{frame + 1:D3}.png"), image.EncodeToPNG());
            }
            Debug.Log($"{activity} en Ju Fufu: {frameCount} muestras, pelvis Y={minHip:F3}..{maxHip:F3} m, manos hasta {maxHandAboveHip:F3} m sobre pelvis, raíz fija.");
        }
        finally
        {
            camera.targetTexture = null;
            RenderTexture.active = previous;
            UnityEngine.Object.DestroyImmediate(image);
            UnityEngine.Object.DestroyImmediate(target);
            UnityEngine.Object.DestroyImmediate(camera.gameObject);
            UnityEngine.Object.DestroyImmediate(light.gameObject);
            UnityEngine.Object.DestroyImmediate(owner);
        }
    }

    private static float RenderPose(Camera camera, SkinnedMeshRenderer[] renderers)
    {
        var objects = new GameObject[renderers.Length];
        var meshes = new Mesh[renderers.Length];
        float lowest = float.PositiveInfinity;
        try
        {
            for (int index = 0; index < renderers.Length; index++)
            {
                var renderer = renderers[index];
                meshes[index] = new Mesh();
                renderer.BakeMesh(meshes[index]);
                var view = objects[index] = new GameObject("Baked pose");
                view.transform.SetParent(renderer.transform, false);
                view.AddComponent<MeshFilter>().sharedMesh = meshes[index];
                var viewRenderer = view.AddComponent<MeshRenderer>();
                viewRenderer.sharedMaterials = renderer.sharedMaterials;
                lowest = Mathf.Min(lowest, viewRenderer.bounds.min.y);
                renderer.enabled = false;
            }
            camera.Render();
            return lowest;
        }
        finally
        {
            for (int index = 0; index < renderers.Length; index++)
            {
                UnityEngine.Object.DestroyImmediate(objects[index]);
                UnityEngine.Object.DestroyImmediate(meshes[index]);
                renderers[index].enabled = true;
            }
        }
    }
}
