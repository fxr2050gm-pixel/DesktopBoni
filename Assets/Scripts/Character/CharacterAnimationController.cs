using System;
using System.Collections.Generic;
using DesktopBoni.Core;
using UnityEngine;

namespace DesktopBoni.Character
{
    [DisallowMultipleComponent]
    public sealed class CharacterAnimationController : MonoBehaviour
    {
        public const string NigredouWaveClipName = "Saludo con saltito · Nigredou";
        public const string FloorRestClipName = "Descanso en el suelo · Biais47";
        [SerializeField] private RuntimeAnimatorController controller;
        [SerializeField] private FrameRateLimiter frameRateLimiter;
        [SerializeField] private CharacterAnimationProfile profile;
        [SerializeField] private AnimationClip[] slotClips = new AnimationClip[6];
        private readonly AnimationClip[] selectedClips = new AnimationClip[8];
        private readonly List<KeyValuePair<AnimationClip, AnimationClip>> overrides = new List<KeyValuePair<AnimationClip, AnimationClip>>(7);
        private AnimatorOverrideController runtimeController;
        private AnimationClip fidget, standingPose, seatedPose, wave, floorRest, standingVariationOverride;
        private AnimationClip seatedVariationSlot;
        private CompanionActivity bodyActivity;
        private bool standingVariationFlipped;
        private bool hasSeatedVariation;
        private float previewRemaining;
        private readonly bool[] flippedSlots = new bool[8];
        private WalkStyle walkStyle;
        private int walkDirection = 1;
        private AnimationSlot? previewSlot;
        private bool hasWalkParameters;
        public bool CanWalkBackward { get; private set; }
        public bool CanWalkSide { get; private set; }
        public AnimationSlot ActiveWalkSlot => previewSlot == AnimationSlot.WalkBackward || previewSlot == AnimationSlot.WalkSide
            ? previewSlot.Value : previewSlot == AnimationSlot.Walk ? AnimationSlot.Walk
            : walkStyle == WalkStyle.Backward ? AnimationSlot.WalkBackward : walkStyle == WalkStyle.Side ? AnimationSlot.WalkSide : AnimationSlot.Walk;

