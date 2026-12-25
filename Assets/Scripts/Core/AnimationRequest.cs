using DesktopBoni.Character;

namespace DesktopBoni.Core
{
    public readonly struct AnimationRequest
    {
        public enum Operation { Select, Reset, Preview, StopPreview, Import, Flip }
        public Operation Kind { get; }
        public AnimationSlot Slot { get; }
        public string Id { get; }
        public AnimationRequest(Operation kind, AnimationSlot slot, string id = null) { Kind = kind; Slot = slot; Id = id; }
    }
}
