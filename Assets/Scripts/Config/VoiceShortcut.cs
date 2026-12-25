namespace DesktopBoni.Config
{
    public static class VoiceShortcut
    {
        public const int ControlShift = 0x100;

        public static int FromKey(int key, bool control, bool shift)
        {
            if (key >= 112 && key <= 122 && !control && !shift) { return key; }
            if (control && shift && key >= 65 && key <= 90) { return ControlShift | key; }
            return 0;
        }

        public static int Validate(int value)
        {
            bool combo = (value & ControlShift) != 0;
            return FromKey(value & 255, combo, combo) == value ? value : 0;
        }

        public static string Label(int value) => Validate(value) == 0 ? "Sin asignar"
            : value < ControlShift ? "F" + (value - 111) : "Ctrl + Mayús + " + (char)(value & 255);

        public static bool Releases(int value, int key) => value != 0 &&
            (key == (value & 255) || (value >= ControlShift && (key == 16 || key == 17)));
    }
}
