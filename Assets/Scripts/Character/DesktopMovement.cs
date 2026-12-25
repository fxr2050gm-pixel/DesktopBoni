using System;
using DesktopBoni.Window;
using UnityEngine;

namespace DesktopBoni.Character
{
    [DefaultExecutionOrder(-100)]
    [DisallowMultipleComponent]
    public sealed class DesktopMovement : MonoBehaviour
    {
        [SerializeField] private TransparentWindow desktopWindow;
        [SerializeField] private Camera viewCamera;
        [SerializeField] private LocalVrmLoader loader;
        [SerializeField] private CharacterAnimationController animationController;
        [SerializeField, Min(1)] private float walkSpeed = 80;
        [SerializeField, Min(1)] private float gravity = 1500;
        [SerializeField] private Vector2 idleSeconds = new Vector2(4, 9);
        [SerializeField] private Vector2 walkSeconds = new Vector2(2, 5);
        [SerializeField, Range(0, 0.15f)] private float seatContactOffset = 0.04f;
        private CharacterMotion motion;
        private readonly DesktopBoni.Input.DragGesture dragGesture = new DesktopBoni.Input.DragGesture();
        private readonly DesktopBoni.Input.HeadPatGesture headPat = new DesktopBoni.Input.HeadPatGesture();
        private Transform headBone, neckBone;
        public event Action HeadPatted;
        public event Action Interacted;
        public event Action AutonomousWindowSeated;
        public event Action FloorRestStarted;
        public event Action AutonomousWindowLanded;
        public event Action RecoveredFromLostSeat;
        public event Action LandedOnAnotherMonitor;
        public event Action WaveStarted;
        private bool fallingFromLostSeat;
        private long dragOriginMonitor, dropDestinationMonitor;
        private Vector2 footUv;
        private Vector3 feetOffset;
        private Vector3 initialPosition;
        private Quaternion initialRotation;
        private float cameraDistance;
        private float halfWidthWorld;
        private float heightWorld;
        private CharacterState presentedState = (CharacterState)(-1);
        private bool previewOnly;
        private bool inputTest;
        private DesktopFrame presentationFrame;
        private bool presentFrame;
        private bool walkingPaused;
        private bool spontaneousWalking = true;
        public void SetAutonomy(bool value) { spontaneousWalking = value; }
        private bool gazeEnabled = true, expressionsEnabled = true;
        public ActivityDirector Activities { get; private set; }
        public void SetActivityOptions(bool gaze, bool expressions) { gazeEnabled = gaze; expressionsEnabled = expressions; }
        public void CancelActivity()
        {
            Activities?.Cancel();
            motion?.CancelWindowVisit();
            animationController?.StopIdleVariation();
            fallingFromLostSeat = false;
            dropDestinationMonitor = 0;
        }
        private bool suspended;
        private bool recoveryRequested;
        private float characterScale = 1;
        private float baseCameraSize, baseCameraBottom;
        private float originalCameraSize, originalCameraBottom, originalCameraX;
        private int modelRevision;
        public void PrepareModelChange() { transform.rotation = initialRotation; }

        public void ConfigurePresentation(float scale, float speed)
        {
            walkSpeed = speed;
            motion?.SetWalkSpeed(speed);
            if (Mathf.Approximately(characterScale, scale)) { return; }
            characterScale = scale;
            if (baseCameraSize > 0) { ApplyScale(); }
        }

        private void ApplyScale()
        {
            viewCamera.orthographicSize = baseCameraSize / characterScale;
            Vector3 position = viewCamera.transform.position;
            position.y = baseCameraBottom + viewCamera.orthographicSize;
            viewCamera.transform.position = position;
            motion = null;
            recoveryRequested = true;
        }

        public CharacterState State => motion?.State ?? CharacterState.Idle;
        public Vector2 DesktopAnchor => motion == null ? Vector2.zero : new Vector2(motion.X, motion.Y);
        public bool HasDesktopAnchor => motion != null;

