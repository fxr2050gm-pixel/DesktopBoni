using DesktopBoni.Config;
using DesktopBoni.Window;
using UniVRM10;
using UnityEngine;

namespace DesktopBoni.Character
{
    // Read the Animator pose first, add a small head offset, then let UniVRM apply eyes and expressions.
    [DefaultExecutionOrder(500)]
    [DisallowMultipleComponent]
    public sealed class CompanionBehavior : MonoBehaviour
    {
        [SerializeField] private LocalVrmLoader loader;
        [SerializeField] private DesktopMovement movement;
        [SerializeField] private CharacterAnimationController animationController;
        [SerializeField] private TransparentWindow desktopWindow;
        [SerializeField] private Camera viewCamera;
        private CompanionPreferences preferences = new CompanionPreferences();
        private Vrm10Instance model;
        private Transform head;
        private BlinkCycle blink;
        private bool suspended, hidden, paused, offsetApplied, combinedBlink;
        private Quaternion animatedHeadRotation;
        private Vector2 aim, lastPointer;
        private float pointerStill, headPatRemaining;
        private HeadPatReaction headPatReaction;
        private FacialProfile activeProfile;
        private FacialEmotionPlayer emotions;
        internal float MouthOpening { get; set; }
        private VRM10ObjectLookAt.LookAtTargetTypes previousLookAtType;
        private static readonly ExpressionKey BlinkKey = ExpressionKey.Blink;
        private static readonly ExpressionKey BlinkLeftKey = ExpressionKey.BlinkLeft;
        private static readonly ExpressionKey BlinkRightKey = ExpressionKey.BlinkRight;
        private ActivityDirector Director => movement != null ? movement.Activities : null;
        public IdleActivity Activity => Director == null ? IdleActivity.None
            : Director.Activity == CompanionActivity.Observe ? IdleActivity.Observe
            : Director.Activity == CompanionActivity.Smile ? IdleActivity.Smile
            : Director.IsBodyGesture ? IdleActivity.Motion : IdleActivity.None;

        public void Configure(CompanionPreferences value, bool stopMovement, bool isHidden, bool walkingPaused)
        {
            preferences = value;
            suspended = stopMovement; hidden = isHidden; paused = walkingPaused;
            if (suspended || paused || !value.ExpressionsEnabled) { headPatRemaining = 0; }
            if (suspended || paused || !value.AutonomyEnabled) { CancelActivity(); }
        }

        private void Start()
        {
            blink = new BlinkCycle(Random.Range);
            loader.Changed += BindModel;
            movement.HeadPatted += OnHeadPatted;
            BindModel();
        }

        private void OnHeadPatted()
        {
            if (!hidden && !suspended && !paused && preferences.ExpressionsEnabled && !animationController.IsPreviewing
                && loader.FacialPreview != null && !loader.FacialPreview.Active)
            {
                if (headPatReaction != null && headPatReaction.TryBegin(Time.unscaledTimeAsDouble, Random.value, out var expression))
                {
                    emotions.SetReaction(expression, Mathf.Max(.35f, activeProfile.Intensity(FacialEmotion.Happy)));
                    headPatRemaining = 2.2f;
                    Debug.Log("Caricia: " + expression.Name + "; enfriamiento de 5 s.", this);
                }
            }
        }

        private void BindModel()
        {
            if (model == loader.Instance) { return; }
            RestoreModel();
            model = loader.Instance;
            if (model == null) { return; }
            head = model.GetComponent<Animator>().GetBoneTransform(HumanBodyBones.Head);
            combinedBlink = model.Vrm.Expression.Blink != null && model.Vrm.Expression.Blink.MorphTargetBindings.Length > 0;
            previousLookAtType = model.LookAtTargetType;
            model.LookAtTargetType = VRM10ObjectLookAt.LookAtTargetTypes.YawPitchValue;
            aim = Vector2.zero; headPatRemaining = 0;
            headPatReaction = new HeadPatReaction(loader.Expressions.Entries);
            activeProfile = loader.FacialProfile;
            emotions = new FacialEmotionPlayer(model, activeProfile, loader.Expressions, loader.FacialCompatibility);
            pointerStill = 5;
            blink = new BlinkCycle(Random.Range);
            CancelActivity();
            Debug.Log($"Pulido conectado: parpadeo={(combinedBlink ? "combinado" : "por ojo")}; mirada y expresiones VRM; actividades en reposo.", this);
        }

        private void RestoreHead()
        {
            if (offsetApplied && head != null) { head.localRotation = animatedHeadRotation; }
            offsetApplied = false;
        }

        private void CancelActivity()
        {
            movement?.CancelActivity();
        }

        private void Update()
        {
            // Remove our previous offset before Mecanim evaluates the next pose. This prevents accumulation with sparse clips.
            RestoreHead();
        }

