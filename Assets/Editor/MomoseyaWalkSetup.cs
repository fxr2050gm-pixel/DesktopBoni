using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using DesktopBoni.Character;
using DesktopBoni.Config;
using DesktopBoni.Core;
using UniGLTF;
using UniVRM10;
using UnityEditor;
using UnityEngine;

public static class MomoseyaWalkSetup
{
    public static void Prepare()
    {
        string root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        string evidence = Path.Combine(root, "Verification", "Momoseya8758810");
        AnimationClip clip = PrepareClip(evidence, "MomoseyaForward", "Walking", "Caminar · Momoseya", out int removed);
        var preferences = new PreferencesStore(Path.Combine(root, "UserData", "settings.json")).Load(out _);
        var report = Validate(clip, LocalModelPath.Resolve(preferences.ModelPath, root));
        report.removedFaceCurves = removed;
        Export(root, clip, "walk", "validation.json", report);
    }

    public static void PrepareIdleAndFall()
    {
        string root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        string evidence = Path.Combine(root, "Verification", "Momoseya8758810");
        AnimationClip idle = PrepareClip(evidence, "MomoseyaIdle", "Idle", "Reposo · Momoseya", out int idleRemoved);
        AnimationClip fall = PrepareClip(evidence, "MomoseyaFall", "Fall", "Caer · Momoseya", out int fallRemoved);
        var preferences = new PreferencesStore(Path.Combine(root, "UserData", "settings.json")).Load(out _);
        string modelPath = LocalModelPath.Resolve(preferences.ModelPath, root);
        var idleReport = Validate(idle, modelPath, AnimationSlot.Idle, idle, fall);
        var fallReport = Validate(fall, modelPath, AnimationSlot.Fall, idle, fall);
        idleReport.removedFaceCurves = idleRemoved;
        fallReport.removedFaceCurves = fallRemoved;
        Export(root, idle, "idle", "idle-validation.json", idleReport);
        Export(root, fall, "fall", "fall-validation.json", fallReport);
    }

    public static void PrepareDirections()
    {
        string root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        string evidence = Path.Combine(root, "Verification", "Momoseya8758810");
        AnimationClip backward = PrepareClip(evidence, "MomoseyaBackward", "Backward", "Retroceder · Momoseya", out int backwardRemoved);
        AnimationClip side = PrepareClip(evidence, "MomoseyaSide", "Side", "Pasos laterales · Momoseya", out int sideRemoved);
        var preferences = new PreferencesStore(Path.Combine(root, "UserData", "settings.json")).Load(out _);
        string modelPath = LocalModelPath.Resolve(preferences.ModelPath, root);
        var idle = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/LocalOnly/Momoseya8758810/Idle.anim");
        var fall = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/LocalOnly/Momoseya8758810/Fall.anim");
        var backwardReport = Validate(backward, modelPath, AnimationSlot.WalkBackward, idle, fall);
        var sideReport = Validate(side, modelPath, AnimationSlot.WalkSide, idle, fall);
        backwardReport.removedFaceCurves = backwardRemoved;
        sideReport.removedFaceCurves = sideRemoved;
        Export(root, backward, "backward", "backward-validation.json", backwardReport);
        Export(root, side, "side", "side-validation.json", sideReport);
    }