        public void SetControls(bool pauseWalking, bool suspendMovement)
        {
            walkingPaused = pauseWalking;
            suspended = suspendMovement;
            if (walkingPaused || suspended) { CancelActivity(); }
            if (!suspended || motion == null) { return; }
            dragGesture.Cancel(); headPat.Reset();
            desktopWindow.EndDragCapture();
            if (motion.State == CharacterState.Drag) { motion.ReleaseDrag(); }
            motion.Tick(0, false);
            if (animationController != null)
            {
                animationController.SetWindowAnimations(false, false);
                animationController.SetState(motion.State);
            }
        }

        public void ReturnToTaskbar() { recoveryRequested = true; }

        private void Start()
        {
            Activities = new ActivityDirector(UnityEngine.Random.Range, Mathf.Max(0.1f, idleSeconds.x), Mathf.Max(idleSeconds.x, idleSeconds.y));
            initialPosition = transform.position;
            initialRotation = transform.rotation;
            baseCameraSize = viewCamera.orthographicSize;
            baseCameraBottom = viewCamera.transform.position.y - baseCameraSize;
            originalCameraSize = baseCameraSize;
            originalCameraBottom = baseCameraBottom;
            originalCameraX = viewCamera.transform.position.x;
            previewOnly = Array.IndexOf(Environment.GetCommandLineArgs(), "-desktopBoniPreviewWalk") >= 0;
            inputTest = Array.IndexOf(Environment.GetCommandLineArgs(), "-desktopBoniInputTest") >= 0;
        }

