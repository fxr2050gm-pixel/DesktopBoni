using System;
using System.Linq;
using DesktopBoni.Character;
using DesktopBoni.Core;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class AnimationSetup
{
    public const string ModelPath = "Assets/Animations/Quaternius/UAL1_Standard.fbx";
    public const string ControllerPath = "Assets/Animations/Companion.controller";
    public const string ProfilePath = "Assets/Animations/CompanionProfile.asset";
    private const string ScenePath = "Assets/Scenes/Desktop.unity";

    [MenuItem("Desktop Boni/Configure Idle and Walk")]
    public static void Configure()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) { throw new InvalidOperationException("Salí de Play antes de configurar las animaciones."); }
        for (int index = 0; index < SceneManager.sceneCount; index++)
        {
            if (SceneManager.GetSceneAt(index).isDirty) { throw new InvalidOperationException("Guardá las escenas abiertas antes de continuar."); }
        }

        AssetDatabase.ImportAsset(ModelPath, ImportAssetOptions.ForceSynchronousImport);
        var importer = AssetImporter.GetAtPath(ModelPath) as ModelImporter;
        if (importer == null) { throw new InvalidOperationException("Falta el FBX de Quaternius."); }
        importer.animationType = ModelImporterAnimationType.Human;
        importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
        importer.importAnimation = true;
        importer.importCameras = false;
        importer.importLights = false;
        importer.importBlendShapes = false;
        importer.materialImportMode = ModelImporterMaterialImportMode.None;
        importer.animationCompression = ModelImporterAnimationCompression.Optimal;
        ModelImporterClipAnimation[] selected = importer.defaultClipAnimations.Where(clip =>
            IsNamed(clip.name, "Idle_Loop") || IsNamed(clip.name, "Walk_Loop") || IsNamed(clip.name, "Jump_Loop")
            || IsNamed(clip.name, "Sitting_Idle_Loop") || IsNamed(clip.name, "Idle_Talking_Loop")
            || IsNamed(clip.name, "Jump_Start") || IsNamed(clip.name, "Jump_Land")).ToArray();
        if (selected.Length != 7)
        {
            throw new InvalidOperationException("No se encuentran Idle_Loop, Walk_Loop, Jump_Loop y Sitting_Idle_Loop. Takes disponibles: " +
                string.Join(", ", importer.defaultClipAnimations.Select(clip => clip.name)));
        }
        foreach (ModelImporterClipAnimation clip in selected)
        {
            clip.name = clip.name.Substring(clip.name.LastIndexOf('|') + 1);
            clip.loopTime = clip.name != "Jump_Start" && clip.name != "Jump_Land";
            clip.loopPose = clip.loopTime;
            clip.lockRootRotation = true;
            clip.lockRootHeightY = true;
            clip.lockRootPositionXZ = true;
            clip.keepOriginalOrientation = true;
        }
        importer.clipAnimations = selected;
        importer.SaveAndReimport();

        UnityEngine.Object[] imported = AssetDatabase.LoadAllAssetsAtPath(ModelPath);
        Avatar avatar = imported.OfType<Avatar>().SingleOrDefault();
        if (avatar == null || !avatar.isValid || !avatar.isHuman)
        {
            throw new InvalidOperationException("El FBX necesita revisar su mapeo Humanoid antes de continuar.");
        }
        AnimationClip idle = imported.OfType<AnimationClip>().Single(clip => clip.name == "Idle_Loop");
        AnimationClip walk = imported.OfType<AnimationClip>().Single(clip => clip.name == "Walk_Loop");
        AnimationClip airborne = imported.OfType<AnimationClip>().Single(clip => clip.name == "Jump_Loop");
        AnimationClip sitting = imported.OfType<AnimationClip>().Single(clip => clip.name == "Sitting_Idle_Loop");
        if (!idle.humanMotion || !walk.humanMotion || !sitting.humanMotion) { throw new InvalidOperationException("Los clips deben ser Humanoid."); }

        AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
        if (controller == null)
        {
            controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            controller.AddParameter("IsWalking", AnimatorControllerParameterType.Bool);
            AnimatorStateMachine machine = controller.layers[0].stateMachine;
            AnimatorState idleState = machine.AddState("Idle", new Vector3(220, 80, 0));
            idleState.motion = idle;
            AnimatorState walkState = machine.AddState("Walk", new Vector3(480, 80, 0));
            walkState.motion = walk;
            machine.defaultState = idleState;
            AddTransition(idleState, walkState, AnimatorConditionMode.If);
            AddTransition(walkState, idleState, AnimatorConditionMode.IfNot);
        }
        ConfigureAirborneStates(controller, airborne);
        ConfigureSittingState(controller, sitting);
        CharacterAnimationProfile profile = ConfigureProfile(controller, imported.OfType<AnimationClip>().ToArray());
        AssetDatabase.SaveAssets();

        Scene scene = SceneManager.GetActiveScene();
        if (scene.path != ScenePath) { scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single); }
        // Opening a scene can unload an asset that had not yet been referenced by it.
        profile = AssetDatabase.LoadAssetAtPath<CharacterAnimationProfile>(ProfilePath);
        if (profile == null) { throw new InvalidOperationException("No se pudo recuperar el perfil de animaciones guardado."); }
        LocalVrmLoader loader = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<LocalVrmLoader>(true)).Single();
        // This scene's camera views the forward pose produced by the imported Humanoid clips.
        var serializedLoader = new SerializedObject(loader);
        serializedLoader.FindProperty("modelRotation").vector3Value = Vector3.zero;
        serializedLoader.ApplyModifiedPropertiesWithoutUndo();
        FrameRateLimiter limiter = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<FrameRateLimiter>(true)).Single();
        CharacterAnimationController animation = loader.GetComponent<CharacterAnimationController>();
        if (animation == null) { animation = loader.gameObject.AddComponent<CharacterAnimationController>(); }
        var serialized = new SerializedObject(animation);
        serialized.FindProperty("controller").objectReferenceValue = controller;
        serialized.FindProperty("frameRateLimiter").objectReferenceValue = limiter;
        serialized.FindProperty("profile").objectReferenceValue = profile;
        var slots = serialized.FindProperty("slotClips");
        slots.arraySize = 6;
        string[] slotNames = { "Idle", "Walk", "Drag", "Fall", "Sit", "IdleVariation" };
        for (int index = 0; index < 6; index++)
        { slots.GetArrayElementAtIndex(index).objectReferenceValue = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/Animations/Slots/" + slotNames[index] + ".anim"); }
        serialized.ApplyModifiedPropertiesWithoutUndo();
        EditorSceneManager.MarkSceneDirty(scene);
        if (!EditorSceneManager.SaveScene(scene)) { throw new InvalidOperationException("No se pudo guardar la escena con el Animator conectado."); }
        AssetDatabase.SaveAssets();
        Selection.activeGameObject = loader.gameObject;
        Debug.Log($"Animator configurado: Idle, Walk, Drag, Fall y Sit; Avatar Humanoid válido; transición de 0,15s. Escena guardada.");
    }

    [MenuItem("Desktop Boni/Apply Animation Profile")]
    public static void ApplyAnimationProfile() { Configure(); }

    private static CharacterAnimationProfile ConfigureProfile(AnimatorController controller, AnimationClip[] imported)
    {
        var profile = AssetDatabase.LoadAssetAtPath<CharacterAnimationProfile>(ProfilePath);
        string[] fields = { "idle", "walk", "drag", "fall", "sit", "idleVariation" };
        string[] names = { "Idle", "Walk", "Drag", "Fall", "Sit", "IdleVariation" };
        if (profile == null)
        {
            profile = ScriptableObject.CreateInstance<CharacterAnimationProfile>();
            string[] clips = { "Idle_Loop", "Walk_Loop", "Jump_Loop", "Jump_Loop", "Sitting_Idle_Loop", "Idle_Talking_Loop" };
            var serialized = new SerializedObject(profile);
            for (int index = 0; index < fields.Length; index++)
            { serialized.FindProperty(fields[index]).objectReferenceValue = imported.Single(clip => clip.name == clips[index]); }
            serialized.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.CreateAsset(profile, ProfilePath);
        }
        AnimationClip[] selected = { profile.Idle, profile.Walk, profile.Drag, profile.Fall, profile.Sit, profile.IdleVariation };
        if (selected.Any(clip => clip == null || !clip.humanMotion))
        { throw new InvalidOperationException("El perfil de animaciones requiere un clip Humanoid en cada acción. Conservá una copia antes de reemplazarlos."); }
        AnimatorStateMachine machine = controller.layers[0].stateMachine;
        System.IO.Directory.CreateDirectory("Assets/Animations/Slots");
        if (!controller.parameters.Any(entry => entry.name == "DragSpeed"))
        { controller.AddParameter("DragSpeed", AnimatorControllerParameterType.Float); }
        if (!controller.parameters.Any(entry => entry.name == "MirrorWalk"))
        { controller.AddParameter("MirrorWalk", AnimatorControllerParameterType.Bool); }
        if (!controller.parameters.Any(entry => entry.name == "WalkPlaybackSpeed"))
        { controller.AddParameter(new AnimatorControllerParameter { name = "WalkPlaybackSpeed", type = AnimatorControllerParameterType.Float, defaultFloat = 1 }); }
        string[] originals = { "Idle_Loop", "Walk_Loop", "Jump_Loop", "Jump_Loop", "Sitting_Idle_Loop", "Idle_Talking_Loop" };
        for (int index = 0; index < names.Length; index++)
        {
            AnimatorState state = machine.states.Where(entry => entry.state.name == names[index]).Select(entry => entry.state).FirstOrDefault()
                ?? machine.AddState(names[index], new Vector3(700, 80, 0));
            string slotPath = "Assets/Animations/Slots/" + names[index] + ".anim";
            AnimationClip slot = AssetDatabase.LoadAssetAtPath<AnimationClip>(slotPath);
            if (slot == null)
            {
                // Unique CC0 base clips let Drag and Fall be overridden independently at runtime.
                slot = UnityEngine.Object.Instantiate(imported.Single(clip => clip.name == originals[index]));
                slot.name = "Slot_" + names[index];
                AssetDatabase.CreateAsset(slot, slotPath);
            }
            state.motion = slot;
            state.speed = 1;
            if (names[index] == "Drag") { state.speedParameter = "DragSpeed"; state.speedParameterActive = true; }
            if (names[index] == "Walk")
            {
                state.mirrorParameter = "MirrorWalk"; state.mirrorParameterActive = true;
                state.speedParameter = "WalkPlaybackSpeed"; state.speedParameterActive = true;
            }
        }
        ConfigureSeatedVariation(controller, profile.Sit);
        ConfigureWindowHop(controller, imported.Single(clip => clip.name == "Jump_Start"));
        ConfigureWindowLanding(controller, imported.Single(clip => clip.name == "Jump_Land"));
        EditorUtility.SetDirty(controller);
        return profile;
    }

    [MenuItem("Desktop Boni/Configure Window Hop")]
    public static void ConfigureWindowHop()
    {
        var importer = (ModelImporter)AssetImporter.GetAtPath(ModelPath);
        ModelImporterClipAnimation[] configured = importer.clipAnimations;
        foreach (string name in new[] { "Jump_Start", "Jump_Land" })
        {
            if (configured.Any(clip => clip.name == name)) { continue; }
            var selection = importer.defaultClipAnimations.Single(clip => IsNamed(clip.name, name));
            selection.name = name;
            selection.loopTime = selection.loopPose = false;
            selection.lockRootRotation = selection.lockRootHeightY = selection.lockRootPositionXZ = true;
            selection.keepOriginalOrientation = true;
            configured = configured.Append(selection).ToArray();
        }
        if (configured.Length != importer.clipAnimations.Length)
        {
            importer.clipAnimations = configured;
            importer.SaveAndReimport();
        }
        var clips = AssetDatabase.LoadAllAssetsAtPath(ModelPath).OfType<AnimationClip>().ToArray();
        var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
        ConfigureWindowHop(controller, clips.Single(clip => clip.name == "Jump_Start"));
        ConfigureWindowLanding(controller, clips.Single(clip => clip.name == "Jump_Land"));
        EditorUtility.SetDirty(controller);
        AssetDatabase.SaveAssets();
    }

    private static void ConfigureWindowLanding(AnimatorController controller, AnimationClip clip)
    {
        const string parameter = "IsWindowLanding";
        if (!clip.humanMotion) { throw new InvalidOperationException("Jump_Land debe ser Humanoid."); }
        if (!controller.parameters.Any(entry => entry.name == parameter))
        { controller.AddParameter(parameter, AnimatorControllerParameterType.Bool); }
        var machine = controller.layers[0].stateMachine;
        var landing = machine.states.Select(entry => entry.state).FirstOrDefault(state => state.name == "WindowLanding")
            ?? machine.AddState("WindowLanding", new Vector3(700, 360, 0));
        landing.motion = clip;
        landing.speed = clip.length / CharacterMotion.WindowLandingDuration;
        var enter = machine.anyStateTransitions.FirstOrDefault(entry => entry.destinationState == landing)
            ?? machine.AddAnyStateTransition(landing);
        SetShortTransition(enter);
        enter.duration = 0.06f;
        EnsureCondition(enter, parameter, AnimatorConditionMode.If);
        foreach (string name in new[] { "Idle", "Walk" })
        {
            var target = machine.states.Single(entry => entry.state.name == name).state;
            var leave = landing.transitions.FirstOrDefault(entry => entry.destinationState == target) ?? landing.AddTransition(target);
            SetShortTransition(leave);
            leave.duration = 0.10f;
            EnsureCondition(leave, parameter, AnimatorConditionMode.IfNot);
            EnsureCondition(leave, "IsWalking", name == "Walk" ? AnimatorConditionMode.If : AnimatorConditionMode.IfNot);
            EnsureCondition(leave, "IsFalling", AnimatorConditionMode.IfNot);
            EnsureCondition(leave, "IsDragging", AnimatorConditionMode.IfNot);
            EnsureCondition(leave, "IsSitting", AnimatorConditionMode.IfNot);
        }
    }

    private static void ConfigureWindowHop(AnimatorController controller, AnimationClip clip)
    {
        const string parameter = "IsWindowHop";
        if (!clip.humanMotion) { throw new InvalidOperationException("Jump_Start debe ser Humanoid."); }
        if (!controller.parameters.Any(entry => entry.name == parameter))
        { controller.AddParameter(parameter, AnimatorControllerParameterType.Bool); }
        var machine = controller.layers[0].stateMachine;
        var fall = machine.states.Single(entry => entry.state.name == "Fall").state;
        var jump = machine.states.Select(entry => entry.state).FirstOrDefault(state => state.name == "WindowHop")
            ?? machine.AddState("WindowHop", new Vector3(480, 360, 0));
        jump.motion = clip;
        var fallTransition = machine.anyStateTransitions.Single(entry => entry.destinationState == fall);
        EnsureCondition(fallTransition, parameter, AnimatorConditionMode.IfNot);
        var enter = machine.anyStateTransitions.FirstOrDefault(entry => entry.destinationState == jump) ?? machine.AddAnyStateTransition(jump);
        SetShortTransition(enter);
        enter.duration = 0.08f;
        EnsureCondition(enter, parameter, AnimatorConditionMode.If);
        EnsureCondition(enter, "IsFalling", AnimatorConditionMode.If);
        EnsureCondition(enter, "IsDragging", AnimatorConditionMode.IfNot);
        var idle = machine.defaultState;
        var leave = jump.transitions.FirstOrDefault(entry => entry.destinationState == idle) ?? jump.AddTransition(idle);
        SetShortTransition(leave);
        EnsureCondition(leave, "IsFalling", AnimatorConditionMode.IfNot);
        EnsureCondition(leave, "IsSitting", AnimatorConditionMode.IfNot);
        EnsureCondition(leave, "IsDragging", AnimatorConditionMode.IfNot);
    }

    [MenuItem("Desktop Boni/Configure Seated Variation")]
    public static void ConfigureSeatedVariation()
    {
        var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
        var profile = AssetDatabase.LoadAssetAtPath<CharacterAnimationProfile>(ProfilePath);
        ConfigureSeatedVariation(controller, profile.Sit);
        EditorUtility.SetDirty(controller);
        AssetDatabase.SaveAssets();
    }

    public static void PrepareLocalActivities()
    {
        ConfigureSeatedVariation();
        string root = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, ".."));
        string destination = System.IO.Path.Combine(root, "UserData", "Animations");
        foreach (string name in new[] { "MP_001", "MP_063" })
        {
            AnimationBundleExporter.Export("Assets/LocalOnly/Mainichi7796372/" + name + ".anim",
                System.IO.Path.Combine(destination, "mainichi-" + name.ToLowerInvariant() + ".bonianim"));
        }
    }

    private static void ConfigureSeatedVariation(AnimatorController controller, AnimationClip fallback)
    {
        const string parameter = "IsSeatedVariation";
        if (!controller.parameters.Any(entry => entry.name == parameter))
        { controller.AddParameter(parameter, AnimatorControllerParameterType.Bool); }
        var machine = controller.layers[0].stateMachine;
        var sitting = machine.states.Single(entry => entry.state.name == "Sit").state;
        var variation = machine.states.Select(entry => entry.state).FirstOrDefault(state => state.name == "SeatedVariation")
            ?? machine.AddState("SeatedVariation", new Vector3(920, 230, 0));
        variation.motion = fallback;
        var enter = machine.anyStateTransitions.Single(entry => entry.destinationState == sitting);
        EnsureCondition(enter, parameter, AnimatorConditionMode.IfNot);
    }

    private static bool IsNamed(string actual, string expected) =>
        actual == expected || actual.EndsWith("|" + expected, StringComparison.Ordinal);

    private static void AddTransition(AnimatorState source, AnimatorState destination, AnimatorConditionMode mode)
    {
        AnimatorStateTransition transition = source.AddTransition(destination);
        transition.hasExitTime = false;
        transition.hasFixedDuration = true;
        transition.duration = 0.15f;
        transition.canTransitionToSelf = false;
        transition.AddCondition(mode, 0, "IsWalking");
    }

    private static void ConfigureAirborneStates(AnimatorController controller, AnimationClip clip)
    {
        foreach (string parameter in new[] { "IsDragging", "IsFalling" })
        {
            if (!controller.parameters.Any(entry => entry.name == parameter)) { controller.AddParameter(parameter, AnimatorControllerParameterType.Bool); }
        }
        AnimatorStateMachine machine = controller.layers[0].stateMachine;
        AnimatorState idle = machine.states.Single(entry => entry.state.name == "Idle").state;
        foreach (ChildAnimatorState child in machine.states)
        {
            foreach (AnimatorStateTransition transition in child.state.transitions)
            {
                if (child.state.name != "Idle" && child.state.name != "Walk") { continue; }
                EnsureCondition(transition, "IsDragging", AnimatorConditionMode.IfNot);
                EnsureCondition(transition, "IsFalling", AnimatorConditionMode.IfNot);
            }
        }
        foreach (string name in new[] { "Drag", "Fall" })
        {
            AnimatorState state = machine.states.Where(entry => entry.state.name == name).Select(entry => entry.state).FirstOrDefault();
            if (state == null) { state = machine.AddState(name, new Vector3(name == "Drag" ? 220 : 480, 230, 0)); }
            state.motion = clip;
            state.speed = name == "Drag" ? 0 : 1;
            AnimatorStateTransition enter = machine.anyStateTransitions.FirstOrDefault(entry => entry.destinationState == state)
                ?? machine.AddAnyStateTransition(state);
            SetShortTransition(enter);
            EnsureCondition(enter, name == "Drag" ? "IsDragging" : "IsFalling", AnimatorConditionMode.If);
            if (name == "Fall") { EnsureCondition(enter, "IsDragging", AnimatorConditionMode.IfNot); }
            AnimatorStateTransition land = state.transitions.FirstOrDefault(entry => entry.destinationState == idle) ?? state.AddTransition(idle);
            SetShortTransition(land);
            EnsureCondition(land, "IsDragging", AnimatorConditionMode.IfNot);
            EnsureCondition(land, "IsFalling", AnimatorConditionMode.IfNot);
        }
    }

    private static void EnsureCondition(AnimatorStateTransition transition, string parameter, AnimatorConditionMode mode)
    {
        if (!transition.conditions.Any(condition => condition.parameter == parameter && condition.mode == mode))
        {
            transition.AddCondition(mode, 0, parameter);
        }
    }

    private static void ConfigureSittingState(AnimatorController controller, AnimationClip clip)
    {
        if (!controller.parameters.Any(entry => entry.name == "IsSitting")) { controller.AddParameter("IsSitting", AnimatorControllerParameterType.Bool); }
        AnimatorStateMachine machine = controller.layers[0].stateMachine;
        AnimatorState idle = machine.states.Single(entry => entry.state.name == "Idle").state;
        AnimatorState sitting = machine.states.Where(entry => entry.state.name == "Sit").Select(entry => entry.state).FirstOrDefault()
            ?? machine.AddState("Sit", new Vector3(700, 230, 0));
        sitting.motion = clip;
        sitting.speed = 1;
        foreach (ChildAnimatorState child in machine.states)
        {
            foreach (AnimatorStateTransition transition in child.state.transitions)
            {
                if (transition.destinationState == idle || child.state.name == "Idle" || child.state.name == "Walk")
                {
                    EnsureCondition(transition, "IsSitting", AnimatorConditionMode.IfNot);
                }
            }
        }
        AnimatorStateTransition enter = machine.anyStateTransitions.FirstOrDefault(entry => entry.destinationState == sitting)
            ?? machine.AddAnyStateTransition(sitting);
        SetShortTransition(enter);
        EnsureCondition(enter, "IsSitting", AnimatorConditionMode.If);
        EnsureCondition(enter, "IsDragging", AnimatorConditionMode.IfNot);
        EnsureCondition(enter, "IsFalling", AnimatorConditionMode.IfNot);
        AnimatorStateTransition leave = sitting.transitions.FirstOrDefault(entry => entry.destinationState == idle) ?? sitting.AddTransition(idle);
        SetShortTransition(leave);
        EnsureCondition(leave, "IsSitting", AnimatorConditionMode.IfNot);
        EnsureCondition(leave, "IsDragging", AnimatorConditionMode.IfNot);
        EnsureCondition(leave, "IsFalling", AnimatorConditionMode.IfNot);
    }

    private static void SetShortTransition(AnimatorStateTransition transition)
    {
        transition.hasExitTime = false;
        transition.hasFixedDuration = true;
        transition.duration = 0.15f;
        transition.canTransitionToSelf = false;
    }
}
