using System;
using DesktopBoni.Character;

namespace DesktopBoni.Core
{
    public sealed class AnimationSettingsView
    {
        public static readonly string[] SlotNames = { "Reposo de pie", "Caminar", "Al arrastrar", "Caer", "Sentado sobre ventanas", "Gesto de reposo", "Retroceder", "Pasos laterales" };
        public static readonly string[] SlotStates = { "Idle", "Walk", "Drag", "Fall", "Sit", "IdleVariation", "Walk", "Walk" };
        public AnimationSlot SelectedSlot { get; set; }
        public bool Busy { get; set; }
        public bool Previewing { get; set; }
        public string[] ClipIds { get; set; } = Array.Empty<string>();
        public string[] ClipLabels { get; set; } = Array.Empty<string>();
        public string[] CurrentLabels { get; } = new string[SlotNames.Length];
        public bool[] Flipped { get; } = new bool[SlotNames.Length];
        public bool CanFlip => true;
        public Action<AnimationRequest> Enqueue { get; set; }
        public string CurrentLabel => CurrentLabels[(int)SelectedSlot] ?? "Original";
        public void Request(AnimationRequest.Operation kind, string id = null) => Enqueue?.Invoke(new AnimationRequest(kind, SelectedSlot, id));
    }
}
