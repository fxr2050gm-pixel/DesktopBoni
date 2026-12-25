using System;

namespace DesktopBoni.Core
{
    public sealed class SituationalDialogue
    {
        public enum Situation { Bored, WindowSeat, FloorRest, HeadPat, WindowLanding, SeatLost, MonitorDrop, Wave }

        private static readonly string[][] Lines =
        {
            new[] { "Mmm… voy a dar una vuelta.", "Veamos qué hay por acá.", "Me dieron ganas de estirar las piernas." },
            new[] { "Desde acá se está bien.", "Este borde es cómodo.", "Me quedo acá un ratito." },
            new[] { "Un descansito y sigo.", "Uf… qué bien se siente sentarse.", "Me tomo un ratito para descansar." },
            new[] { "Jeje, eso me gustó.", "¡Jeje!", "Qué linda caricia." },
            new[] { "¡Listo! Sigamos.", "¡Ya estoy abajo!", "Bueno, a seguir caminando." },
            new[] { "¡Eh, mi asiento!", "¡Mi asiento desapareció!", "Uy, se me fue el asiento." },
            new[] { "¿Ahora vivimos de este lado?", "¡Cambio de pantalla!", "Voy a explorar este lado." },
            new[] { "¡Ey! ¿Me viste?", "¡Holaaa!", "¡Te saludo desde acá!" }
        };
        private readonly int[] previous = new int[Lines.Length];
        private readonly Func<float, float, float> random;
        private double boredomAt, nextAutomatic, nextPat, nextLanding, nextSeatLost, nextMonitorDrop, nextWave;

        public SituationalDialogue(Func<float, float, float> randomRange)
        {
            random = randomRange;
            for (int index = 0; index < previous.Length; index++) { previous[index] = -1; }
        }

        public void Interacted(double now) { boredomAt = now + random(300, 480); }

        public string Take(Situation situation, double now)
        {
            if (situation == Situation.HeadPat)
            {
                if (now < nextPat) { return null; }
                nextPat = now + 5;
            }
            else if (situation == Situation.WindowLanding)
            {
                if (now < nextLanding) { return null; }
                nextLanding = now + 45;
            }
            else if (situation == Situation.SeatLost)
            {
                if (now < nextSeatLost) { return null; }
                nextSeatLost = now + 10;
            }
            else if (situation == Situation.MonitorDrop)
            {
                if (now < nextMonitorDrop) { return null; }
                nextMonitorDrop = now + 10;
            }
            else if (situation == Situation.Wave)
            {
                if (now < nextWave) { return null; }
                nextWave = now + 90;
            }
            else
            {
                if (now < nextAutomatic || situation == Situation.Bored && now < boredomAt) { return null; }
                if (situation == Situation.Bored) { boredomAt = double.PositiveInfinity; }
            }
            nextAutomatic = now + 45;

            int index = (int)situation;
            string[] options = Lines[index];
            int count = previous[index] < 0 ? options.Length : options.Length - 1;
            int choice = Math.Min(count - 1, (int)random(0, count));
            if (previous[index] >= 0 && choice >= previous[index]) { choice++; }
            previous[index] = choice;
            return options[choice];
        }
    }
}
