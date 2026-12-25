using UnityEngine;

namespace DesktopBoni.Character
{
    [CreateAssetMenu(menuName = "Desktop Boni/Animation Profile")]
    public sealed class CharacterAnimationProfile : ScriptableObject
    {
        [SerializeField] private AnimationClip idle;
        [SerializeField] private AnimationClip walk;
        [SerializeField] private AnimationClip drag;
        [SerializeField] private AnimationClip fall;
        [SerializeField] private AnimationClip sit;
        [SerializeField] private AnimationClip idleVariation;
        public AnimationClip Idle => idle;
        public AnimationClip Walk => walk;
        public AnimationClip Drag => drag;
        public AnimationClip Fall => fall;
        public AnimationClip Sit => sit;
        public AnimationClip IdleVariation => idleVariation;
    }
}