        private void Update()
        {
            presentFrame = false;
            if (loader != null && loader.IsLoaded && modelRevision != loader.Revision)
            {
                modelRevision = loader.Revision;
                headPat.Reset();
                Animator avatar = loader.Instance.GetComponent<Animator>();
                headBone = avatar.GetBoneTransform(HumanBodyBones.Head);
                neckBone = avatar.GetBoneTransform(HumanBodyBones.Neck);
                if (loader.IsDefaultModel)
                {
                    baseCameraSize = originalCameraSize;
                    baseCameraBottom = originalCameraBottom;
                    Vector3 position = viewCamera.transform.position;
                    position.x = originalCameraX;
                    viewCamera.transform.position = position;
                }
                else
                {
                    Bounds model = loader.ModelBounds;
                    baseCameraSize = Mathf.Max(model.size.y / 0.72f, model.size.x / (viewCamera.aspect * 0.78f)) / 2;
                    baseCameraBottom = model.min.y - baseCameraSize * 0.12f;
                    Vector3 position = viewCamera.transform.position;
                    position.x = model.center.x;
                    viewCamera.transform.position = position;
                }
                transform.rotation = initialRotation;
                ApplyScale();
                presentedState = (CharacterState)(-1);
            }
            if (previewOnly || suspended || desktopWindow == null || viewCamera == null || loader == null || !loader.IsLoaded || loader.IsLoading)
            { headPat.Reset(); CancelActivity(); return; }
            if (recoveryRequested) { desktopWindow.RecoverDesktopWindow(); }
            if (!desktopWindow.TryReadDesktopFrame(State == CharacterState.Drag, out DesktopFrame frame)) { headPat.Reset(); return; }
            if (frame.Window.width <= 0 || frame.Window.height <= 0) { headPat.Reset(); return; }
            if (motion == null) { Initialize(frame); }
            motion.SetLimits(GetLimits(frame));
            if (recoveryRequested)
            {
                motion.ReturnToFloor(frame.Window.x + footUv.x * frame.Window.width);
                fallingFromLostSeat = false;
                dropDestinationMonitor = 0;
                recoveryRequested = false;
                presentedState = (CharacterState)(-1);
            }
            float pixelsPerUnit = PixelsPerUnit(frame);
            long? previousSupport = motion.SupportId;
            motion.SetPlatforms(desktopWindow.Platforms, SeatHeightWorld() * pixelsPerUnit,
                Mathf.Max(12, halfWidthWorld * pixelsPerUnit * 0.25f),
                frame.WorkArea.yMin + heightWorld * pixelsPerUnit * 0.6f + 8);
            if (previousSupport.HasValue && motion.State == CharacterState.Fall)
            {
                fallingFromLostSeat = !walkingPaused && !animationController.IsPreviewing
                    && desktopWindow.IsPlatformMinimizedOrClosed(previousSupport.Value);
            }
            if (frame.Pressed)
            {
                Interacted?.Invoke();
                dragGesture.Press(frame.PressPosition.x, frame.PressPosition.y,
                    frame.Window.x + footUv.x * frame.Window.width, frame.Window.y + footUv.y * frame.Window.height);
            }
            if (dragGesture.TryStart(frame.Pointer.x, frame.Pointer.y, frame.Held, frame.Released, frame.Cancelled))
            {
                fallingFromLostSeat = false;
                dropDestinationMonitor = 0;
                dragOriginMonitor = frame.MonitorId;
                if (desktopWindow.IsSimulation) { motion.BeginDrag(dragGesture.PressX, dragGesture.PressY); }
                else
                {
                    motion.BeginDrag(dragGesture.PressX, dragGesture.PressY, dragGesture.OriginX, dragGesture.OriginY);
                }
            }
            bool onHead = (frame.Pressed || frame.Released) && IsHeadPoint(frame, frame.Pressed ? frame.PressPosition : frame.Pointer);
            if (frame.Pressed && frame.Released)
            { onHead &= IsHeadPoint(frame, frame.Pointer) && (frame.Pointer - frame.PressPosition).sqrMagnitude < 36; }
            bool headAllowed = motion.State != CharacterState.Drag && motion.State != CharacterState.Fall
                && !walkingPaused && !animationController.IsPreviewing;
            if (headPat.Tick(Mathf.Min(Time.unscaledDeltaTime, .1f), frame.Pressed, frame.Held, frame.Released,
                frame.Cancelled || !headAllowed, onHead, frame.Pointer.x, frame.Pointer.y)) { HeadPatted?.Invoke(); }
            if (motion.State == CharacterState.Drag)
            {
                motion.DragTo(frame.Pointer.x, frame.Pointer.y);
                if (frame.Released || frame.Cancelled || !frame.Held)
                {
                    if (frame.Released && !frame.Cancelled && dragOriginMonitor != 0 && frame.MonitorId != dragOriginMonitor)
                    { dropDestinationMonitor = frame.MonitorId; }
                    motion.ReleaseDrag();
                    desktopWindow.EndDragCapture();
                }
            }
            float seconds = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            motion.SetWalkVariants(spontaneousWalking && animationController != null && animationController.CanWalkBackward,
                spontaneousWalking && animationController != null && animationController.CanWalkSide);
            bool hovered = desktopWindow.IsPointerOverCharacter;
            bool permitted = !inputTest && !walkingPaused && (animationController == null || !animationController.IsPreviewing);
            // Apply a physical interruption before stopping a pose, so it blends directly to Drag/Fall.
            if (animationController != null && animationController.State != motion.State)
            { animationController.SetState(motion.State); }
            var context = new ActivityContext(motion.State, motion.HasWalkPlan, permitted, hovered, spontaneousWalking,
                gazeEnabled, expressionsEnabled, animationController != null ? animationController.OtherIdleVariationDuration : 0, motion.CanWalk,
                animationController != null ? animationController.FidgetDuration : 0,
                animationController != null && animationController.HasStandingPose,
                motion.SupportId.HasValue && animationController != null && animationController.HasSeatedPose,
                animationController != null ? animationController.WaveDuration : 0,
                animationController != null ? animationController.FloorRestDuration : 0,
                permitted && spontaneousWalking && !hovered && !motion.IsVisitingWindow
                    && Activities.IsChoosing(seconds) && motion.CanVisitWindow);
            // Once chosen, the approach, hop and timed seat belong to the physical motion.
            if ((motion.IsVisitingWindow || motion.IsLeavingWindow) && (!spontaneousWalking || !permitted)) { CancelActivity(); }
            bool started = !motion.IsVisitingWindow && !motion.IsLeavingWindow && Activities.Tick(seconds, context);
            if (!Activities.IsBodyGesture) { animationController?.StopIdleVariation(); }
            if (started)
            {
                if (Activities.Activity == CompanionActivity.Walk && !motion.BeginAutonomousWalk()) { CancelActivity(); }
                else if (Activities.Activity == CompanionActivity.WindowVisit && !motion.BeginWindowVisit()) { CancelActivity(); }
                else if (Activities.IsBodyGesture && (animationController == null || !animationController.PlayBodyActivity(Activities.Activity)))
                { CancelActivity(); }
                else
                {
                    if (Activities.Activity == CompanionActivity.FloorRest) { FloorRestStarted?.Invoke(); }
                    if (Activities.Activity == CompanionActivity.Wave) { WaveStarted?.Invoke(); }
                    Debug.Log("Actividad dirigida: " + Activities.Activity + ".", this);
                }
            }
            bool wasHopping = motion.IsHoppingToWindow;
            bool wasLanding = motion.IsLandingFromWindow;
            motion.Tick(seconds, !inputTest && !walkingPaused,
                hovered || Activities.IsGesture || animationController != null && animationController.IsPreviewing, selectNextWalk: false);
            if (!motion.IsVisitingWindow && Activities.Activity == CompanionActivity.WindowVisit) { Activities.Cancel(); }
            if (wasHopping && motion.State == CharacterState.Sit)
            {
                animationController?.SnapToWindowSeat();
                AutonomousWindowSeated?.Invoke();
            }
            else { animationController?.SetWindowAnimations(motion.IsHoppingToWindow || motion.IsHoppingOffWindow, motion.IsLandingFromWindow); }
            if (!wasLanding && motion.IsLandingFromWindow) { AutonomousWindowLanded?.Invoke(); }
            if (fallingFromLostSeat && (motion.State == CharacterState.Idle || motion.State == CharacterState.Sit))
            {
                fallingFromLostSeat = false;
                RecoveredFromLostSeat?.Invoke();
            }
            if (dropDestinationMonitor != 0 && (motion.State == CharacterState.Idle || motion.State == CharacterState.Sit))
            {
                bool reachedDestination = dropDestinationMonitor == frame.MonitorId;
                dropDestinationMonitor = 0;
                if (reachedDestination) { LandedOnAnotherMonitor?.Invoke(); }
            }
            presentationFrame = frame;
            presentFrame = true;
            animationController?.ConfigureWalk(motion.Style, motion.Direction);
            float yaw = motion.FacingYaw;
            transform.rotation = Quaternion.Slerp(transform.rotation, initialRotation * Quaternion.Euler(0, yaw, 0), 1 - Mathf.Exp(-12 * seconds));
            if (presentedState == motion.State) { return; }
            presentedState = motion.State;
            if (animationController != null && animationController.State != motion.State) { animationController.SetState(motion.State); }
            Debug.Log($"Movimiento: {motion.State}; estilo={motion.Style}; ancla=({motion.X:F0}, {motion.Y:F0}); soporte={motion.SupportId}; ventana=({frame.Window.x}, {frame.Window.y}).", this);
            if (inputTest && motion.State == CharacterState.Fall)
            {
                Debug.Log($"Apoyo: altura de pelvis={SeatHeightWorld() * pixelsPerUnit:F0}; borde mínimo={frame.WorkArea.yMin + heightWorld * pixelsPerUnit * 0.6f + 8:F0}.", this);
                var surfaces = desktopWindow.Platforms;
                for (int index = 0; index < Mathf.Min(8, surfaces.Count); index++)
                {
                    DesktopPlatform surface = surfaces[index];
                    Debug.Log($"Borde: X={surface.Left:F0}..{surface.Right:F0}; Y={surface.Top:F0}.", this);
                }
            }
        }