        private void LateUpdate()
        {
            if (model == null || head == null) { return; }
            if (hidden) { emotions?.SetMouth(0); return; }
            if (loader.FacialPreview != null && loader.FacialPreview.Active)
            {
                if (animationController.IsPreviewing) { loader.FacialPreview.Stop(); }
                else { headPatRemaining = 0; loader.FacialPreview.Apply(); return; }
            }
            if (animationController.IsPreviewing)
            {
                headPatRemaining = 0; emotions?.Clear();
                model.Runtime.Expression.SetWeight(BlinkKey, 0); model.Runtime.Expression.SetWeight(BlinkLeftKey, 0); model.Runtime.Expression.SetWeight(BlinkRightKey, 0);
                blink.Tick(0, false); model.Runtime.LookAt.SetYawPitchManually(0, 0); return;
            }
            if (activeProfile != loader.FacialProfile)
            {
                emotions?.Clear(); headPatRemaining = 0; activeProfile = loader.FacialProfile;
                emotions = new FacialEmotionPlayer(model, activeProfile, loader.Expressions, loader.FacialCompatibility);
            }
            float seconds = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            CharacterState state = movement.State;
            float happyTarget = Activity == IdleActivity.Smile ? Mathf.Sin(Director.Progress * Mathf.PI)
                : Activity == IdleActivity.Motion ? .15f / .35f : 0;
            if (state == CharacterState.Drag || state == CharacterState.Fall) { headPatRemaining = 0; }
            headPatRemaining = Mathf.Max(0, headPatRemaining - seconds);
            if (headPatRemaining > 0) { happyTarget = 0; }
            bool expressionAllowed = preferences.ExpressionsEnabled && !suspended;
            emotions.Tick(seconds, expressionAllowed ? happyTarget : 0,
                expressionAllowed && state == CharacterState.Sit ? 1 : 0,
                expressionAllowed && state == CharacterState.Drag ? 1
                : expressionAllowed && state == CharacterState.Fall ? .4f : 0,
                expressionAllowed && headPatRemaining > 0 ? 1 : 0);
            emotions.SetMouth(MouthOpening);
            bool resting = state == CharacterState.Idle || state == CharacterState.Sit;
            bool canGaze = resting && Activity != IdleActivity.Motion;
            Vector2 target = Vector2.zero;
            if (desktopWindow.TryGetClientPointer(out Vector2 pointer, out Vector2 size))
            {
                pointerStill = (pointer - lastPointer).sqrMagnitude > 4 ? 0 : pointerStill + seconds;
                lastPointer = pointer;
                if (preferences.GazeEnabled && canGaze && !suspended && pointerStill < 4)
                {
                    Vector3 viewport = viewCamera.WorldToViewportPoint(head.position);
                    target = GazeMath.FromClientPoint(pointer, new Vector2(viewport.x * size.x, (1 - viewport.y) * size.y), size);
                }
            }
            float tilt = 0;
            if (Activity == IdleActivity.Observe && resting && !suspended)
            {
                float progress = Director.Progress;
                float envelope = Mathf.Sin(progress * Mathf.PI);
                target = new Vector2(Mathf.Sin(progress * Mathf.PI * 2) * 0.65f, envelope * 0.18f);
                tilt = envelope * 3;
            }
            target *= emotions.EyeLookMultiplier;
            tilt *= emotions.HeadLookMultiplier;
            aim = Vector2.Lerp(aim, target, 1 - Mathf.Exp(-5 * seconds));
            if (canGaze && !suspended)
            {
                animatedHeadRotation = head.localRotation;
                Quaternion animatedWorldRotation = head.rotation;
                head.rotation = Quaternion.AngleAxis(-aim.x * 10 * emotions.HeadLookMultiplier, viewCamera.transform.up)
                    * Quaternion.AngleAxis(aim.y * 7 * emotions.HeadLookMultiplier, viewCamera.transform.right)
                    * Quaternion.AngleAxis(tilt, viewCamera.transform.forward) * animatedWorldRotation;
                offsetApplied = true;
            }
            Transform origin = model.Runtime.LookAt.LookAtOriginTransform;
            float horizontalSign = Vector3.Dot(origin.right, viewCamera.transform.right) >= 0 ? 1 : -1;
            float verticalSign = Vector3.Dot(origin.up, viewCamera.transform.up) >= 0 ? 1 : -1;
            model.Runtime.LookAt.SetYawPitchManually(canGaze && !suspended ? aim.x * 30 * horizontalSign * emotions.EyeLookMultiplier : 0,
                canGaze && !suspended ? aim.y * 20 * verticalSign * emotions.EyeLookMultiplier : 0);

            float blinkWeight = blink.Tick(seconds, preferences.BlinkEnabled && emotions.AllowBlink);
            if (combinedBlink) { model.Runtime.Expression.SetWeight(BlinkKey, blinkWeight); }
            else
            {
                model.Runtime.Expression.SetWeight(BlinkLeftKey, blinkWeight);
                model.Runtime.Expression.SetWeight(BlinkRightKey, blinkWeight);
            }

        }

        private void RestoreModel()
        {
            RestoreHead(); CancelActivity(); headPatRemaining = 0;
            if (model == null) { return; }
            model.Runtime.Expression.SetWeight(BlinkKey, 0);
            model.Runtime.Expression.SetWeight(BlinkLeftKey, 0);
            model.Runtime.Expression.SetWeight(BlinkRightKey, 0);
            emotions?.Clear();
            model.Runtime.LookAt.SetYawPitchManually(0, 0);
            model.LookAtTargetType = previousLookAtType;
        }

        private void OnDisable()
        {
            loader?.FacialPreview?.Stop();
            if (loader != null) { loader.Changed -= BindModel; }
            if (movement != null) { movement.HeadPatted -= OnHeadPatted; }
            RestoreModel(); model = null; head = null;
        }
    }
}
