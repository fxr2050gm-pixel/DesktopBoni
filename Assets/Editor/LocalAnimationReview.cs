using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using DesktopBoni.Character;
using DesktopBoni.Config;
using UniGLTF;
using UniVRM10;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

public static class LocalAnimationReview
{
    public static void PrepareAndValidate()
    {
        string root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        string evidence = Path.Combine(root, "Verification", "LocalAnimationReview");
        Directory.CreateDirectory(evidence);
        AnimationClip walk = PrepareWalk(root);
        var settings = new PreferencesStore(Path.Combine(root, "UserData", "settings.json")).Load(out _);
        string modelPath = LocalModelPath.Resolve(settings.ModelPath, root);
        string[] posePaths = Directory.GetFiles("Assets/LocalOnly/Mainichi7796372", "*.anim").OrderBy(path => path, StringComparer.Ordinal).ToArray();
        var clips = new[] { walk }.Concat(posePaths.Select(path =>
        {
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            return AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
        })).ToArray();
        var report = new Report { model = Path.GetFileName(modelPath), clips = new ClipInfo[clips.Length] };
        for (int index = 0; index < clips.Length; index++) { report.clips[index] = Inspect(clips[index]); }

        Vrm10Instance model = null;
        AnimatorController controller = null;
        try
        {
            model = Vrm10.LoadPathAsync(modelPath, canLoadVrm0X: true, controlRigGenerationOption: ControlRigGenerationOption.None,
                showMeshes: false, awaitCaller: new ImmediateCaller()).GetAwaiter().GetResult();
            Animator animator = model.GetComponent<Animator>();
            if (animator.avatar == null || !animator.avatar.isValid || !animator.avatar.isHuman) { throw new InvalidDataException("Avatar Humanoid inválido."); }
            controller = new AnimatorController();
            controller.AddLayer("Review");
            AnimatorState state = controller.layers[0].stateMachine.AddState("Clip");
            controller.layers[0].stateMachine.defaultState = state;
            for (int index = 0; index < clips.Length; index++)
            {
                state.motion = clips[index];
                animator.runtimeAnimatorController = controller;
                animator.applyRootMotion = false;
                animator.Rebind();
                Measure(animator, ref report.clips[index]);
                animator.runtimeAnimatorController = null;
            }
        }
        finally
        {
            if (model != null) { UnityEngine.Object.DestroyImmediate(model.gameObject); }
            if (controller != null)
            {
                foreach (var layer in controller.layers)
                {
                    foreach (var child in layer.stateMachine.states) { UnityEngine.Object.DestroyImmediate(child.state); }
                    UnityEngine.Object.DestroyImmediate(layer.stateMachine);
                }
                UnityEngine.Object.DestroyImmediate(controller);
            }
        }
        string bundleHash;
        using (var sha = SHA256.Create())
        using (var input = File.OpenRead(Path.Combine(root, "X Bot@Walking.fbx")))
        { bundleHash = BitConverter.ToString(sha.ComputeHash(input)).Replace("-", "").ToLowerInvariant(); }
        string bundleName = "mixamo-walking-" + bundleHash.Substring(0, 12);
        report.walkBundle = Path.Combine(root, "UserData", "Animations", bundleName + ".bonianim");
        AnimationBundleExporter.Export(AssetDatabase.GetAssetPath(walk), report.walkBundle);
        report.walkId = "bundle:" + bundleName + ":assets/localonly/animationimports/" + bundleName + "/clip000.anim";
        File.WriteAllText(Path.Combine(evidence, "review.json"), JsonUtility.ToJson(report, true));
        Debug.Log($"Revisión local completada: {clips.Length} clips sobre {report.model}; caminata exportada, preferencias sin modificar.");
    }

    private static AnimationClip PrepareWalk(string root)
    {
        const string folder = "Assets/LocalOnly/MixamoWalking";
        Directory.CreateDirectory(folder);
        string path = folder + "/X Bot@Walking.fbx";
        File.Copy(Path.Combine(root, "X Bot@Walking.fbx"), path, true);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
        var importer = AssetImporter.GetAtPath(path) as ModelImporter;
        if (importer == null) { throw new InvalidDataException("No se pudo importar el FBX."); }
        importer.animationType = ModelImporterAnimationType.Human;
        importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
        importer.importAnimation = true;
        importer.importCameras = false;
        importer.importLights = false;
        importer.materialImportMode = ModelImporterMaterialImportMode.None;
        importer.animationCompression = ModelImporterAnimationCompression.Optimal;
        var takes = importer.defaultClipAnimations;
        if (takes.Length != 1) { throw new InvalidDataException("Se esperaba una sola toma de caminata."); }
        foreach (var take in takes)
        {
            take.name = "Mixamo_Walking";
            take.loopTime = true;
            take.loopPose = true;
            take.lockRootRotation = true;
            take.lockRootHeightY = true;
            // Keep locomotion in the root track, which Boni discards in favor of desktop movement.
            take.lockRootPositionXZ = false;
            take.keepOriginalOrientation = true;
        }
        importer.clipAnimations = takes;
        importer.SaveAndReimport();
        var imported = AssetDatabase.LoadAllAssetsAtPath(path);
        var avatar = imported.OfType<Avatar>().SingleOrDefault();
        if (avatar == null || !avatar.isValid || !avatar.isHuman) { throw new InvalidDataException("Mixamo necesita revisar su Avatar Humanoid."); }
        var source = imported.OfType<AnimationClip>().Single(clip => clip.name == "Mixamo_Walking");
        var copy = UnityEngine.Object.Instantiate(source);
        copy.name = "Caminar · Mixamo (Walking)";
        string clipPath = folder + "/Walking.anim";
        var existing = AssetDatabase.LoadAssetAtPath<AnimationClip>(clipPath);
        if (existing == null) { AssetDatabase.CreateAsset(copy, clipPath); }
        else { EditorUtility.CopySerialized(copy, existing); UnityEngine.Object.DestroyImmediate(copy); EditorUtility.SetDirty(existing); }
        AssetDatabase.SaveAssets();
        return AssetDatabase.LoadAssetAtPath<AnimationClip>(clipPath);
    }