        private bool IsHeadPoint(DesktopFrame frame, Vector2 point)
        {
            if (headBone == null) { return false; }
            float radius = neckBone != null ? Vector3.Distance(headBone.position, neckBone.position) * .9f : heightWorld * .075f;
            radius = Mathf.Clamp(radius, heightWorld * .045f, heightWorld * .13f);
            Vector3 center = viewCamera.WorldToViewportPoint(headBone.position + viewCamera.transform.up * radius * .5f);
            if (center.z <= 0) { return false; }
            float px = (point.x - frame.Window.x) / frame.Window.width;
            float py = 1 - (point.y - frame.Window.y) / frame.Window.height;
            float rx = radius / (2 * viewCamera.orthographicSize * viewCamera.aspect);
            float ry = radius * 1.2f / (2 * viewCamera.orthographicSize);
            return Mathf.Pow((px - center.x) / rx, 2) + Mathf.Pow((py - center.y) / ry, 2) <= 1;
        }

        private void LateUpdate()
        {
            if (!presentFrame || motion == null) { return; }
            DesktopFrame frame = presentationFrame;
            // Mecanim has evaluated the current pose. Anchor its pelvis to the edge
            // throughout the blend into Sit, rather than anchoring the dangling feet.
            float seatOffset = motion.State == CharacterState.Sit ? SeatHeightWorld() * PixelsPerUnit(frame) : 0;
            if (desktopWindow.IsSimulation)
            {
                Vector3 feet = viewCamera.ScreenToWorldPoint(new Vector3(motion.X, frame.Window.height - motion.Y - seatOffset, cameraDistance));
                transform.position = feet - feetOffset;
            }
            else
            {
                desktopWindow.MoveDesktopWindow(new Vector2(motion.X - footUv.x * frame.Window.width,
                    motion.Y - footUv.y * frame.Window.height + seatOffset));
            }
        }

