using DesktopBoni.Window;

namespace DesktopBoni.Core
{
    public sealed class DesktopControlState
    {
        public bool MenuOpen { get; private set; }
        public bool Hidden { get; private set; }
        public bool SettingsOpen { get; private set; }
        public bool ChatFocused { get; private set; }
        public void SetChatFocused(bool value) { ChatFocused = value; }
        public bool WalkingPaused { get; private set; }
        public bool LowQuality { get; private set; }
        public bool Pinned { get; private set; } = true;
        public bool MovementSuspended => MenuOpen || SettingsOpen || Hidden || ChatFocused;

        public DesktopControlState(bool lowQuality, bool walkingPaused = false, bool alwaysOnTop = true)
        {
            LowQuality = lowQuality;
            WalkingPaused = walkingPaused;
            Pinned = alwaysOnTop;
        }

        public void Apply(DesktopCommand command)
        {
            switch (command)
            {
                case DesktopCommand.ToggleMenu:
                    MenuOpen = Hidden || !MenuOpen;
                    Hidden = false;
                    break;
                case DesktopCommand.CloseMenu: MenuOpen = false; break;
                case DesktopCommand.OpenSettings: SettingsOpen = true; MenuOpen = false; Hidden = false; break;
                case DesktopCommand.CloseSettings: SettingsOpen = false; break;
                case DesktopCommand.ToggleWalk: WalkingPaused = !WalkingPaused; break;
                case DesktopCommand.ToggleQuality: LowQuality = !LowQuality; break;
                case DesktopCommand.TogglePin: Pinned = !Pinned; break;
                case DesktopCommand.Hide: Hidden = true; MenuOpen = false; SettingsOpen = false; break;
                case DesktopCommand.Recover: Hidden = false; MenuOpen = false; break;
            }
        }
    }
}
