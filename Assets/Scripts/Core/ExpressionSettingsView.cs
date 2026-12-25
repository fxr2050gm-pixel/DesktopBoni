using System;
using DesktopBoni.Character;

namespace DesktopBoni.Core
{
    public sealed class ExpressionSettingsView
    {
        public static readonly string[] EmotionLabels = { "Alegría · sonrisa", "Tristeza", "Enojo", "Sorpresa · arrastre/caída", "Calma · sentarse", "Juego" };
        public FacialProfile Profile { get; set; } = new FacialProfile();
        public int EmotionIndex { get; private set; }
        public string EmotionLabel => EmotionLabels[EmotionIndex];
        public string AssignmentLabel
        {
            get
            {
                var emotion = (FacialEmotion)EmotionIndex;
                var entry = Profile.Resolve(emotion, Catalog);
                return entry != null ? entry.Name + " · " + (int)(Profile.Intensity(emotion) * 100) + " %"
                    : string.IsNullOrEmpty(Profile.Expression(emotion)) ? "Sin asignar" : "Asignación no disponible";
            }
        }
        public void SelectEmotion(int index)
        {
            if (index < 0 || index >= EmotionLabels.Length) { return; }
            EmotionIndex = index;
            var entry = Profile.Resolve((FacialEmotion)index, Catalog);
            if (entry == null) { return; }
            for (int i = 0; i < Catalog.Entries.Count; i++)
            { if (Catalog.Entries[i] == entry) { Select(i); Intensity = (int)(Profile.Intensity((FacialEmotion)index) * 100); break; } }
        }
        public ExpressionCatalog Catalog { get; private set; } = ExpressionCatalog.Empty;
        public int Revision { get; private set; }
        public int SelectedIndex { get; private set; } = -1;
        public int Intensity { get; private set; } = 35;
        public bool Previewing { get; set; }
        public bool Busy { get; set; }
        public ExpressionCapability Selected => SelectedIndex >= 0 && SelectedIndex < Catalog.Entries.Count ? Catalog.Entries[SelectedIndex] : null;
        public string CurrentLabel => Selected?.Label ?? "Sin expresiones disponibles";
        public string Details => Selected == null ? "El modelo no tiene expresiones VRM con vínculos efectivos."
            : (Selected.Binary ? "Activación binaria: 0 o 100 %." : "Intensidad de la prueba: " + Intensity + " %.")
            + "\n" + Selected.MorphBindings + " vínculos de malla · " + Selected.MaterialBindings + " de material";
        public Action<ExpressionRequest> Enqueue { get; set; }
        public void Bind(ExpressionCatalog catalog, int revision)
        {
            EmotionIndex = 0; Profile = new FacialProfile();
            Catalog = catalog; Revision = revision; SelectedIndex = -1; Previewing = false; Intensity = 35;
            for (int i = 0; i < catalog.Entries.Count; i++)
            { if (catalog.Entries[i].Available) { Select(i); break; } }
        }
        public bool Select(int index)
        {
            if (index < 0 || index >= Catalog.Entries.Count || !Catalog.Entries[index].Available) { return false; }
            SelectedIndex = index; Intensity = Selected.Binary ? 100 : 35; return true;
        }
        public void Adjust(int amount) { Intensity = Selected != null && Selected.Binary ? (amount > 0 ? 100 : 0) : Math.Max(0, Math.Min(100, Intensity + amount)); }
        public void Request(ExpressionRequest.Operation kind, int value = 0) => Enqueue?.Invoke(new ExpressionRequest(kind, Revision, value));
    }
}