        private float SeatHeightWorld()
        {
            if (animationController != null && animationController.TryGetSeatPosition(out Vector3 seat))
            {
                return Mathf.Clamp(seat.y - transform.position.y - feetOffset.y - seatContactOffset, 0, heightWorld);
            }
            return heightWorld * 0.5f;
        }

        private float PixelsPerUnit(DesktopFrame frame) => frame.Window.height / (2 * Mathf.Max(0.01f, viewCamera.orthographicSize));

        private void Initialize(DesktopFrame frame)
        {
            dragGesture.Cancel();
            Bounds bounds = loader.ModelBounds;
            Vector3 feet = new Vector3(transform.position.x, bounds.min.y, transform.position.z);
            Vector3 viewport = viewCamera.WorldToViewportPoint(feet);
            footUv = new Vector2(viewport.x, 1 - viewport.y);
            feetOffset = feet - transform.position;
            cameraDistance = viewCamera.WorldToScreenPoint(feet).z;
            halfWidthWorld = Mathf.Max(0.1f, bounds.extents.x);
            heightWorld = Mathf.Max(0.5f, bounds.size.y);
            MotionLimits limits = GetLimits(frame);
            float startX = desktopWindow.IsSimulation ? viewport.x * frame.Window.width
                : frame.Window.x + footUv.x * frame.Window.width;
            motion = new CharacterMotion(limits, startX, Mathf.Max(1, walkSpeed), Mathf.Max(1, gravity),
                UnityEngine.Random.Range, Mathf.Max(0.1f, idleSeconds.x), Mathf.Max(idleSeconds.x, idleSeconds.y),
                Mathf.Max(0.1f, walkSeconds.x), Mathf.Max(walkSeconds.x, walkSeconds.y));
            CancelActivity();
        }

        private MotionLimits GetLimits(DesktopFrame frame)
        {
            float pixelsPerUnit = PixelsPerUnit(frame);
            float halfWidth = Mathf.Min(frame.WorkArea.width * 0.45f, halfWidthWorld * pixelsPerUnit + 8);
            float height = Mathf.Min(frame.WorkArea.height - 4, heightWorld * pixelsPerUnit + 8);
            return new MotionLimits(frame.WorkArea.xMin + halfWidth, frame.WorkArea.xMax - halfWidth,
                frame.WorkArea.yMin + height, frame.WorkArea.yMax - (desktopWindow.IsSimulation ? 8 : 0));
        }

        private void OnDisable()
        {
            CancelActivity();
            dragGesture.Cancel();
            if (desktopWindow != null) { desktopWindow.EndDragCapture(); }
            if (motion == null) { return; }
            motion.ReleaseDrag();
            if (animationController != null) { animationController.SetState(CharacterState.Idle); }
            transform.rotation = initialRotation;
            if (desktopWindow != null && desktopWindow.IsSimulation) { transform.position = initialPosition; }
        }
    }
}
