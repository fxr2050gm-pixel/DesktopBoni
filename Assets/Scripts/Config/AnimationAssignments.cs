using System;
using DesktopBoni.Character;
using UnityEngine;

namespace DesktopBoni.Config
{
    [Serializable]
    public sealed class AnimationAssignments
    {
        [SerializeField] private string idle = "", walk = "", drag = "", fall = "", sit = "", idleVariation = "";
        [SerializeField] private bool idleFlipped, walkFlipped, dragFlipped, fallFlipped, sitFlipped, variationFlipped;
        [SerializeField] private string walkBackward = "", walkSide = "";
        [SerializeField] private bool backwardFlipped, sideFlipped;
        public bool IsFlipped(AnimationSlot slot)
        {
            switch (slot)
            {
                case AnimationSlot.Idle: return idleFlipped;
                case AnimationSlot.Walk: return walkFlipped;
                case AnimationSlot.Drag: return dragFlipped;
                case AnimationSlot.Fall: return fallFlipped;
                case AnimationSlot.Sit: return sitFlipped;
                case AnimationSlot.WalkBackward: return backwardFlipped;
                case AnimationSlot.WalkSide: return sideFlipped;
                default: return variationFlipped;
            }
        }
        private AnimationAssignments Copy() => (AnimationAssignments)MemberwiseClone();
        public AnimationAssignments WithFlipped(AnimationSlot slot, bool value)
        {
            var copy = Copy();
            switch (slot)
            {
                case AnimationSlot.Idle: copy.idleFlipped = value; break;
                case AnimationSlot.Walk: copy.walkFlipped = value; break;
                case AnimationSlot.Drag: copy.dragFlipped = value; break;
                case AnimationSlot.Fall: copy.fallFlipped = value; break;
                case AnimationSlot.Sit: copy.sitFlipped = value; break;
                case AnimationSlot.IdleVariation: copy.variationFlipped = value; break;
                case AnimationSlot.WalkBackward: copy.backwardFlipped = value; break;
                case AnimationSlot.WalkSide: copy.sideFlipped = value; break;
                default: throw new ArgumentOutOfRangeException(nameof(slot));
            }
            return copy;
        }
        public string Get(AnimationSlot slot)
        {
            switch (slot)
            {
                case AnimationSlot.Idle: return idle ?? "";
                case AnimationSlot.Walk: return walk ?? "";
                case AnimationSlot.Drag: return drag ?? "";
                case AnimationSlot.Fall: return fall ?? "";
                case AnimationSlot.Sit: return sit ?? "";
                case AnimationSlot.WalkBackward: return walkBackward ?? "";
                case AnimationSlot.WalkSide: return walkSide ?? "";
                default: return idleVariation ?? "";
            }
        }
        public AnimationAssignments With(AnimationSlot slot, string id)
        {
            var copy = WithFlipped(slot, false);
            switch (slot)
            {
                case AnimationSlot.Idle: copy.idle = id; break;
                case AnimationSlot.Walk: copy.walk = id; break;
                case AnimationSlot.Drag: copy.drag = id; break;
                case AnimationSlot.Fall: copy.fall = id; break;
                case AnimationSlot.Sit: copy.sit = id; break;
                case AnimationSlot.IdleVariation: copy.idleVariation = id; break;
                case AnimationSlot.WalkBackward: copy.walkBackward = id; break;
                case AnimationSlot.WalkSide: copy.walkSide = id; break;
                default: throw new ArgumentOutOfRangeException(nameof(slot));
            }
            return copy;
        }
    }
}
