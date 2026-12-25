using System;
using System.IO;
using System.Linq;
using DesktopBoni.Character;
using DesktopBoni.Config;
using UniGLTF;
using UniVRM10;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

public static class BoothAnimationValidation
{
    private const string LocalFolder = "Assets/LocalOnly/Booth6323476";
    private static readonly string[] SourceIds = { "7998883646739404ebc65c4815b1ebb8", "872fcf67b08c0ed49ba909eb1bb93809", "b60aa66e4ba686d49aebb3d49ab71cfb" };
    private static readonly string[] Names = { "Seated", "FidgetIdle", "Sleepy" };

    public static void Validate()
    {
        string root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        string evidence = Path.Combine(root, "Verification", "Booth6323476");
        Directory.CreateDirectory(LocalFolder);
        string settingsPath = Path.Combine(root, "UserData", "settings.json");
        var saved = new PreferencesStore(settingsPath).Load(out _);
        string currentPath = string.IsNullOrEmpty(saved.ModelPath) ? Path.Combine(root, "jufufu.vrm")
            : LocalModelPath.Resolve(saved.ModelPath, root);
        string[] modelPaths = new[] { Path.Combine(root, "jufufu.vrm"), Path.Combine(root, "zhao.vrm"), currentPath }
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var report = new Report { clips = new ClipInfo[3], retargets = new RetargetInfo[3 * modelPaths.Length] };
        var clips = new AnimationClip[3];
        for (int index = 0; index < 3; index++)
        {
            string assetPath = LocalFolder + "/" + Names[index] + ".anim";
            // Copy the original clip without editing its serialized content. Unity generates its own metadata.
            File.Copy(Path.Combine(evidence, SourceIds[index] + ".asset-data"), assetPath, true);
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport);
            AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(assetPath);
            if (clip == null || !clip.humanMotion || clip.legacy) { throw new InvalidDataException("El clip no es Humanoid compatible: " + Names[index]); }
            clips[index] = clip;
            EditorCurveBinding[] bindings = AnimationUtility.GetCurveBindings(clip);
            report.clips[index] = new ClipInfo
            {
                file = Names[index], originalName = clip.name, seconds = clip.length, sourceFps = clip.frameRate,
                humanoid = clip.humanMotion, loop = AnimationUtility.GetAnimationClipSettings(clip).loopTime,
                bindings = bindings.Length, animationEvents = AnimationUtility.GetAnimationEvents(clip).Length,
                blendShapes = bindings.Count(binding => binding.propertyName.StartsWith("blendShape.", StringComparison.Ordinal)),
                nonAnimatorBindings = bindings.Count(binding => binding.type != typeof(Animator)),
                animatesHead = bindings.Any(binding => binding.propertyName.StartsWith("Head ", StringComparison.Ordinal)),
                animatesEyes = bindings.Any(binding => binding.propertyName.Contains("Eye "))
            };
        }
        int result = 0;
        foreach (string modelPath in modelPaths)
        {
            if (!File.Exists(modelPath)) { throw new FileNotFoundException("Falta el modelo local para la validación.", modelPath); }
            foreach (AnimationClip clip in clips) { report.retargets[result++] = Evaluate(modelPath, clip); }
        }
        File.WriteAllText(Path.Combine(evidence, "unity-validation.json"), JsonUtility.ToJson(report, true));
        Debug.Log($"Compatibilidad BOOTH 6323476: tres clips Humanoid, {result} pruebas de retargeting terminadas. Perfil, escena y ejecutable sin cambios.");
    }

    private static RetargetInfo Evaluate(string modelPath, AnimationClip clip)
    {
        Vrm10Instance model = null;
        AnimatorController controller = null;
        try
        {
            model = Vrm10.LoadPathAsync(modelPath, canLoadVrm0X: true, controlRigGenerationOption: ControlRigGenerationOption.None,
                showMeshes: false, awaitCaller: new ImmediateCaller()).GetAwaiter().GetResult();
            Animator animator = model.GetComponent<Animator>();
            if (!animator.avatar.isValid || !animator.avatar.isHuman) { throw new InvalidDataException("Avatar Humanoid inválido."); }
            controller = new AnimatorController();
            controller.AddLayer("Validation");
            AnimatorState state = controller.layers[0].stateMachine.AddState("Preview");
            state.motion = clip;
            controller.layers[0].stateMachine.defaultState = state;
            animator.runtimeAnimatorController = controller;
            animator.applyRootMotion = false;
            animator.Rebind();
            Vector3 original = model.transform.position;
            Transform hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            Transform head = animator.GetBoneTransform(HumanBodyBones.Head);
            Transform leftThigh = animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
            Transform rightThigh = animator.GetBoneTransform(HumanBodyBones.RightUpperLeg);
            Transform leftKnee = animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
            Transform rightKnee = animator.GetBoneTransform(HumanBodyBones.RightLowerLeg);
            Transform leftFoot = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
            Transform rightFoot = animator.GetBoneTransform(HumanBodyBones.RightFoot);
            var info = new RetargetInfo
            {
                model = Path.GetFileName(modelPath), animation = clip.name, samples = 25,
                minHipY = float.MaxValue, maxHipY = float.MinValue,
                minKneeBend = float.MaxValue, maxKneeBend = float.MinValue
            };
            for (int sample = 0; sample < info.samples; sample++)
            {
                animator.Play("Validation.Preview", 0, sample / 24f);
                animator.Update(1f / 60);
                if (!animator.GetCurrentAnimatorStateInfo(0).IsName("Validation.Preview")) { throw new InvalidOperationException("El clip no se está reproduciendo."); }
                float height = head.position.y;
                if (float.IsNaN(height) || float.IsInfinity(height)) { throw new InvalidDataException("Pose con valores inválidos."); }
                info.maxRootDrift = Mathf.Max(info.maxRootDrift, Vector3.Distance(original, model.transform.position));
                info.minHipY = Mathf.Min(info.minHipY, hips.position.y);
                info.maxHipY = Mathf.Max(info.maxHipY, hips.position.y);
                float bend = 180 - (Vector3.Angle(leftThigh.position - leftKnee.position, leftFoot.position - leftKnee.position)
                    + Vector3.Angle(rightThigh.position - rightKnee.position, rightFoot.position - rightKnee.position)) / 2;
                info.minKneeBend = Mathf.Min(info.minKneeBend, bend);
                info.maxKneeBend = Mathf.Max(info.maxKneeBend, bend);
                info.hipAboveLowestFoot += hips.position.y - Mathf.Min(leftFoot.position.y, rightFoot.position.y);
            }
            info.hipAboveLowestFoot /= info.samples;
            if (info.maxRootDrift > 0.001f) { throw new InvalidDataException("El clip desplazó la raíz con root motion desactivado."); }
            return info;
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
    }

    [Serializable] private struct Report { public ClipInfo[] clips; public RetargetInfo[] retargets; }
    [Serializable] private struct ClipInfo
    {
        public string file, originalName;
        public float seconds, sourceFps;
        public bool humanoid, loop, animatesHead, animatesEyes;
        public int bindings, animationEvents, blendShapes, nonAnimatorBindings;
    }
    [Serializable] private struct RetargetInfo
    {
        public string model, animation;
        public int samples;
        public float maxRootDrift, minHipY, maxHipY, minKneeBend, maxKneeBend, hipAboveLowestFoot;
    }
}
