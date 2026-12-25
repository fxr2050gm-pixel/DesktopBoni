namespace DesktopBoni.Window
{
    public sealed class ClickThroughPolicy
    {
        private bool wasButtonDown;
        private bool capturedPress;

        public bool Evaluate(byte alpha, byte threshold, bool hasValidSample, bool isButtonDown, bool inputProtected = false)
        {
            if (inputProtected)
            {
                capturedPress = false;
                wasButtonDown = isButtonDown;
                return true;
            }

            bool isOpaque = hasValidSample && alpha >= threshold;
            if (isButtonDown && !wasButtonDown)
            {
                capturedPress = isOpaque;
            }
            if (!isButtonDown)
            {
                capturedPress = false;
            }

            wasButtonDown = isButtonDown;
            // Preserve the owner of a press until release, including presses on windows behind us.
            return isButtonDown ? !capturedPress : !isOpaque;
        }
    }
}