        public void ConfigureWalkVariants(bool backward, bool side) { CanWalkBackward = backward; CanWalkSide = side; }
        public void ConfigureWalk(WalkStyle style, int direction)
        {
            if (style == WalkStyle.Backward && !CanWalkBackward || style == WalkStyle.Side && !CanWalkSide) { style = WalkStyle.Forward; }
            direction = direction < 0 ? -1 : 1;
            bool changed = walkStyle != style, turned = walkDirection != direction;
            walkStyle = style; walkDirection = direction;
            if (IsPreviewing) { return; }
            if (changed && runtimeController != null) { ApplyOverrides(); }
            else if (turned && modelAnimator != null) { ApplyParameters(State); }
        }
        private Quaternion modelBaseRotation;
        private bool hasFacingYaw, stabilizingFacing;
        private float facingYaw;
        private static readonly int[] SlotHashes = { Animator.StringToHash("Idle"), Animator.StringToHash("Walk"), Animator.StringToHash("Drag"),
            Animator.StringToHash("Fall"), Animator.StringToHash("Sit"), Animator.StringToHash("IdleVariation") };
        public void SetFlipped(AnimationSlot slot, bool value) { flippedSlots[(int)slot] = value; }
        private Quaternion Facing(int hash)
        {
            if (hash == SeatedVariationShortName) { return Quaternion.Euler(0, -180, 0); }
            if (hash == VariationShortName && standingVariationOverride != null && !IsPreviewing)
            { return standingVariationFlipped ? Quaternion.Euler(0, -180, 0) : Quaternion.identity; }
            int index = Array.IndexOf(SlotHashes, hash);
            if (index == (int)AnimationSlot.Walk) { index = (int)ActiveWalkSlot; }
            return index >= 0 && flippedSlots[index] ? Quaternion.Euler(0, -180, 0) : Quaternion.identity;
        }
        public void ApplyFacing()
        {
            if (modelAnimator == null) { return; }
            Quaternion offset = Facing(modelAnimator.GetCurrentAnimatorStateInfo(0).shortNameHash);
            bool transitioning = modelAnimator.IsInTransition(0);
            bool changesCorrection = false;
            if (transitioning)
            {
                Quaternion next = Facing(modelAnimator.GetNextAnimatorStateInfo(0).shortNameHash);
                changesCorrection = Quaternion.Angle(offset, next) > 1;
                offset = Quaternion.Slerp(offset, next,
                    Mathf.Clamp01(modelAnimator.GetAnimatorTransitionInfo(0).normalizedTime));
            }
            if (!transitioning) { stabilizingFacing = false; }
            if (transitioning && hasFacingYaw && hips != null && (changesCorrection || stabilizingFacing))
            {
                // Mecanim already blends the clips' opposite headings. Interpolating another 180-degree
                // offset can double that turn. Keep the last corrected heading through the blend,
                // including an interrupted transition, using the evaluated pelvis pose.
                Vector3 poseForward = modelBaseRotation * modelAnimator.transform.InverseTransformDirection(hips.forward);
                if (poseForward.x * poseForward.x + poseForward.z * poseForward.z > 0.0001f)
                {
                    float poseYaw = Mathf.Atan2(poseForward.x, poseForward.z) * Mathf.Rad2Deg;
                    modelAnimator.transform.localRotation = Quaternion.AngleAxis(Mathf.DeltaAngle(poseYaw, facingYaw), Vector3.up) * modelBaseRotation;
                    stabilizingFacing = true;
                }
                else { modelAnimator.transform.localRotation = modelBaseRotation * offset; }
            }
            else { modelAnimator.transform.localRotation = modelBaseRotation * offset; }
            if (hips != null)
            {
                Transform parent = modelAnimator.transform.parent;
                Vector3 forward = parent != null ? parent.InverseTransformDirection(hips.forward) : hips.forward;
                if (forward.x * forward.x + forward.z * forward.z > 0.0001f)
                {
                    facingYaw = Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
                    hasFacingYaw = true;
                }
            }
        }
        private void LateUpdate() { ApplyFacing(); }
        public CharacterAnimationProfile Profile => profile;
        public bool IsPreviewing => previewRemaining > 0;
        private static readonly int WalkingId = Animator.StringToHash("IsWalking");
        private static readonly int DraggingId = Animator.StringToHash("IsDragging");
        private static readonly int FallingId = Animator.StringToHash("IsFalling");
        private static readonly int WindowHopId = Animator.StringToHash("IsWindowHop");
        private static readonly int WindowLandingId = Animator.StringToHash("IsWindowLanding");
        private bool hasWindowHop, windowHop, hasWindowLanding, windowLanding;
        private static readonly int SittingId = Animator.StringToHash("IsSitting");
        private Animator modelAnimator;
        private Transform hips;
        public CharacterState State { get; private set; }
        public bool IsWalking => State == CharacterState.Walk;
        public bool IsPerformingAction { get; private set; }
        public float IdleVariationDuration => GetClip(AnimationSlot.IdleVariation)?.length ?? 0;
        public float OtherIdleVariationDuration
        {
            get
            {
                AnimationClip clip = GetClip(AnimationSlot.IdleVariation);
                return clip != null && (clip == wave || clip == floorRest || clip.name == "手持ち無沙汰") ? 0 : IdleVariationDuration;
            }
        }
        public float FidgetDuration => fidget != null ? fidget.length : 0;
        public bool HasStandingPose => standingPose != null;
        public bool HasSeatedPose => seatedPose != null && hasSeatedVariation;
        public float WaveDuration => wave != null ? wave.length : 0;
        public float FloorRestDuration => floorRest != null ? floorRest.length : 0;
        public bool IsActive => IsPreviewing || IsPerformingAction || windowLanding || State != CharacterState.Idle && State != CharacterState.Sit;
        private static readonly int IdleState = Animator.StringToHash("Base Layer.Idle");
        private static readonly int VariationState = Animator.StringToHash("Base Layer.IdleVariation");
        private static readonly int SeatedState = Animator.StringToHash("Base Layer.Sit");
        private static readonly int SeatedVariationState = Animator.StringToHash("Base Layer.SeatedVariation");
        private static readonly int SeatedVariationShortName = Animator.StringToHash("SeatedVariation");
        private static readonly int VariationShortName = Animator.StringToHash("IdleVariation");
        private static readonly int SeatedVariationId = Animator.StringToHash("IsSeatedVariation");
        private static readonly int DragSpeedId = Animator.StringToHash("DragSpeed");
        private static readonly int WalkMirrorId = Animator.StringToHash("MirrorWalk");
        private static readonly int WalkSpeedId = Animator.StringToHash("WalkPlaybackSpeed");

