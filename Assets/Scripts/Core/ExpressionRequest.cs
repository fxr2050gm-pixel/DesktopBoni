namespace DesktopBoni.Core
{
    public readonly struct ExpressionRequest
    {
        public enum Operation { Select, Preview, Stop, Intensity, Emotion, Assign, Unassign }
        public Operation Kind { get; }
        public int Revision { get; }
        public int Value { get; }
        public ExpressionRequest(Operation kind, int revision, int value) { Kind = kind; Revision = revision; Value = value; }
    }
}