    private static ClipInfo Inspect(AnimationClip clip)
    {
        if (clip == null || !clip.humanMotion || clip.legacy) { throw new InvalidDataException("Clip Humanoid inválido."); }
        var bindings = AnimationUtility.GetCurveBindings(clip);
        var info = new ClipInfo
        {
            name = clip.name, seconds = clip.length, sourceFps = clip.frameRate, humanoid = clip.humanMotion,
            loop = AnimationUtility.GetAnimationClipSettings(clip).loopTime, curves = bindings.Length,
            events = AnimationUtility.GetAnimationEvents(clip).Length,
            foreignBindings = bindings.Count(binding => binding.type != typeof(Animator))
        };
        foreach (var binding in bindings)
        {
            var curve = AnimationUtility.GetEditorCurve(clip, binding);
            if (curve == null || curve.length == 0) { continue; }
            float range = curve.keys.Max(key => key.value) - curve.keys.Min(key => key.value);
            info.maxCurveRange = Mathf.Max(info.maxCurveRange, range);
            if (range > 0.00001f) { info.movingCurves++; }
            info.maximumKeys = Mathf.Max(info.maximumKeys, curve.length);
        }
        if (info.events != 0 || info.foreignBindings != 0) { throw new InvalidDataException("El clip contiene eventos o curvas ajenas al Animator."); }
        return info;
    }

    private static void Measure(Animator animator, ref ClipInfo info)
    {
        HumanBodyBones[] bones = { HumanBodyBones.Hips, HumanBodyBones.Head, HumanBodyBones.LeftHand, HumanBodyBones.RightHand,
            HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot, HumanBodyBones.LeftLowerLeg, HumanBodyBones.RightLowerLeg };
        Transform[] transforms = bones.Select(animator.GetBoneTransform).ToArray();
        Vector3[] first = new Vector3[transforms.Length];
        Quaternion[] firstRotations = new Quaternion[transforms.Length];
        Vector3 original = animator.transform.position;
        for (int sample = 0; sample <= 48; sample++)
        {
            animator.Play("Review.Clip", 0, sample / 24f);
            animator.Update(0);
            if (!animator.GetCurrentAnimatorStateInfo(0).IsName("Review.Clip")) { throw new InvalidOperationException("El Animator no reproduce el clip."); }
            for (int bone = 0; bone < transforms.Length; bone++)
            {
                Vector3 position = animator.transform.InverseTransformPoint(transforms[bone].position);
                if (!float.IsFinite(position.x) || !float.IsFinite(position.y) || !float.IsFinite(position.z)) { throw new InvalidDataException("Pose no finita."); }
                if (sample == 0) { first[bone] = position; firstRotations[bone] = transforms[bone].localRotation; }
                info.maxBoneTravel = Mathf.Max(info.maxBoneTravel, Vector3.Distance(first[bone], position));
                info.maxBoneRotation = Mathf.Max(info.maxBoneRotation, Quaternion.Angle(firstRotations[bone], transforms[bone].localRotation));
                if (bone == 0) { info.maxHipHorizontalTravel = Mathf.Max(info.maxHipHorizontalTravel, Vector2.Distance(new Vector2(first[bone].x, first[bone].z), new Vector2(position.x, position.z))); }
            }
            info.maxRootDrift = Mathf.Max(info.maxRootDrift, Vector3.Distance(original, animator.transform.position));
            if (sample == 24)
            {
                for (int bone = 0; bone < transforms.Length; bone++)
                { info.loopSeam = Mathf.Max(info.loopSeam, Vector3.Distance(first[bone], animator.transform.InverseTransformPoint(transforms[bone].position))); }
            }
        }
        info.samples = 49;
        if (info.maxRootDrift > 0.001f) { throw new InvalidDataException("La animación desplazó la raíz."); }
    }

    [Serializable] private struct Report { public string model, walkBundle, walkId; public ClipInfo[] clips; }
    [Serializable] private struct ClipInfo
    {
        public string name;
        public float seconds, sourceFps, maxCurveRange, maxRootDrift, maxBoneTravel, maxBoneRotation, maxHipHorizontalTravel, loopSeam;
        public bool humanoid, loop;
        public int curves, movingCurves, maximumKeys, events, foreignBindings, samples;
    }
}