        public AnimationClip GetClip(AnimationSlot slot)
        {
            if (selectedClips[(int)slot] != null) { return selectedClips[(int)slot]; }
            if (profile == null) { return null; }
            switch (slot)
            {
                case AnimationSlot.Idle: return profile.Idle;
                case AnimationSlot.Walk: return profile.Walk;
                case AnimationSlot.Drag: return profile.Drag;
                case AnimationSlot.Fall: return profile.Fall;
                case AnimationSlot.Sit: return profile.Sit;
                case AnimationSlot.WalkBackward:
                case AnimationSlot.WalkSide: return profile.Walk;
                default: return profile.IdleVariation;
            }
        }

        public void Assign(AnimationSlot slot, AnimationClip clip)
        {
            if (clip == null || !clip.humanMotion || clip.legacy || clip.events.Length > 0) { throw new ArgumentException("Se requiere una animación Humanoid sin eventos."); }
            StopPreview(); StopIdleVariation();
            selectedClips[(int)slot] = clip;
            ApplyOverrides();
        }

        private void ApplyOverrides()
        {
            if (runtimeController == null)
            {
                if (slotClips == null || slotClips.Length != 6) { throw new InvalidOperationException("Configurá los slots de animación con SetupPolish."); }
                runtimeController = new AnimatorOverrideController(controller);
            }
            overrides.Clear();
            for (int index = 0; index < 6; index++)
            {
                if (slotClips[index] == null) { throw new InvalidOperationException("Falta un slot de animación."); }
                var slot = index == (int)AnimationSlot.Walk ? ActiveWalkSlot : (AnimationSlot)index;
                AnimationClip clip = slot == AnimationSlot.IdleVariation && standingVariationOverride != null && !IsPreviewing
                    ? standingVariationOverride : GetClip(slot);
                overrides.Add(new KeyValuePair<AnimationClip, AnimationClip>(slotClips[index], clip));
            }
            if (seatedVariationSlot != null)
            { overrides.Add(new KeyValuePair<AnimationClip, AnimationClip>(seatedVariationSlot, seatedPose)); }
            runtimeController.ApplyOverrides(overrides);
            if (modelAnimator != null && modelAnimator.runtimeAnimatorController == runtimeController) { ApplyParameters(State); }
        }

        public bool Preview(AnimationSlot slot)
        {
            if (modelAnimator == null) { return false; }
            if (slot == AnimationSlot.WalkBackward && !CanWalkBackward || slot == AnimationSlot.WalkSide && !CanWalkSide)
            { throw new InvalidOperationException("Asigná una animación a este movimiento antes de probarlo."); }
            StopIdleVariation();
            previewSlot = slot;
            previewRemaining = Mathf.Clamp(GetClip(slot)?.length ?? 3, 2, 15);
            ApplyOverrides();
            ApplyParameters(StateForSlot(slot));
            modelAnimator.CrossFadeInFixedTime("Base Layer." + Core.AnimationSettingsView.SlotStates[(int)slot], 0.2f, 0, 0);
            frameRateLimiter?.SetActive(true);
            return true;
        }
        public void StopPreview()
        {
            if (!IsPreviewing) { return; }
            previewRemaining = 0;
            previewSlot = null;
            if (modelAnimator != null)
            {
                ApplyOverrides();
                ApplyParameters(State);
                modelAnimator.CrossFadeInFixedTime("Base Layer." + State, 0.2f, 0, 0);
            }
            frameRateLimiter?.SetActive(IsActive);
        }
        private void Update()
        {
            if (!IsPreviewing) { return; }
            previewRemaining -= Time.unscaledDeltaTime;
            if (previewRemaining <= 0) { previewRemaining = 0.001f; StopPreview(); }
        }
        private static CharacterState StateForSlot(AnimationSlot slot) => slot == AnimationSlot.Walk || slot == AnimationSlot.WalkBackward || slot == AnimationSlot.WalkSide ? CharacterState.Walk
            : slot == AnimationSlot.Drag ? CharacterState.Drag : slot == AnimationSlot.Fall ? CharacterState.Fall
            : slot == AnimationSlot.Sit ? CharacterState.Sit : CharacterState.Idle;

