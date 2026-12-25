using System.IO;
using DesktopBoni.Window;
using UnityEngine;

namespace DesktopBoni.Core
{
    // The Editor uses this lightweight simulation instead of creating native windows.
    [DisallowMultipleComponent]
    public sealed class DesktopSettings : MonoBehaviour
    {
        private DesktopControls controls;
        private Rect bounds;
        private int page;
        private GUIStyle title, label, muted, button;
        private GUIStyle navigation, navigationIcon;
        private Font navigationFont;
        internal static Rect NavigationBox(int index) => new Rect(16, 86 + index * 37, 148, 34);
        internal static Rect VisionBox(int index) => new Rect(184, 131 + index * 48, 384, 40);
        internal const string VisionNote = "Usa el proveedor guardado. LM Studio procesa en local. DeepSeek Flash recibe el monitor completo y puede cobrar cada envío. Requiere también activar visión en IA y personalidad.";
        internal static readonly string[] PageNames = { "Modelo", "Personaje", "Rendimiento", "Vida y gestos", "Animaciones", "Expresiones", "IA y personalidad", "Micrófono", "Visión", "Voz" };
        internal static readonly string[] PageIcons = { "\uE7B8", "\uE77B", "\uE9D9", "\uEB51", "\uE768", "\uE899", "\uE8BD", "\uE720", "\uE7B3", "\uE767" };
        internal static Rect RecentModelRow(int index) => new Rect(196, 338 + index * 34, 360, 30);
        internal static Rect RecentModelSelectBox(int index)
        {
            Rect row = RecentModelRow(index);
            row.width -= 76;
            return row;
        }
        internal static Rect RecentModelRemoveBox(int index)
        {
            Rect row = RecentModelRow(index);
            return new Rect(row.xMax - 70, row.y, 70, row.height);
        }
        private string aiKey = "";

