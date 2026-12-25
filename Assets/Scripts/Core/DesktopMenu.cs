using DesktopBoni.Window;
using UnityEngine;

namespace DesktopBoni.Core
{
    [DisallowMultipleComponent]
    public sealed class DesktopMenu : MonoBehaviour
    {
        private DesktopControls controls;
        private Rect bounds;
        private MenuIcons icons;
        private GUIStyle titleStyle, subtitleStyle, labelStyle, footerStyle, badgeStyle, buttonStyle;
        private readonly Color panel = new Color32(30, 29, 39, 250);
        private readonly Color accent = new Color32(199, 179, 240, 255);
        private static readonly GUIContent CloseContent = new GUIContent("", "Cerrar este menú · Esc");
        private static readonly GUIContent PauseContent = new GUIContent("", "Pausar o reanudar la caminata automática");
        private static readonly GUIContent QualityContent = new GUIContent("", "Modelo, tamaño, caminata y rendimiento");
        private static readonly GUIContent RecoverContent = new GUIContent("", "Volver a la barra de tareas del monitor del cursor");
        private static readonly GUIContent PinContent = new GUIContent("", "Mantener a Jufufu sobre las demás ventanas");
        private static readonly GUIContent ChatContent = new GUIContent("", "Chat de escritorio");
        private static readonly GUIContent ExitContent = new GUIContent("", "Cerrar Desktop Boni");

        public void Initialize(DesktopControls owner) { controls = owner; enabled = false; }

        public void Show(Rect visibleArea)
        {
            if (controls.ShowNativePanel()) { enabled = false; return; }
            bounds = DesktopMenuLayout.Place(visibleArea);
            enabled = true;
        }
        public void Close() { enabled = false; controls?.HideNativePanel(); }

        public bool ContainsClientPoint(int x, int y, int width, int height) => enabled && controls != null && controls.State.MenuOpen
            && width > 0 && height > 0 && DesktopMenuLayout.Contains(bounds, new Vector2(x * (float)Screen.width / width, y * (float)Screen.height / height));