        public void ConfigureBodyActivities(AnimationClip fidgetClip, AnimationClip standingClip, AnimationClip seatedClip,
            AnimationClip waveClip = null, AnimationClip floorRestClip = null)
        {
            if (fidget == fidgetClip && standingPose == standingClip && seatedPose == seatedClip &&
                wave == waveClip && floorRest == floorRestClip) { return; }
            StopIdleVariation();
            fidget = fidgetClip; standingPose = standingClip; seatedPose = seatedClip; wave = waveClip;
            floorRest = floorRestClip;
            ApplyOverrides();
        }

        public bool PlayIdleVariation() => PlayBodyActivity(CompanionActivity.Motion);

        public bool PlayBodyActivity(CompanionActivity activity)
        {
            if (modelAnimator == null || IsPreviewing || IsPerformingAction) { return false; }
            bool seated = activity == CompanionActivity.SeatedPose;
            if (seated ? State != CharacterState.Sit || !HasSeatedPose : State != CharacterState.Idle) { return false; }
            AnimationClip clip;
            switch (activity)
            {
                case CompanionActivity.Motion: clip = GetClip(AnimationSlot.IdleVariation); break;
                case CompanionActivity.Fidget: clip = fidget; break;
                case CompanionActivity.StandingPose: clip = standingPose; break;
                case CompanionActivity.SeatedPose: clip = seatedPose; break;
                case CompanionActivity.Wave: clip = wave; break;
                case CompanionActivity.FloorRest: clip = floorRest; break;
                default: return false;
            }
            int state = seated ? SeatedVariationState : VariationState;
            if (clip == null || clip.length <= 0 || !modelAnimator.HasState(0, state)) { return false; }
            bodyActivity = activity;
            IsPerformingAction = true;
            if (!seated)
            {
                standingVariationOverride = clip;
                // These selected local clips face opposite the base locomotion clips.
                standingVariationFlipped = activity != CompanionActivity.Motion || flippedSlots[(int)AnimationSlot.IdleVariation];
                ApplyOverrides();
            }
            ApplyParameters(State);
            float blend = activity == CompanionActivity.FloorRest ? 0.85f
                : activity == CompanionActivity.StandingPose || seated ? 0.45f : 0.25f;
            modelAnimator.CrossFadeInFixedTime(state, blend, 0, 0);
            frameRateLimiter?.SetActive(true);
            return true;
        }
        public void StopIdleVariation()
        {
            EndBodyActivity(true);
        }

        private void EndBodyActivity(bool returnToRest)
        {
            if (!IsPerformingAction) { return; }
            bool seated = bodyActivity == CompanionActivity.SeatedPose;
            bool floor = bodyActivity == CompanionActivity.FloorRest;
            IsPerformingAction = false;
            bodyActivity = CompanionActivity.Rest;
            if (modelAnimator != null && returnToRest)
            {
                ApplyParameters(State);
                if (floor) { modelAnimator.CrossFadeInFixedTime(IdleState, 0.85f, 0, 0); }
                else { modelAnimator.CrossFadeInFixedTime(seated ? SeatedState : IdleState, seated ? 0.45f : 0.3f); }
            }
            frameRateLimiter?.SetActive(IsActive);
        }

        public bool TryGetSeatPosition(out Vector3 position)
        {
            position = hips != null ? hips.position : Vector3.zero;
            return hips != null;
        }