        public void Initialize(DesktopControls owner)
        { controls = owner; enabled = false; if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-desktopBoniAiPreview") >= 0) { page = 6; } }
        public void Show()
        {
            if (controls.ShowNativeSettings()) { enabled = false; return; }
            float scale = Mathf.Min(1, (Screen.width - 16) / 600f, (Screen.height - 16) / 520f);
            bounds = new Rect((Screen.width - 600 * scale) / 2, (Screen.height - 520 * scale) / 2, 600 * scale, 520 * scale);
            enabled = true;
            if (page == 6) { controls.AiSettings.Request(DesktopBoni.AI.AiSettingsRequest.Operation.Open); }
        }
        public void Close() { aiKey = ""; enabled = false; controls?.HideNativeSettings(); }
        public bool ContainsClientPoint(int x, int y, int width, int height) => enabled && controls != null && controls.State.SettingsOpen
            && width > 0 && height > 0 && bounds.Contains(new Vector2(x * (float)Screen.width / width, y * (float)Screen.height / height));

        private void OnGUI()
        {
            if (controls == null || !controls.State.SettingsOpen) { return; }
            if (title == null)
            {
                title = new GUIStyle(GUI.skin.label) { fontSize = 24, fontStyle = FontStyle.Bold };
                title.normal.textColor = new Color32(244, 240, 250, 255);
                label = new GUIStyle(title) { fontSize = 16, fontStyle = FontStyle.Normal, wordWrap = true };
                muted = new GUIStyle(label) { fontSize = 13 };
                muted.normal.textColor = new Color32(200, 191, 214, 255);
                button = new GUIStyle(GUI.skin.button) { fontSize = 14 };
                navigation = new GUIStyle(GUI.skin.label) { fontSize = 12, alignment = TextAnchor.MiddleLeft };
                navigationFont = Font.CreateDynamicFontFromOSFont("Segoe MDL2 Assets", 16);
                navigationIcon = new GUIStyle(navigation) { font = navigationFont, fontSize = 16, alignment = TextAnchor.MiddleCenter };
            }
            if (Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.Escape)
            { controls.Request(DesktopCommand.CloseSettings); Event.current.Use(); }
            Matrix4x4 previous = GUI.matrix;
            int depth = GUI.depth;
            GUI.depth = -110;
            GUI.matrix = Matrix4x4.TRS(new Vector3(bounds.x, bounds.y), Quaternion.identity, Vector3.one * (bounds.width / 600));
            try
            {
                GUI.DrawTexture(new Rect(0, 0, 600, 520), Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, new Color32(25, 24, 32, 255), 0, 12);
                GUI.Label(new Rect(24, 24, 500, 40), "Configuración", title);
                if (GUI.Button(new Rect(548, 20, 32, 32), "×", label)) { controls.Request(DesktopCommand.CloseSettings); }
                GUI.DrawTexture(new Rect(173, 92, 1, 348), Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, new Color32(45, 41, 54, 255), 0, 0);
                for (int index = 0; index < PageNames.Length; index++)
                {
                    Rect row = NavigationBox(index);
                    if (index == page || row.Contains(Event.current.mousePosition))
                    {
                        Color fill = index == page ? new Color32(49, 40, 64, 255) : new Color32(38, 35, 47, 255);
                        GUI.DrawTexture(row, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, fill, 0, 6);
                    }
                    if (index == page)
                    { GUI.DrawTexture(new Rect(row.x + 2, row.y + 12, 3, 16), Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, new Color32(183, 155, 235, 255), 0, 1.5f); }
                    if (GUI.Button(row, GUIContent.none, GUIStyle.none))
                    {
                        if (page == 5 && index != 5) { controls.Expressions.Request(ExpressionRequest.Operation.Stop); }
                        aiKey = "";
                        page = index;
                        if (page == 6) { controls.AiSettings.Request(DesktopBoni.AI.AiSettingsRequest.Operation.Open); }
                    }
                    navigation.normal.textColor = index == page ? new Color32(242, 234, 251, 255) : new Color32(219, 213, 229, 255);
                    navigationIcon.normal.textColor = index == page ? new Color32(223, 204, 255, 255) : new Color32(191, 182, 207, 255);
                    if (navigationFont != null) { GUI.Label(new Rect(row.x + 11, row.y, 20, row.height), PageIcons[index], navigationIcon); }
                    GUI.Label(new Rect(row.x + 38, row.y, row.width - 44, row.height), PageNames[index], navigation);
                }
                var settings = controls.Settings;
                if (page == 0)
                {
                    GUI.Label(new Rect(184, 100, 384, 40), "Tu personaje", label);
                    GUI.Label(new Rect(184, 160, 384, 50), string.IsNullOrEmpty(controls.CurrentModel) ? "Sin modelo" : Path.GetFileName(controls.CurrentModel), label);
                    bool previousEnabled = GUI.enabled;
                    GUI.enabled = !controls.LoadingModel;
                    Action(new Rect(196, 256, 360, 42), controls.LoadingModel ? "Cargando…" : "Elegir archivo VRM", DesktopCommand.SelectModel);
                    var recent = settings.RecentModelPaths;
                    for (int index = 0; index < recent.Count; index++)
                    {
                        Action(RecentModelSelectBox(index), Path.GetFileName(recent[index]), DesktopCommand.SelectRecentModel1 + index);
                        Action(RecentModelRemoveBox(index), "Quitar", DesktopCommand.RemoveRecentModel1 + index);
                    }
                    GUI.enabled = previousEnabled;
                    GUI.Label(new Rect(196, 308, 360, 28), "Modelos recientes", label);
                    if (recent.Count == 0) { GUI.Label(RecentModelRow(0), "Tus modelos anteriores aparecerán acá.", muted); }
                    GUI.Label(new Rect(196, 445, 360, 22), "VRM 0.x y 1.0 · Humanoid · texturas hasta 2K", muted);
                }
                else if (page == 1)
                {
                    Row(140, "Tamaño", Mathf.RoundToInt(settings.CharacterScale * 100) + "%", DesktopCommand.Smaller, DesktopCommand.Larger);
                    Row(260, "Velocidad de caminata", settings.WalkSpeed.ToString("0") + " px/s", DesktopCommand.Slower, DesktopCommand.Faster);
                    GUI.Label(new Rect(184, 350, 384, 40), "Al cambiar el tamaño vuelve a la barra de tareas.", muted);
                }
                else if (page == 2)
                {
                    Row(110, "FPS en reposo", settings.IdleFps.ToString(), DesktopCommand.IdleFpsDown, DesktopCommand.IdleFpsUp);
                    Row(220, "FPS en movimiento", settings.ActiveFps.ToString(), DesktopCommand.ActiveFpsDown, DesktopCommand.ActiveFpsUp);
                    Action(new Rect(184, 330, 384, 40), "Suavizar bordes: " + (settings.SmoothEdges ? "Sí · 2x" : "No"), DesktopCommand.ToggleSmoothing);
                }
                else if (page == 3)
                {
                    Action(new Rect(184, 130, 384, 50), "Parpadeo: " + (settings.BlinkEnabled ? "Sí" : "No"), DesktopCommand.ToggleBlink);
                    Action(new Rect(184, 194, 384, 50), "Mirada al cursor: " + (settings.GazeEnabled ? "Sí" : "No"), DesktopCommand.ToggleGaze);
                    Action(new Rect(184, 258, 384, 50), "Expresiones: " + (settings.ExpressionsEnabled ? "Sí" : "No"), DesktopCommand.ToggleExpressions);
                    Action(new Rect(184, 322, 384, 50), "Actividades espontáneas: " + (settings.AutonomyEnabled ? "Sí" : "No"), DesktopCommand.ToggleAutonomy);
                    Action(new Rect(184, 386, 384, 50), "Frases espontáneas: " + (settings.SpontaneousDialogueEnabled ? "Sí" : "No"), DesktopCommand.ToggleSpontaneousDialogue);
                }
                else if (page == 4) { DrawAnimations(); }
                else if (page == 5) { DrawExpressions(); }
                else if (page == 6) { DrawAi(); }
                else if (page == 9)
                {
                    GUI.Label(new Rect(184, 92, 384, 34), "Voz · ElevenLabs", title);
                    GUI.Label(new Rect(184, 145, 384, 90), "Configurá la clave, el Voice ID y la lectura del chat en la aplicación de Windows.", muted);
                }
                else if (page == 8)
                {
                    var vision = controls.AiSettings.AutoVision;
                    GUI.Label(new Rect(184, 92, 384, 34), "Visión espontánea", title);
                    for (int i = 0; i < 5; i++)
                    { if (GUI.Button(VisionBox(i), vision.Label(i), button)) { vision.Change(i); } }
                    GUI.Label(new Rect(184, 374, 384, 82), VisionNote, muted);
                }
                else
                {
                    GUI.Label(new Rect(184, 100, 384, 35), "Pulsar para hablar", title);
                    GUI.Label(new Rect(184, 150, 384, 80), "Atajo en el chat de Windows · " + Config.VoiceShortcut.Label(settings.VoiceKey), label);
                    GUI.Label(new Rect(184, 230, 384, 70), "La asignación y el dictado están disponibles en el ejecutable de Windows.", muted);
                }
                if (page == 1 || page == 2) { Action(new Rect(184, 400, 384, 34), "Restablecer tamaño, velocidad y FPS", DesktopCommand.ResetSettings); }
                GUI.Label(new Rect(24, 470, 552, 42), page == 8 ? controls.AiSettings.AutoVision.Status : page == 6 ? controls.AiSettings.Status : controls.SettingsStatus ?? "Los cambios se guardan automáticamente.", muted);
            }
            finally { GUI.matrix = previous; GUI.depth = depth; }
        }
        private void DrawAi()
        {
            var view = controls.AiSettings;
            bool previousEnabled = GUI.enabled;
            GUI.enabled = !view.Busy && view.CharacterId.Length == 64;
            GUI.Label(new Rect(184, 100, 384, 28), "IA y personalidad", label);
            if (GUI.Button(new Rect(184, 135, 384, 32), DesktopBoni.AI.AiSettingsState.Names[view.ProviderIndex] + " ▾", button))
            {
                aiKey = "";
                view.Request(DesktopBoni.AI.AiSettingsRequest.Operation.Provider, DesktopBoni.AI.AiSettingsState.Providers[(view.ProviderIndex + 1) % DesktopBoni.AI.AiSettingsState.Providers.Length]);
            }
            GUI.Label(new Rect(184, 173, 384, 24), view.Endpoint, muted);
            bool canInteract = GUI.enabled;
            if (view.Flash && GUI.Button(new Rect(335, 172, 233, 27), view.VisionLabel, button))
            { view.Request(DesktopBoni.AI.AiSettingsRequest.Operation.ToggleVision); }
            if (view.Local)
            {
                GUI.Label(new Rect(184, 199, 384, 22), "Chat local · sin clave de API", muted);
                GUI.Label(new Rect(184, 223, 246, 36), view.LocalHint, muted);
                GUI.enabled = canInteract && !string.IsNullOrEmpty(view.Model);
                if (GUI.Button(new Rect(436, 208, 132, 34), "Liberar VRAM", button))
                { view.Request(DesktopBoni.AI.AiSettingsRequest.Operation.Unload); }
                GUI.enabled = canInteract;
            }
            else
            {
                GUI.Label(new Rect(184, 199, 384, 22), view.KeyStored ? "Clave protegida en Windows" : "API key · no guardada", muted);
                GUI.enabled = canInteract && view.KeyEditable;
                string enteredKey = GUI.PasswordField(new Rect(184, 223, 230, 28), view.KeyEditable ? aiKey : "********", '●', 1024);
                if (view.KeyEditable) { aiKey = enteredKey; }
                GUI.enabled = canInteract;
                if (GUI.Button(new Rect(422, 223, 76, 28), view.KeyEditable ? "Guardar" : "Cambiar", button))
                {
                    if (view.KeyEditable) { view.Request(DesktopBoni.AI.AiSettingsRequest.Operation.SaveKey, aiKey); }
                    else { view.Request(DesktopBoni.AI.AiSettingsRequest.Operation.EditKey); }
                    aiKey = "";
                }
                GUI.enabled = canInteract && view.KeyStored;
                if (GUI.Button(new Rect(504, 223, 64, 28), "Quitar", button)) { view.Request(DesktopBoni.AI.AiSettingsRequest.Operation.DeleteKey); }
            }
            GUI.enabled = canInteract;
            if (GUI.Button(new Rect(184, 267, 260, 32), string.IsNullOrEmpty(view.Model) ? "Elegir modelo ▾" : view.Model + " ▾", button))
            {
#if UNITY_EDITOR
                var popup = new UnityEditor.GenericMenu();
                foreach (var model in view.Models)
                { string id = model.id; popup.AddItem(new GUIContent(model.name.Replace("/", "∕")), id == view.Model, () => view.Request(DesktopBoni.AI.AiSettingsRequest.Operation.SelectModel, id)); }
                if (view.Models.Length == 0) { popup.AddDisabledItem(new GUIContent("Primero verificá el acceso")); }
                popup.ShowAsContext();
#endif
            }
            if (GUI.Button(new Rect(454, 267, 114, 32), "Verificar / ↻", button)) { view.Request(DesktopBoni.AI.AiSettingsRequest.Operation.RefreshModels); }
            GUI.Label(new Rect(184, 312, 384, 22), "Personalidad de este personaje", muted);
            view.DraftPrompt = GUI.TextArea(new Rect(184, 338, 384, 68), view.DraftPrompt, 8000);
            if (GUI.Button(new Rect(184, 417, 184, 32), "Guardar ajustes", button)) { view.Request(DesktopBoni.AI.AiSettingsRequest.Operation.Save, prompt: view.DraftPrompt); }
            if (GUI.Button(new Rect(384, 417, 184, 32), "Restaurar prompt", button)) { view.Request(DesktopBoni.AI.AiSettingsRequest.Operation.RestorePrompt); }
            GUI.enabled = previousEnabled;
        }
        private void DrawAnimations()
        {
            AnimationSettingsView view = controls.Animations;
            bool previousEnabled = GUI.enabled;
            GUI.enabled = !view.Busy;
            if (GUI.Button(new Rect(184, 140, 384, 40), AnimationSettingsView.SlotNames[(int)view.SelectedSlot] + " ▾", button)) { Choices(true); }
            GUI.Label(new Rect(184, 194, 384, 24), "Animación para esta acción", muted);
            if (GUI.Button(new Rect(184, 224, 384, 46), view.CurrentLabel + " ▾", button)) { Choices(false); }
            if (GUI.Button(new Rect(184, 290, 184, 38), view.Previewing ? "Detener prueba" : "Probar", button))
            { view.Request(view.Previewing ? AnimationRequest.Operation.StopPreview : AnimationRequest.Operation.Preview); }
            if (GUI.Button(new Rect(384, 290, 184, 38), "Restaurar original", button)) { view.Request(AnimationRequest.Operation.Reset); }
            GUI.enabled = !view.Busy && view.CanFlip;
            if (GUI.Button(new Rect(184, 336, 384, 32), "Girar 180°", button)) { view.Request(AnimationRequest.Operation.Flip); }
            GUI.enabled = !view.Busy;
            if (GUI.Button(new Rect(184, 382, 384, 36), view.Busy ? "Importando…" : "Importar animaciones…", button)) { view.Request(AnimationRequest.Operation.Import); }
            GUI.Label(new Rect(184, 421, 384, 36), ".anim · .unitypackage · .zip · .bonianim\nLos archivos nuevos se convierten con Unity.", muted);
            GUI.enabled = previousEnabled;
        }
        private void DrawExpressions()
        {
            ExpressionSettingsView view = controls.Expressions;
            GUI.Label(new Rect(184, 98, 384, 40), view.Catalog.Summary, label);
            bool previous = GUI.enabled;
            GUI.enabled = !view.Busy;
            if (GUI.Button(new Rect(184, 145, 384, 36), view.CurrentLabel + " ▾", button))
            {
#if UNITY_EDITOR
                int revision = view.Revision;
                var popup = new UnityEditor.GenericMenu();
                for (int i = 0; i < view.Catalog.Entries.Count; i++)
                {
                    int selected = i;
                    var entry = view.Catalog.Entries[i];
                    var content = new GUIContent(entry.Label.Replace("/", "∕"));
                    if (entry.Available) { popup.AddItem(content, i == view.SelectedIndex, () => { if (revision == view.Revision) { view.Request(ExpressionRequest.Operation.Select, selected); } }); }
                    else { popup.AddDisabledItem(content); }
                }
                popup.ShowAsContext();
#endif
            }
            GUI.Label(new Rect(184, 185, 384, 40), view.Details, muted);
            GUI.enabled = !view.Busy && view.Selected != null;
            if (GUI.Button(new Rect(184, 230, 60, 32), "−", button)) { view.Request(ExpressionRequest.Operation.Intensity, -10); }
            GUI.Label(new Rect(265, 230, 170, 32), view.Intensity + " %", label);
            if (GUI.Button(new Rect(508, 230, 60, 32), "+", button)) { view.Request(ExpressionRequest.Operation.Intensity, 10); }
            if (GUI.Button(new Rect(184, 274, 184, 36), view.Previewing ? "Probando…" : "Probar", button)) { view.Request(ExpressionRequest.Operation.Preview); }
            GUI.enabled = view.Previewing;
            if (GUI.Button(new Rect(384, 274, 184, 36), "Detener prueba", button)) { view.Request(ExpressionRequest.Operation.Stop); }
            GUI.enabled = !view.Busy;
            if (GUI.Button(new Rect(184, 328, 384, 36), "Emoción: " + view.EmotionLabel + " ▾", button))
            {
#if UNITY_EDITOR
                int revision = view.Revision;
                var popup = new UnityEditor.GenericMenu();
                for (int i = 0; i < ExpressionSettingsView.EmotionLabels.Length; i++)
                {
                    int selected = i;
                    popup.AddItem(new GUIContent(ExpressionSettingsView.EmotionLabels[i]), i == view.EmotionIndex,
                        () => { if (revision == view.Revision) { view.Request(ExpressionRequest.Operation.Emotion, selected); } });
                }
                popup.ShowAsContext();
#endif
            }
            GUI.Label(new Rect(184, 367, 384, 26), "Asignada: " + view.AssignmentLabel, muted);
            GUI.enabled = !view.Busy && Character.FacialProfile.CanAssign(view.Selected);
            if (GUI.Button(new Rect(184, 400, 184, 36), "Asignar expresión", button)) { view.Request(ExpressionRequest.Operation.Assign); }
            GUI.enabled = !view.Busy;
            if (GUI.Button(new Rect(384, 400, 184, 36), "Sin asignar", button)) { view.Request(ExpressionRequest.Operation.Unassign); }
            GUI.enabled = previous;
        }
        private void Choices(bool slots)
        {
            AnimationSettingsView view = controls.Animations;
#if UNITY_EDITOR
            var popup = new UnityEditor.GenericMenu();
            string[] labels = slots ? AnimationSettingsView.SlotNames : view.ClipLabels;
            for (int index = 0; index < labels.Length; index++)
            {
                int selected = index;
                popup.AddItem(new GUIContent(labels[index]), slots && index == (int)view.SelectedSlot, () =>
                {
                    if (slots) { view.SelectedSlot = (Character.AnimationSlot)selected; }
                    else { view.Request(AnimationRequest.Operation.Select, view.ClipIds[selected]); }
                });
            }
            popup.ShowAsContext();
#endif
        }
        private void Row(float y, string name, string value, DesktopCommand decrease, DesktopCommand increase)
        {
            GUI.Label(new Rect(184, y, 240, 30), name, label);
            GUI.Label(new Rect(184, y + 36, 220, 30), value, muted);
            Action(new Rect(438, y + 24, 48, 36), "−", decrease);
            Action(new Rect(516, y + 24, 48, 36), "+", increase);
        }
        private void Action(Rect area, string text, DesktopCommand command)
        { if (GUI.Button(area, text, button)) { controls.Request(command); } }

        private void OnDestroy() { if (navigationFont != null) { Destroy(navigationFont); } }
    }
}