        private void EnsureStyles()
        {
            if (icons != null) { return; }
            icons = new MenuIcons();
            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            titleStyle = new GUIStyle(GUI.skin.label) { font = font, fontSize = 18, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
            titleStyle.normal.textColor = new Color32(244, 240, 250, 255);
            subtitleStyle = new GUIStyle(titleStyle) { fontSize = 11, fontStyle = FontStyle.Normal };
            subtitleStyle.normal.textColor = new Color32(202, 194, 215, 255);
            labelStyle = new GUIStyle(titleStyle) { fontSize = 11, fontStyle = FontStyle.Normal, alignment = TextAnchor.MiddleCenter };
            footerStyle = new GUIStyle(subtitleStyle) { alignment = TextAnchor.MiddleCenter, wordWrap = true };
            badgeStyle = new GUIStyle(titleStyle) { alignment = TextAnchor.MiddleCenter, fontSize = 22 };
            buttonStyle = new GUIStyle { padding = new RectOffset(), margin = new RectOffset() };
        }

        private static void Round(Rect rect, Color color, float radius) =>
            GUI.DrawTexture(rect, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, color, 0, radius);

        private void OnGUI()
        {
            if (controls == null || controls.State == null || !controls.State.MenuOpen) { return; }
            EnsureStyles();
            Event current = Event.current;
            if (current.type == EventType.KeyDown && current.keyCode == KeyCode.Escape)
            {
                controls.Request(DesktopCommand.CloseMenu);
                current.Use();
                return;
            }
            Matrix4x4 previousMatrix = GUI.matrix;
            Color previousColor = GUI.color;
            int previousDepth = GUI.depth;
            GUI.depth = -100;
            float scale = bounds.width / DesktopMenuLayout.Width;
            GUI.matrix = Matrix4x4.TRS(new Vector3(bounds.x, bounds.y, 0), Quaternion.identity, new Vector3(scale, scale, 1));
            try
            {
                Round(new Rect(0, 0, 280, 284), new Color32(70, 64, 84, 255), 18);
                Round(new Rect(1, 1, 278, 282), panel, 17);
                Round(new Rect(18, 18, 40, 40), new Color32(94, 75, 125, 255), 20);
                string name = string.IsNullOrEmpty(controls.CurrentModel) ? "Desktop Boni" : System.IO.Path.GetFileNameWithoutExtension(controls.CurrentModel);
                GUI.Label(new Rect(18, 18, 40, 40), name.Substring(0, 1).ToUpperInvariant(), badgeStyle);
                GUI.Label(new Rect(70, 18, 150, 40), name, titleStyle);
                if (IconButton(new Rect(236, 18, 26, 26), MenuIcons.Glyph.Close, CloseContent)) { controls.Request(DesktopCommand.CloseMenu); }

                DesktopControlState state = controls.State;
                Tile(18, 78, state.WalkingPaused ? "Reanudar" : "Pausar", state.WalkingPaused ? MenuIcons.Glyph.Play : MenuIcons.Glyph.Pause,
                    state.WalkingPaused, PauseContent, DesktopCommand.ToggleWalk);
                Tile(102, 78, "Ajustes", MenuIcons.Glyph.Settings, false, QualityContent, DesktopCommand.OpenSettings);
                Tile(186, 78, "Recuperar", MenuIcons.Glyph.Recover, false, RecoverContent, DesktopCommand.Recover);
                Tile(18, 156, state.Pinned ? "Fijada" : "Fijar", MenuIcons.Glyph.Pin, state.Pinned, PinContent, DesktopCommand.TogglePin);
                Tile(102, 156, "Chat", MenuIcons.Glyph.Chat, false, ChatContent, DesktopCommand.Chat);
                Tile(186, 156, "Salir", MenuIcons.Glyph.Power, false, ExitContent, DesktopCommand.Exit, true);
                Round(new Rect(18, 236, 244, 1), new Color32(58, 54, 69, 255), 0);
                GUI.Label(new Rect(18, 243, 244, 30), string.IsNullOrEmpty(GUI.tooltip)
                    ? "Controles de escritorio" : GUI.tooltip, footerStyle);
            }
            finally { GUI.matrix = previousMatrix; GUI.color = previousColor; GUI.depth = previousDepth; }
        }

        private bool IconButton(Rect rect, MenuIcons.Glyph glyph, GUIContent content)
        {
            bool clicked = GUI.Button(rect, content, buttonStyle);
            Color previous = GUI.color;
            GUI.color = new Color32(173, 165, 191, 255);
            GUI.DrawTexture(rect, icons.Get(glyph), ScaleMode.ScaleToFit);
            GUI.color = previous;
            return clicked;
        }

        private void Tile(float x, float y, string label, MenuIcons.Glyph glyph, bool selected, GUIContent tooltip, DesktopCommand command, bool danger = false)
        {
            var rect = new Rect(x, y, 76, 70);
            bool hover = rect.Contains(Event.current.mousePosition);
            Color fill = selected ? new Color32(68, 55, 88, 255) : new Color32(43, 41, 53, 255);
            if (hover) { fill = danger ? new Color32(84, 48, 61, 255) : new Color32(61, 56, 75, 255); }
            Round(rect, fill, 12);
            bool clicked = GUI.Button(rect, tooltip, buttonStyle);
            Color previous = GUI.color;
            GUI.color = danger ? new Color32(235, 163, 176, 255) : selected ? accent : new Color32(219, 213, 229, 255);
            GUI.DrawTexture(new Rect(x + 25, y + 10, 26, 26), icons.Get(glyph), ScaleMode.ScaleToFit);
            GUI.color = previous;
            GUI.Label(new Rect(x + 2, y + 43, 72, 20), label, labelStyle);
            if (clicked) { controls.Request(command); }
        }

        private void OnDestroy() { icons?.Dispose(); }
    }
}