        public void Initialize(Animator animator)
        {
            if (controller == null) { throw new InvalidOperationException("Falta el Animator Controller del personaje."); }
            if (animator == null || animator.avatar == null || !animator.avatar.isValid || !animator.avatar.isHuman)
            {
                throw new InvalidOperationException("El VRM necesita un Avatar Humanoid válido para reproducir las animaciones.");
            }
            modelAnimator = animator;
            modelBaseRotation = modelAnimator.transform.localRotation;
            hasFacingYaw = stabilizingFacing = false;
            IsPerformingAction = false;
            bodyActivity = CompanionActivity.Rest;
            standingVariationOverride = null;
            previewRemaining = 0;
            previewSlot = null;
            hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            modelAnimator.applyRootMotion = false;
            modelAnimator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            hasSeatedVariation = false;
            seatedVariationSlot = Array.IndexOf(controller.animationClips, profile.Sit) >= 0 ? profile.Sit : null;
            ApplyOverrides();
            modelAnimator.runtimeAnimatorController = runtimeController;
            hasWindowHop = Array.Exists(modelAnimator.parameters, parameter => parameter.nameHash == WindowHopId);
            hasWindowLanding = Array.Exists(modelAnimator.parameters, parameter => parameter.nameHash == WindowLandingId);
            windowHop = false;
            hasWalkParameters = Array.Exists(modelAnimator.parameters, parameter => parameter.nameHash == WalkMirrorId)
                && Array.Exists(modelAnimator.parameters, parameter => parameter.nameHash == WalkSpeedId);
            modelAnimator.Rebind();
            hasSeatedVariation = seatedVariationSlot != null && modelAnimator.HasState(0, SeatedVariationState)
                && Array.Exists(modelAnimator.parameters, parameter => parameter.nameHash == SeatedVariationId);
            bool previewWalking = Array.IndexOf(Environment.GetCommandLineArgs(), "-desktopBoniPreviewWalk") >= 0;
            SetState(previewWalking ? CharacterState.Walk : State);
            Debug.Log("Animator Humanoid conectado al VRM: Idle, Walk, Drag, Fall y Sit disponibles.", this);
        }

        public void SetWalking(bool isWalking)
        {
            SetState(isWalking ? CharacterState.Walk : CharacterState.Idle);
        }

        public void SetWindowAnimations(bool hopping, bool landing)
        {
            if (windowHop == hopping && windowLanding == landing) { return; }
            windowHop = hopping;
            windowLanding = landing;
            if (modelAnimator != null && !IsPreviewing) { ApplyParameters(State); }
            frameRateLimiter?.SetActive(IsActive);
        }

        public void SnapToWindowSeat()
        {
            windowHop = false;
            SetState(CharacterState.Sit);
            if (modelAnimator != null && !IsPreviewing) { modelAnimator.Play(SeatedState, 0, 0); }
        }

        public void SetState(CharacterState state)
        {
            if (IsPerformingAction && state != (bodyActivity == CompanionActivity.SeatedPose ? CharacterState.Sit : CharacterState.Idle))
            { EndBodyActivity(false); }
            State = state;
            if (modelAnimator != null)
            {
                if (!IsPreviewing) { ApplyParameters(state); }
            }
            if (frameRateLimiter != null) { frameRateLimiter.SetActive(IsActive); }
        }

        private void ApplyParameters(CharacterState state)
        {
            modelAnimator.SetBool(WalkingId, state == CharacterState.Walk);
            modelAnimator.SetBool(DraggingId, state == CharacterState.Drag);
            modelAnimator.SetBool(FallingId, state == CharacterState.Fall);
            if (hasWindowHop) { modelAnimator.SetBool(WindowHopId, state == CharacterState.Fall && windowHop); }
            if (hasWindowLanding) { modelAnimator.SetBool(WindowLandingId, state == CharacterState.Idle && windowLanding); }
            modelAnimator.SetBool(SittingId, state == CharacterState.Sit);
            if (hasSeatedVariation) { modelAnimator.SetBool(SeatedVariationId, bodyActivity == CompanionActivity.SeatedPose); }
            AnimationClip drag = GetClip(AnimationSlot.Drag);
            modelAnimator.SetFloat(DragSpeedId, drag == profile.Drag && drag.name == "Jump_Loop" ? 0 : 1);
            if (hasWalkParameters)
            {
                modelAnimator.SetBool(WalkMirrorId, ActiveWalkSlot == AnimationSlot.WalkSide && !IsPreviewing && walkDirection < 0);
                modelAnimator.SetFloat(WalkSpeedId, ActiveWalkSlot == AnimationSlot.Walk ? 1 : 0.65f);
            }
        }

        private void OnDestroy()
        {
            if (runtimeController == null) { return; }
            if (Application.isPlaying) { Destroy(runtimeController); } else { DestroyImmediate(runtimeController); }
        }

        [ContextMenu("Preview Walk In Place")]
        private void PreviewWalk() { if (Application.isPlaying) { SetWalking(true); } }

        [ContextMenu("Preview Idle")]
        private void PreviewIdle() { if (Application.isPlaying) { SetWalking(false); } }
    }
}
