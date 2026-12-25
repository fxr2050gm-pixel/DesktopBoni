namespace DesktopBoni.Character
{
    public readonly struct ActivityContext
    {
        public CharacterState State { get; }
        public bool WalkPlanned { get; }
        public bool Permitted { get; }
        public bool Hovered { get; }
        public bool AutonomyEnabled { get; }
        public bool GazeEnabled { get; }
        public bool ExpressionsEnabled { get; }
        public float MotionDuration { get; }
        public bool CanWalk { get; }
        public float FidgetDuration { get; }
        public bool HasStandingPose { get; }
        public bool HasSeatedPose { get; }
        public float WaveDuration { get; }
        public float FloorRestDuration { get; }
        public bool CanVisitWindow { get; }

        public ActivityContext(CharacterState state, bool walkPlanned = false,
            bool permitted = true, bool hovered = false, bool autonomyEnabled = true,
            bool gazeEnabled = true, bool expressionsEnabled = true, float motionDuration = 0, bool canWalk = true,
            float fidgetDuration = 0, bool hasStandingPose = false, bool hasSeatedPose = false,
            float waveDuration = 0, float floorRestDuration = 0, bool canVisitWindow = false)
        {
            State = state; WalkPlanned = walkPlanned; Permitted = permitted; Hovered = hovered;
            AutonomyEnabled = autonomyEnabled; GazeEnabled = gazeEnabled; ExpressionsEnabled = expressionsEnabled;
            MotionDuration = motionDuration; CanWalk = canWalk;
            FidgetDuration = fidgetDuration;
            HasStandingPose = hasStandingPose;
            HasSeatedPose = hasSeatedPose;
            WaveDuration = waveDuration;
            FloorRestDuration = floorRestDuration;
            CanVisitWindow = canVisitWindow;
        }
    }
}