    private static AnimationClip PrepareClip(string evidence, string sourceName, string assetName, string label, out int removed)
    {
        const string folder = "Assets/LocalOnly/Momoseya8758810";
        Directory.CreateDirectory(folder);
        string sourcePath = folder + "/Original" + assetName + ".anim";
        File.Copy(Path.Combine(evidence, sourceName + ".anim"), sourcePath, true);
        AssetDatabase.ImportAsset(sourcePath, ImportAssetOptions.ForceSynchronousImport);
        var source = AssetDatabase.LoadAssetAtPath<AnimationClip>(sourcePath);
        if (source == null || !source.humanMotion || source.legacy) { throw new InvalidDataException("El clip no es Humanoid."); }
        var copy = UnityEngine.Object.Instantiate(source);
        copy.name = label;
        removed = 0;
        foreach (var binding in AnimationUtility.GetCurveBindings(copy))
        {
            if (binding.type == typeof(Animator)) { continue; }
            if (binding.type != typeof(SkinnedMeshRenderer) || !binding.propertyName.StartsWith("blendShape.", StringComparison.Ordinal))
            { throw new InvalidDataException("El clip contiene curvas no previstas: " + binding.propertyName); }
            AnimationUtility.SetEditorCurve(copy, binding, null);
            removed++;
        }
        if (AnimationUtility.GetAnimationEvents(copy).Length != 0 || AnimationUtility.GetObjectReferenceCurveBindings(copy).Length != 0)
        { throw new InvalidDataException("El clip contiene eventos o dependencias adicionales."); }
        var clipSettings = AnimationUtility.GetAnimationClipSettings(copy);
        clipSettings.loopTime = true;
        clipSettings.loopBlend = true;
        AnimationUtility.SetAnimationClipSettings(copy, clipSettings);
        RotateHumanoid180(copy);
        string clipPath = folder + "/" + assetName + ".anim";
        var existing = AssetDatabase.LoadAssetAtPath<AnimationClip>(clipPath);
        if (existing == null) { AssetDatabase.CreateAsset(copy, clipPath); }
        else { EditorUtility.CopySerialized(copy, existing); UnityEngine.Object.DestroyImmediate(copy); EditorUtility.SetDirty(existing); }
        var namedClip = AssetDatabase.LoadAssetAtPath<AnimationClip>(clipPath);
        namedClip.name = label;
        EditorUtility.SetDirty(namedClip);
        AssetDatabase.SaveAssets();
        AssetDatabase.ImportAsset(clipPath, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
        return AssetDatabase.LoadAssetAtPath<AnimationClip>(clipPath);
    }

    private static void Export(string root, AnimationClip clip, string action, string reportName, Report report)
    {
        report.clipSeconds = clip.length;
        report.bodyCurves = AnimationUtility.GetCurveBindings(clip).Length;
        string hash;
        using (var sha = SHA256.Create())
        using (var stream = File.OpenRead(Path.Combine(root, "DownloadANI", "MMS_MomoseyaLocomotion.zip")))
        { hash = BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant(); }
        string bundleName = "momoseya-" + action + "-" + hash.Substring(0, 12);
        report.bundle = Path.Combine(root, "UserData", "Animations", bundleName + ".bonianim");
        AnimationBundleExporter.Export(AssetDatabase.GetAssetPath(clip), report.bundle);
        report.id = "bundle:" + bundleName + ":assets/localonly/animationimports/" + bundleName + "/clip000.anim";
        File.WriteAllText(Path.Combine(root, "Verification", "Momoseya8758810", reportName), JsonUtility.ToJson(report, true));
        Debug.Log($"Momoseya: {action} validado sobre {report.model}, {report.removedFaceCurves} curvas faciales retiradas, giro={report.flip180}, deriva={report.maxRootDrift}.");
    }

    private static Report Validate(AnimationClip clip, string modelPath, AnimationSlot slot = AnimationSlot.Walk,
        AnimationClip idleOverride = null, AnimationClip fallOverride = null)
    {
        Vrm10Instance model = null;
        GameObject owner = null;
        try
        {
            model = Vrm10.LoadPathAsync(modelPath, canLoadVrm0X: true, controlRigGenerationOption: ControlRigGenerationOption.None,
                showMeshes: false, awaitCaller: new ImmediateCaller()).GetAwaiter().GetResult();
            var animator = model.GetComponent<Animator>();
            if (animator.avatar == null || !animator.avatar.isValid || !animator.avatar.isHuman) { throw new InvalidDataException("Avatar Humanoid inválido."); }
            owner = new GameObject("Momoseya walk validation");
            var animation = owner.AddComponent<CharacterAnimationController>();
            var serialized = new SerializedObject(animation);
            serialized.FindProperty("controller").objectReferenceValue = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(AnimationSetup.ControllerPath);
            serialized.FindProperty("profile").objectReferenceValue = AssetDatabase.LoadAssetAtPath<CharacterAnimationProfile>(AnimationSetup.ProfilePath);
            var slots = serialized.FindProperty("slotClips"); slots.arraySize = 6;
            for (int index = 0; index < 6; index++)
            { slots.GetArrayElementAtIndex(index).objectReferenceValue = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/Animations/Slots/" + AnimationSettingsView.SlotStates[index] + ".anim"); }
            serialized.ApplyModifiedPropertiesWithoutUndo();
            animation.Initialize(animator);
            animation.SetState(CharacterState.Idle);
            Transform head = animator.GetBoneTransform(HumanBodyBones.Head);
            Transform hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            Transform foot = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
            animator.Play("Base Layer.Idle", 0, 0); animator.Update(0.01f); animation.ApplyFacing();
            Vector3 originalFacing = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized;
            if (idleOverride != null) { animation.Assign(AnimationSlot.Idle, idleOverride); }
            if (fallOverride != null) { animation.Assign(AnimationSlot.Fall, fallOverride); }
            var walking = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/LocalOnly/Momoseya8758810/Walking.anim");
            if (walking != null) { animation.Assign(AnimationSlot.Walk, walking); }
            animation.Assign(slot, clip);
            animation.ConfigureWalkVariants(true, true);
            if (slot == AnimationSlot.WalkBackward) { animation.ConfigureWalk(WalkStyle.Backward, 1); }
            if (slot == AnimationSlot.WalkSide) { animation.ConfigureWalk(WalkStyle.Side, 1); }
            string stateName = AnimationSettingsView.SlotStates[(int)slot];
            CharacterState state = (CharacterState)Enum.Parse(typeof(CharacterState), stateName);
            animation.SetState(state);
            animator.Play("Base Layer." + stateName, 0, 0); animator.Update(0.01f); animation.ApplyFacing();
            bool flip = Vector3.Dot(originalFacing, Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized) < 0;
            animation.SetFlipped(slot, flip);
            animation.ApplyFacing();
            var report = new Report { model = Path.GetFileName(modelPath), flip180 = flip, samples = 49 };
            Vector3 originalRoot = model.transform.position, firstHip = Vector3.zero, firstFoot = Vector3.zero;
            for (int sample = 0; sample < report.samples; sample++)
            {
                animator.Play("Base Layer." + stateName, 0, sample / 24f);
                animator.Update(0);
                animation.ApplyFacing();
                Vector3 hipPosition = animator.transform.InverseTransformPoint(hips.position);
                Vector3 footPosition = animator.transform.InverseTransformPoint(foot.position);
                if (!float.IsFinite(footPosition.x) || !float.IsFinite(footPosition.y) || !float.IsFinite(footPosition.z)) { throw new InvalidDataException("Pose no finita."); }
                if (sample == 0) { firstHip = hipPosition; firstFoot = footPosition; }
                report.maxRootDrift = Mathf.Max(report.maxRootDrift, Vector3.Distance(originalRoot, model.transform.position));
                report.maxHipTravel = Mathf.Max(report.maxHipTravel, Vector3.Distance(firstHip, hipPosition));
                report.maxFootTravel = Mathf.Max(report.maxFootTravel, Vector3.Distance(firstFoot, footPosition));
                if (sample == 24) { report.footLoopSeam = Vector3.Distance(firstFoot, footPosition); }
            }
            if (report.maxRootDrift > 0.001f || report.maxHipTravel > 0.3f || slot == AnimationSlot.Walk && report.maxFootTravel < 0.05f)
            { throw new InvalidDataException("Revisá el desplazamiento o la reproducción del clip."); }
            CharacterState[] transitions = slot == AnimationSlot.Idle ? new[] { CharacterState.Walk, CharacterState.Idle, CharacterState.Drag, CharacterState.Fall, CharacterState.Idle }
                : new[] { CharacterState.Idle, CharacterState.Walk, CharacterState.Idle };
            foreach (var next in transitions)
            {
                animation.SetState(next);
                for (int frame = 0; frame < 30; frame++)
                {
                    animator.Update(0.01f); animation.ApplyFacing();
                    float dot = Vector3.Dot(originalFacing, Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized);
                    if (dot < 0.25f) { throw new InvalidDataException("La transición gira de espaldas: " + stateName + " → " + next); }
                }
                if (!animator.GetCurrentAnimatorStateInfo(0).IsName("Base Layer." + next))
                { throw new InvalidDataException("No se completó la transición a " + next); }
            }
            return report;
        }
        finally
        {
            if (model != null) { UnityEngine.Object.DestroyImmediate(model.gameObject); }
            if (owner != null) { UnityEngine.Object.DestroyImmediate(owner); }
        }
    }

    private static void RotateHumanoid180(AnimationClip clip)
    {
        // Normalize this source's +Z facing to the -Z convention of the base animations.
        // Left multiplication by a 180 degree Y quaternion maps (x,y,z,w) to (z,w,-x,-y).
        string[] properties = { "RootQ.x", "RootQ.y", "RootQ.z", "RootQ.w", "RootT.x", "RootT.z" };
        int[] sourceIndex = { 2, 3, 0, 1, 4, 5 };
        float[] signs = { 1, 1, -1, -1, -1, -1 };
        var bindings = properties.Select(property => EditorCurveBinding.FloatCurve("", typeof(Animator), property)).ToArray();
        var curves = bindings.Select(binding => AnimationUtility.GetEditorCurve(clip, binding)).ToArray();
        for (int index = 0; index < properties.Length; index++)
        {
            AnimationCurve source = curves[sourceIndex[index]];
            if (source == null) { throw new InvalidDataException("Falta una curva de orientación Humanoid."); }
            Keyframe[] keys = source.keys;
            for (int key = 0; key < keys.Length; key++)
            {
                keys[key].value *= signs[index];
                keys[key].inTangent *= signs[index];
                keys[key].outTangent *= signs[index];
            }
            var result = new AnimationCurve(keys) { preWrapMode = source.preWrapMode, postWrapMode = source.postWrapMode };
            AnimationUtility.SetEditorCurve(clip, bindings[index], result);
        }
    }

    [Serializable] private struct Report
    {
        public string model, bundle, id;
        public bool flip180;
        public int removedFaceCurves, bodyCurves, samples;
        public float clipSeconds, maxRootDrift, maxHipTravel, maxFootTravel, footLoopSeam;
    }
}
