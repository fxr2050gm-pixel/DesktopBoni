using System;

namespace DesktopBoni.Character
{
    // Owns activity admission and timing. Physics remains authoritative for walks, falls and support.
    public sealed class ActivityDirector
    {
        private readonly Func<float, float, float> random;
        private readonly float restMinimum, restMaximum;
        private readonly float[] cooldowns = new float[(int)CompanionActivity.WindowVisit + 1];
        private float wait, remaining, duration;
        private CompanionActivity previous = CompanionActivity.Rest;
        private bool interrupted;
        private int gesturesSinceWalk;
        public CompanionActivity Activity { get; private set; }
        public bool IsGesture => Activity >= CompanionActivity.Observe && Activity != CompanionActivity.WindowVisit;
        public bool IsBodyGesture => IsGesture && Activity >= CompanionActivity.Motion;
        public bool IsChoosing(float seconds) => Activity != CompanionActivity.Walk && !IsGesture && wait <= seconds;
        public float Progress => IsGesture ? Math.Max(0, Math.Min(1, 1 - remaining / duration)) : 0;

        public ActivityDirector(Func<float, float, float> randomRange, float restMinimum = 4, float restMaximum = 9)
        {
            if (restMinimum <= 0 || restMaximum < restMinimum || !IsFinite(restMinimum) || !IsFinite(restMaximum))
            { throw new ArgumentOutOfRangeException(nameof(restMinimum)); }
            random = randomRange ?? throw new ArgumentNullException(nameof(randomRange));
            this.restMinimum = restMinimum; this.restMaximum = restMaximum;
            Cancel();
        }

        public void Cancel()
        {
            Activity = CompanionActivity.Rest;
            remaining = duration = 0;
            wait = random(restMinimum, restMaximum);
        }

        // Returns true only when a new activity needs to be started by the Unity adapter.
        public bool Tick(float seconds, ActivityContext context)
        {
            if (!IsFinite(seconds) || seconds < 0) { throw new ArgumentOutOfRangeException(nameof(seconds)); }
            if (!context.Permitted || context.State == CharacterState.Drag || context.State == CharacterState.Fall
                || context.State == CharacterState.Interact)
            {
                if (!interrupted) { Cancel(); }
                interrupted = true;
                return false;
            }
            interrupted = false;
            if (context.Hovered && Activity != CompanionActivity.FloorRest)
            {
                if (IsGesture) { Cancel(); }
                return false;
            }
            for (int index = 0; index < cooldowns.Length; index++) { cooldowns[index] = Math.Max(0, cooldowns[index] - seconds); }
            if (context.WalkPlanned || context.State == CharacterState.Walk)
            {
                Activity = CompanionActivity.Walk;
                return false;
            }
            if (Activity == CompanionActivity.Walk || IsGesture && !Allowed(Activity, context))
            {
                Cancel();
                return false;
            }
            if (IsGesture)
            {
                remaining -= seconds;
                if (remaining <= 0) { Cancel(); }
                return false;
            }
            wait -= seconds;
            if (wait > 0) { return false; }
            CompanionActivity next = Choose(context);
            if (next == CompanionActivity.Rest) { return false; }
            Activity = previous = next;
            if (next == CompanionActivity.Walk) { gesturesSinceWalk = 0; return true; }
            if (next == CompanionActivity.WindowVisit)
            {
                gesturesSinceWalk = 0;
                cooldowns[(int)next] = 75;
                return true;
            }
            gesturesSinceWalk++;
            switch (next)
            {
                case CompanionActivity.Observe: duration = 3.5f; break;
                case CompanionActivity.Smile: duration = 2.6f; break;
                case CompanionActivity.Fidget: duration = Math.Max(1, Math.Min(12, context.FidgetDuration)); break;
                case CompanionActivity.StandingPose: duration = 3.5f; break;
                case CompanionActivity.SeatedPose: duration = 4.5f; break;
                case CompanionActivity.Wave: duration = context.WaveDuration; break;
                case CompanionActivity.FloorRest: duration = context.FloorRestDuration; break;
                default: duration = Math.Max(1, Math.Min(8, context.MotionDuration)); break;
            }
            remaining = duration;
            cooldowns[(int)next] = next == CompanionActivity.Observe ? 18
                : next == CompanionActivity.Smile ? 22 : next == CompanionActivity.Wave ? 60
                : next == CompanionActivity.FloorRest ? 90 : 35;
            return true;
        }

        private CompanionActivity Choose(ActivityContext context)
        {
            bool canWalk = Allowed(CompanionActivity.Walk, context);
            if (canWalk && gesturesSinceWalk >= 2)
            {
                return Weight(CompanionActivity.WindowVisit, context) > 0 && random(0, 1) < 0.45f
                    ? CompanionActivity.WindowVisit : CompanionActivity.Walk;
            }
            float total = 0;
            for (int index = 1; index < cooldowns.Length; index++) { total += Weight((CompanionActivity)index, context); }
            if (total <= 0) { return canWalk ? CompanionActivity.Walk : CompanionActivity.Rest; }
            float choice = random(0, total);
            CompanionActivity last = CompanionActivity.Rest;
            for (int index = 1; index < cooldowns.Length; index++)
            {
                CompanionActivity candidate = (CompanionActivity)index;
                float weight = Weight(candidate, context);
                if (weight <= 0) { continue; }
                last = candidate;
                choice -= weight;
                if (choice < 0) { return candidate; }
            }
            return last;
        }

        private float Weight(CompanionActivity activity, ActivityContext context)
        {
            if (activity == previous || cooldowns[(int)activity] > 0 || !Allowed(activity, context)) { return 0; }
            return activity == CompanionActivity.Walk ? 4
                : activity == CompanionActivity.Observe || activity == CompanionActivity.WindowVisit ? 2 : 1;
        }

        private static bool Allowed(CompanionActivity activity, ActivityContext context)
        {
            if (activity == CompanionActivity.Walk) { return context.State == CharacterState.Idle && context.CanWalk; }
            if (!context.AutonomyEnabled || context.State != CharacterState.Idle && context.State != CharacterState.Sit) { return false; }
            if (activity == CompanionActivity.Observe) { return context.GazeEnabled; }
            if (activity == CompanionActivity.Smile) { return context.ExpressionsEnabled; }
            if (activity == CompanionActivity.SeatedPose) { return context.State == CharacterState.Sit && context.HasSeatedPose; }
            if (context.State != CharacterState.Idle) { return false; }
            if (activity == CompanionActivity.WindowVisit) { return context.CanVisitWindow; }
            if (activity == CompanionActivity.StandingPose) { return context.HasStandingPose; }
            if (activity == CompanionActivity.FloorRest)
            { return IsFinite(context.FloorRestDuration) && context.FloorRestDuration > 0; }
            float seconds = activity == CompanionActivity.Fidget ? context.FidgetDuration
                : activity == CompanionActivity.Wave ? context.WaveDuration : context.MotionDuration;
            return IsFinite(seconds) && seconds > 0;
        }

        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
