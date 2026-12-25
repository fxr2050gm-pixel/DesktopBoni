using DesktopBoni.Character;
using DesktopBoni.Config;
using System;
using System.IO;
using System.Collections.Generic;
using DesktopBoni.Window;
using UnityEngine;

namespace DesktopBoni.Core
{
    [DefaultExecutionOrder(-150)]
    [DisallowMultipleComponent]
    public sealed class DesktopControls : MonoBehaviour
    {
        [SerializeField] private TransparentWindow desktopWindow;
        [SerializeField] private DesktopMovement movement;
        [SerializeField] private FrameRateLimiter frameRateLimiter;
        [SerializeField] private DesktopMenu menu;
        [SerializeField] private DesktopSettings settingsPanel;
        [SerializeField] private LocalVrmLoader modelLoader;
        [SerializeField] private CompanionBehavior behavior;
        public DesktopControlState State { get; private set; }
        public bool CanHide => desktopWindow != null && desktopWindow.CanRecoverHidden;
        private readonly Queue<DesktopCommand> requested = new Queue<DesktopCommand>(8);
        private int lastRequestFrame = -1;
        private DesktopCommand lastRequest;
        private DesktopChat chat;
        private DesktopBoni.AI.AiSettingsController ai;
        public DesktopBoni.AI.AiSettingsState AiSettings => ai?.State;
        private PreferencesStore preferences;
        private CharacterAnimationController characterAnimation;
        private AnimationLibrary animationLibrary;
        private string animationFolder;
        private bool inputProtected, presentationSuppressed;
        private readonly Queue<AnimationRequest> animationRequests = new Queue<AnimationRequest>();
        public AnimationSettingsView Animations { get; } = new AnimationSettingsView();
        private readonly Queue<ExpressionRequest> expressionRequests = new Queue<ExpressionRequest>();
        public ExpressionSettingsView Expressions { get; } = new ExpressionSettingsView();
        public CompanionPreferences Settings { get; private set; }
        public string SettingsStatus { get; private set; }
        public string CurrentModel => modelLoader != null ? modelLoader.CurrentPath : "";
        public bool LoadingModel => modelLoader != null && modelLoader.IsLoading;

        public void Request(DesktopCommand command)
        {
            if (lastRequestFrame == Time.frameCount && lastRequest == command) { return; }
            lastRequestFrame = Time.frameCount;
            lastRequest = command;
            requested.Enqueue(command);
        }

        private void Start()
        {
            if (desktopWindow == null || movement == null || frameRateLimiter == null || menu == null || settingsPanel == null || modelLoader == null)
            {
                Debug.LogError("Faltan referencias de los controles. Ejecutá Desktop Boni > Configure Controls.", this);
                enabled = false;
                return;
            }
            string settingsPath = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "UserData", "settings.json"));
            string[] arguments = Environment.GetCommandLineArgs();
            for (int index = 0; index < arguments.Length - 1; index++)
            {
                if (arguments[index] == "-desktopBoniSettings") { settingsPath = arguments[index + 1]; break; }
            }
            preferences = new PreferencesStore(settingsPath);
            string packagedService = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "AIService", "boni_ai_service.py"));
            string serviceScript = File.Exists(packagedService) ? packagedService : Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Tools", "AIService", "boni_ai_service.py"));
            ai = new DesktopBoni.AI.AiSettingsController(serviceScript, Path.Combine(Path.GetDirectoryName(settingsPath), "AI"));
            ai.Changed += RefreshSettings;
            ai.State.Speech = new DesktopBoni.AI.SpeechController(ai.Service, gameObject, RefreshSettings);
            if (File.Exists(Path.Combine(Path.GetDirectoryName(settingsPath), "AI", "speech.json"))) { ai.State.Speech.Open(); }
            CompanionPreferences saved = preferences.Load(out string loadError);
            if (loadError != null) { Debug.LogWarning("Se usarán los ajustes predeterminados: " + loadError, this); }
            Settings = frameRateLimiter.IsLowQuality ? saved.With(restingFps: 15, antialiasing: false) : saved;
            ai.State.Speech.SetVolume(Settings.SpeechVolume);
            frameRateLimiter.SetLowQuality(false);
            State = new DesktopControlState(false, saved.WalkingPaused, saved.AlwaysOnTop);
            characterAnimation = modelLoader.GetComponent<CharacterAnimationController>();
            animationLibrary = new AnimationLibrary(characterAnimation.Profile);
            animationFolder = Path.Combine(Path.GetDirectoryName(preferences.FilePath), "Animations");
            Animations.Enqueue = request => animationRequests.Enqueue(request);
            Expressions.Enqueue = request => expressionRequests.Enqueue(request);
            RefreshAnimationChoices();
            ApplyAnimationAssignments();
            modelLoader.SetFacialProfileFolder(Path.Combine(Path.GetDirectoryName(preferences.FilePath), "FacialProfiles"));
            modelLoader.SetStartupPath(saved.ModelPath);
            modelLoader.Changed += ModelChanged;
            menu.Initialize(this);
            settingsPanel.Initialize(this);
            chat = gameObject.AddComponent<DesktopChat>();
            chat.Initialize(desktopWindow, this, movement, ai.Service);
            desktopWindow.SetOverlayHitTest((x, y, w, h) => menu.ContainsClientPoint(x, y, w, h) || settingsPanel.ContainsClientPoint(x, y, w, h) || chat.ContainsClientPoint(x, y, w, h));
            ApplyState(false);
            Debug.Log("Controles preparados. Clic derecho sobre el personaje o Ctrl+Alt+B abre el menú.", this);
            Debug.Log($"Preferencias cargadas: pausa={State.WalkingPaused}; fijada={State.Pinned}; archivo={preferences.FilePath}.", this);
            LoadSavedAnimations();
        }

        private void Update()
        {
            UpdateFullscreenProtection();
            // A queued shortcut refers to the row the user saw before processing this batch.
            var recentModels = Settings.RecentModelPaths;
            while (desktopWindow.TryDequeueCommand(out DesktopCommand command)) { Execute(command, recentModels); }
            while (requested.Count > 0) { Execute(requested.Dequeue(), recentModels); }
            while (animationRequests.Count > 0) { ExecuteAnimationRequest(animationRequests.Dequeue()); }
            while (expressionRequests.Count > 0) { ExecuteExpressionRequest(expressionRequests.Dequeue()); }
            ai?.Tick();
            var speech = AiSettings?.Speech;
            speech?.Tick();
            if (behavior != null) { behavior.MouthOpening = speech?.MouthOpening ?? 0; }
            if (chat != null && State.ChatFocused != chat.Focused)
            {
                State.SetChatFocused(chat.Focused);
                ApplyPresentationState();
            }
            if (characterAnimation != null && Animations.Previewing != characterAnimation.IsPreviewing)
            { Animations.Previewing = characterAnimation.IsPreviewing; RefreshSettings(); }
        }

        public void Execute(DesktopCommand command) => Execute(command, Settings?.RecentModelPaths);

        private void Execute(DesktopCommand command, IReadOnlyList<string> recentModels)
        {
            if (State == null || command == DesktopCommand.None) { return; }
            if (inputProtected && (command == DesktopCommand.ToggleMenu || command == DesktopCommand.OpenSettings
                || command == DesktopCommand.Chat)) { return; }
            if (command == DesktopCommand.Chat)
            {
                if (!State.MenuOpen) { return; }
                State.Apply(DesktopCommand.CloseMenu);
                ApplyState(true);
                chat.Show();
                Debug.Log("Control: Chat; interfaz Noche lavanda abierta.", this);
                return;
            }
            if (command == DesktopCommand.Hide && !CanHide) { return; }
            if (command == DesktopCommand.Exit) { Application.Quit(); return; }
            if (command == DesktopCommand.SelectModel) { SelectModel(); return; }
            if (command == DesktopCommand.SaveSpeechVolume)
            {
                if (ai.State.Speech.Volume != Settings.SpeechVolume)
                {
                    Settings = Settings.With(speechVolume: ai.State.Speech.Volume);
                    SaveSettings();
                    RefreshSettings();
                }
                return;
            }
            if (command == DesktopCommand.SetVoiceShortcut)
            {
                if (State.SettingsOpen)
                {
                    Settings = Settings.With(shortcut: desktopWindow.SelectedVoiceKey);
                    SaveSettings();
                    RefreshSettings();
                }
                return;
            }
            if (command >= DesktopCommand.SelectRecentModel1 && command <= DesktopCommand.SelectRecentModel3)
            {
                int index = command - DesktopCommand.SelectRecentModel1;
                if (index < recentModels.Count) { SelectModel(recentModels[index]); }
                return;
            }
            if (command >= DesktopCommand.RemoveRecentModel1 && command <= DesktopCommand.RemoveRecentModel3)
            {
                int index = command - DesktopCommand.RemoveRecentModel1;
                if (State.SettingsOpen && !LoadingModel && index < recentModels.Count)
                {
                    CompanionPreferences updated = Settings.WithoutRecentModel(recentModels[index]);
                    if (updated == Settings) { return; }
                    Settings = updated;
                    SaveSettings();
                    RefreshSettings();
                }
                return;
            }
            bool menuWasOpen = State.MenuOpen;
            bool settingsWereOpen = State.SettingsOpen;
            if (command == DesktopCommand.OpenSettings || command == DesktopCommand.ToggleMenu || command == DesktopCommand.Hide || command == DesktopCommand.Recover)
            { chat.Close(); State.SetChatFocused(false); }
            State.Apply(command);
            if (!State.SettingsOpen) { characterAnimation.StopPreview(); modelLoader.FacialPreview?.Stop(); }
            if (command == DesktopCommand.ToggleWalk || command == DesktopCommand.TogglePin)
            {
                Settings = Settings.With(pause: State.WalkingPaused, pin: State.Pinned);
                SaveSettings();
            }
            if (AdjustSettings(command)) { SaveSettings(); }
            if (command == DesktopCommand.Recover) { movement.ReturnToTaskbar(); }
            ApplyState(menuWasOpen);
            if (State.SettingsOpen && !settingsWereOpen) { settingsPanel.Show(); }
            if (!State.SettingsOpen) { settingsPanel.Close(); }
            Debug.Log($"Control: {command}; menú={State.MenuOpen}; pausa={State.WalkingPaused}; ahorro={State.LowQuality}; oculta={State.Hidden}; fijada={State.Pinned}.", this);
        }

        private void ApplyState(bool menuWasOpen)
        {
            ApplyPresentationState();
            movement.ConfigurePresentation(Settings.CharacterScale, Settings.WalkSpeed);
            movement.SetAutonomy(Settings.AutonomyEnabled);
            movement.SetActivityOptions(Settings.GazeEnabled, Settings.ExpressionsEnabled);
            frameRateLimiter.Configure(Settings.IdleFps, Settings.ActiveFps, Settings.SmoothEdges);
            desktopWindow.SetPinned(State.Pinned);
            desktopWindow.UpdateControlPanel(State.WalkingPaused, State.LowQuality, State.Pinned);
            if (State.MenuOpen && !menuWasOpen) { menu.Show(desktopWindow.GetVisibleClientArea()); }
            if (!State.MenuOpen) { menu.Close(); }
            desktopWindow.SetOverlayOpen(State.MenuOpen);
            desktopWindow.UpdateTrayStatus(State.WalkingPaused, State.LowQuality, State.Hidden);
            RefreshSettings();
        }

        private void UpdateFullscreenProtection()
        {
            bool protect = desktopWindow.IsInputProtected;
            if (inputProtected == protect && presentationSuppressed == desktopWindow.IsPresentationSuppressed) { return; }
            inputProtected = protect;
            if (protect)
            {
                State.Apply(DesktopCommand.CloseMenu);
                State.Apply(DesktopCommand.CloseSettings);
                chat.Close();
                State.SetChatFocused(false);
                menu.Close();
                settingsPanel.Close();
                desktopWindow.SetOverlayOpen(false);
                characterAnimation.StopPreview();
                modelLoader.FacialPreview?.Stop();
            }
            ApplyPresentationState();
        }

        private void ApplyPresentationState()
        {
            desktopWindow.SetHidden(State.Hidden);
            presentationSuppressed = desktopWindow.IsPresentationSuppressed;
            bool suspended = State.MovementSuspended || inputProtected || presentationSuppressed;
            movement.SetControls(State.WalkingPaused, suspended);
            behavior?.Configure(Settings, suspended, presentationSuppressed, State.WalkingPaused);
            frameRateLimiter.SetHidden(presentationSuppressed);
        }

        private bool AdjustSettings(DesktopCommand command)
        {
            switch (command)
            {
                case DesktopCommand.ToggleBlink: Settings = Settings.With(blinking: !Settings.BlinkEnabled); break;
                case DesktopCommand.ToggleGaze: Settings = Settings.With(gaze: !Settings.GazeEnabled); break;
                case DesktopCommand.ToggleExpressions: Settings = Settings.With(expressions: !Settings.ExpressionsEnabled); break;
                case DesktopCommand.ToggleAutonomy: Settings = Settings.With(autonomy: !Settings.AutonomyEnabled); break;
                case DesktopCommand.ToggleSpontaneousDialogue: Settings = Settings.With(spontaneousDialogue: !Settings.SpontaneousDialogueEnabled); break;
                case DesktopCommand.Smaller: Settings = Settings.With(scale: Mathf.Max(0.6f, Settings.CharacterScale - 0.05f)); break;
                case DesktopCommand.Larger: Settings = Settings.With(scale: Mathf.Min(1.2f, Settings.CharacterScale + 0.05f)); break;
                case DesktopCommand.Slower: Settings = Settings.With(speed: Mathf.Max(20, Settings.WalkSpeed - 10)); break;
                case DesktopCommand.Faster: Settings = Settings.With(speed: Mathf.Min(160, Settings.WalkSpeed + 10)); break;
                case DesktopCommand.IdleFpsDown: Settings = Settings.With(restingFps: Mathf.Max(10, Settings.IdleFps - 1)); break;
                case DesktopCommand.IdleFpsUp: Settings = Settings.With(restingFps: Mathf.Min(24, Settings.IdleFps + 1)); break;
                case DesktopCommand.ActiveFpsDown: Settings = Settings.With(movingFps: Mathf.Max(Mathf.Max(15, Settings.IdleFps), Settings.ActiveFps - 1)); break;
                case DesktopCommand.ActiveFpsUp: Settings = Settings.With(movingFps: Mathf.Min(30, Settings.ActiveFps + 1)); break;
                case DesktopCommand.ToggleSmoothing: Settings = Settings.With(antialiasing: !Settings.SmoothEdges); break;
                case DesktopCommand.ResetSettings: Settings = Settings.With(scale: 1, speed: 80, restingFps: 24, movingFps: 30, antialiasing: true); break;
                default: return false;
            }
            return true;
        }

        private void SaveSettings()
        {
            if (!preferences.Save(Settings, out string error))
            {
                SettingsStatus = "No se pudieron guardar los cambios: " + error;
                Debug.LogWarning(SettingsStatus, this);
            }
            else { SettingsStatus = "Guardado automáticamente."; }
        }

        private void ModelChanged()
        {
            if (!modelLoader.IsLoaded)
            {
                SettingsStatus = modelLoader.LastError == null ? "Elegí tu primer archivo VRM para empezar."
                    : "No se pudo abrir el modelo guardado. Elegí otro archivo VRM.";
                Execute(DesktopCommand.OpenSettings);
                RefreshSettings();
                return;
            }
            ai.Bind(modelLoader.ModelIdentity);
            if (Expressions.Revision != modelLoader.Revision) { Expressions.Bind(modelLoader.Expressions, modelLoader.Revision); Expressions.Profile = modelLoader.FacialProfile; Expressions.SelectEmotion(0); }
            if (modelLoader.FacialProfileError != null) { SettingsStatus = "Perfil facial: " + modelLoader.FacialProfileError; }
            desktopWindow.SetCharacterName(Path.GetFileNameWithoutExtension(CurrentModel));
            chat.SetModel(modelLoader.ModelIdentity);
            Animator avatar = modelLoader.Instance != null ? modelLoader.Instance.GetComponent<Animator>() : null;
            desktopWindow.SetChatHead(avatar != null && avatar.isHuman ? avatar.GetBoneTransform(HumanBodyBones.Head) : null);
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-desktopBoniChatPreview") >= 0) { chat.Show(); }
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-desktopBoniAiPreview") >= 0) { Execute(DesktopCommand.OpenSettings); }
            if (modelLoader.LastError != null) { SettingsStatus = "Se usó el modelo predeterminado: " + modelLoader.LastError; }
            RefreshSettings();
        }

        private void RefreshAnimationChoices()
        {
            Animations.ClipIds = animationLibrary.Ids;
            Animations.ClipLabels = animationLibrary.Labels;
        }

        private void ApplyAnimationAssignments()
        {
            for (int index = 0; index < AnimationSettingsView.SlotNames.Length; index++)
            {
                var slot = (AnimationSlot)index;
                string id = Settings.Animations.Get(slot);
                bool available = animationLibrary.Find(id) != null;
                if (!available) { id = "default:" + slot; }
                AnimationClip clip = animationLibrary.Find(id);
                if (clip != null && characterAnimation.GetClip(slot) != clip) { characterAnimation.Assign(slot, clip); }
                bool flipped = available && Settings.Animations.IsFlipped(slot);
                characterAnimation.SetFlipped(slot, flipped);
                Animations.Flipped[index] = flipped;
                Animations.CurrentLabels[index] = animationLibrary.Label(id) + (flipped ? " · giro 180°" : "");
            }
            characterAnimation.ConfigureWalkVariants(IsWalkVariantAssigned(AnimationSlot.WalkBackward), IsWalkVariantAssigned(AnimationSlot.WalkSide));
            characterAnimation.ConfigureBodyActivities(animationLibrary.FindImportedByName("手持ち無沙汰"),
                animationLibrary.FindImportedByName("MP_001"), animationLibrary.FindImportedByName("MP_063"),
                animationLibrary.FindImportedByName(CharacterAnimationController.NigredouWaveClipName),
                animationLibrary.FindImportedByName(CharacterAnimationController.FloorRestClipName));
        }

        private bool IsWalkVariantAssigned(AnimationSlot slot)
        {
            string id = Settings.Animations.Get(slot);
            return !string.IsNullOrEmpty(id) && id != "default:" + slot && animationLibrary.Find(id) != null;
        }

        private async void LoadSavedAnimations()
        {
            Animations.Busy = true;
            try
            {
                if (Directory.Exists(animationFolder))
                {
                    foreach (string file in Directory.GetFiles(animationFolder, "*.bonianim"))
                    {
                        try { await animationLibrary.LoadBundleAsync(file); }
                        catch (Exception exception) { Debug.LogWarning("No se cargó un paquete de animaciones: " + exception.Message, this); }
                        if (this == null) { return; }
                    }
                }
                RefreshAnimationChoices(); ApplyAnimationAssignments();
            }
            finally { if (this != null) { Animations.Busy = false; RefreshSettings(); } }
            if (this != null)
            {
                string[] arguments = Environment.GetCommandLineArgs();
                int index = Array.IndexOf(arguments, "-desktopBoniImportAnimations");
                if (index >= 0 && index + 1 < arguments.Length) { ImportAnimations(arguments[index + 1]); }
            }
        }

        private void ExecuteAnimationRequest(AnimationRequest request)
        {
            if (!State.SettingsOpen || Animations.Busy) { return; }
            modelLoader.FacialPreview?.Stop();
            try
            {
                if (request.Kind == AnimationRequest.Operation.Import) { ImportAnimations(); return; }
                if (request.Kind == AnimationRequest.Operation.Preview)
                {
                    characterAnimation.Preview(request.Slot);
                    SettingsStatus = "Vista previa en el personaje; termina al cerrar el panel o al completar el ciclo.";
                }
                else if (request.Kind == AnimationRequest.Operation.StopPreview) { characterAnimation.StopPreview(); SettingsStatus = "Vista previa detenida."; }
                else if (request.Kind == AnimationRequest.Operation.Flip)
                {
                    Settings = Settings.With(animationChoices: Settings.Animations.WithFlipped(request.Slot, !Settings.Animations.IsFlipped(request.Slot)));
                    SaveSettings(); ApplyAnimationAssignments();
                }
                else
                {
                    string id = request.Kind == AnimationRequest.Operation.Reset ? "default:" + request.Slot : request.Id;
                    AnimationClip clip = animationLibrary.Find(id);
                    if (clip == null) { throw new InvalidOperationException("Esa animación ya no está disponible."); }
                    characterAnimation.Assign(request.Slot, clip);
                    Settings = Settings.With(animationChoices: Settings.Animations.With(request.Slot, id));
                    SaveSettings();
                    ApplyAnimationAssignments();
                    Debug.Log($"Animación asignada: {request.Slot} = {animationLibrary.Label(id)}.", this);
                }
            }
            catch (Exception exception) { SettingsStatus = "No se cambió la animación: " + exception.Message; Debug.LogWarning(SettingsStatus, this); }
            Animations.Previewing = characterAnimation.IsPreviewing;
            RefreshSettings();
        }

        private async void ImportAnimations(string sourcePath = null)
        {
            if (Animations.Busy) { return; }
            try
            {
                string source = sourcePath ?? desktopWindow.SelectAnimationFile();
                if (string.IsNullOrEmpty(source)) { return; }
                characterAnimation.StopPreview();
                Animations.Busy = true;
                SettingsStatus = "Importando animaciones con Unity… Podés seguir usando el personaje.";
                RefreshSettings();
                string bundle = await AnimationImportService.ImportAsync(source, animationFolder);
                if (this == null) { return; }
                await animationLibrary.LoadBundleAsync(bundle);
                if (this == null) { return; }
                RefreshAnimationChoices(); ApplyAnimationAssignments();
                SettingsStatus = "Animaciones importadas. Elegí una acción y su clip.";
                Debug.Log("Importación de animaciones completada: " + Path.GetFileName(bundle), this);
            }
            catch (Exception exception)
            {
                if (this == null) { return; }
                SettingsStatus = "No se importaron animaciones: " + exception.Message;
                Debug.LogWarning(SettingsStatus, this);
            }
            finally { if (this != null) { Animations.Busy = false; RefreshSettings(); } }
        }

        private async void SelectModel(string recentPath = null)
        {
            if (!State.SettingsOpen || LoadingModel) { return; }
            try
            {
                string path = recentPath ?? desktopWindow.SelectModelFile();
                if (string.IsNullOrEmpty(path)) { return; }
                string previousPath = CurrentModel;
                if (recentPath != null && string.Equals(path, previousPath, StringComparison.OrdinalIgnoreCase)) { return; }
                characterAnimation.StopPreview();
                SettingsStatus = "Cargando el nuevo modelo…";
                modelLoader.FacialPreview?.Stop();
                movement.PrepareModelChange();
                var loading = modelLoader.LoadAsync(path);
                RefreshSettings();
                await loading;
                if (this == null) { return; }
                Settings = Settings.WithLoadedModel(modelLoader.CurrentPath, previousPath);
                SaveSettings();
            }
            catch (Exception exception)
            {
                if (this == null) { return; }
                SettingsStatus = recentPath != null && exception is FileNotFoundException
                    ? "No se encuentra este VRM. Si lo moviste, volvé a elegirlo con «Elegir archivo VRM»."
                    : "No se cambió el modelo: " + exception.Message;
                Debug.LogWarning(SettingsStatus, this);
            }
            if (this != null) { RefreshSettings(); }
        }

        private void ExecuteExpressionRequest(ExpressionRequest request)
        {
            if (request.Kind == ExpressionRequest.Operation.Stop)
            { modelLoader.FacialPreview?.Stop(); RefreshSettings(); return; }
            if (!State.SettingsOpen || LoadingModel || request.Revision != modelLoader.Revision) { return; }
            if (request.Kind == ExpressionRequest.Operation.Emotion)
            { modelLoader.FacialPreview?.Stop(); Expressions.SelectEmotion(request.Value); }
            else if (request.Kind == ExpressionRequest.Operation.Assign || request.Kind == ExpressionRequest.Operation.Unassign)
            {
                bool remove = request.Kind == ExpressionRequest.Operation.Unassign;
                if (!remove && !FacialProfile.CanAssign(Expressions.Selected)) { return; }
                var profile = modelLoader.FacialProfile.Copy();
                profile.Assign((FacialEmotion)Expressions.EmotionIndex, remove ? null : Expressions.Selected, Expressions.Intensity / 100f);
                if (modelLoader.SaveFacialProfile(profile, out string error))
                { Expressions.Profile = profile; SettingsStatus = "Perfil facial guardado para este modelo."; }
                else { SettingsStatus = "No se pudo guardar el perfil facial: " + error; }
            }
            else if (request.Kind == ExpressionRequest.Operation.Select)
            { modelLoader.FacialPreview?.Stop(); Expressions.Select(request.Value); }
            else if (request.Kind == ExpressionRequest.Operation.Intensity)
            { Expressions.Adjust(request.Value); modelLoader.FacialPreview?.SetIntensity(Expressions.Intensity / 100f); }
            else if (request.Kind == ExpressionRequest.Operation.Preview)
            {
                characterAnimation.StopPreview();
                modelLoader.FacialPreview?.Begin(Expressions.SelectedIndex, Expressions.Intensity / 100f);
            }
            RefreshSettings();
        }
        private void RefreshSettings()
        {
            Expressions.Busy = LoadingModel;
            Expressions.Previewing = modelLoader.FacialPreview != null && modelLoader.FacialPreview.Active;
            desktopWindow.UpdateSettingsPanel(Settings, CurrentModel, SettingsStatus, LoadingModel, Animations, Expressions, AiSettings);
        }
        public bool ShowNativeSettings() => desktopWindow.ShowSettingsPanel(Settings, CurrentModel, SettingsStatus, LoadingModel, Animations, Expressions, AiSettings);
        public void HideNativeSettings() { desktopWindow.HideSettingsPanel(); }

        public bool ShowNativePanel() => desktopWindow.ShowControlPanel(State.WalkingPaused, State.LowQuality, State.Pinned);
        public void HideNativePanel() { desktopWindow.HideControlPanel(); }

        private void OnDisable()
        {
            modelLoader?.FacialPreview?.Stop();
            chat?.Close();
            if (State == null) { return; }
            if (menu != null) { menu.Close(); }
            if (settingsPanel != null) { settingsPanel.Close(); }
            if (modelLoader != null) { modelLoader.Changed -= ModelChanged; }
            if (desktopWindow != null) { desktopWindow.SetOverlayHitTest(null); desktopWindow.SetOverlayOpen(false); desktopWindow.SetHidden(false); }
            if (frameRateLimiter != null) { frameRateLimiter.SetHidden(false); }
            if (movement != null) { movement.SetControls(false, false); }
        }
        private void OnDestroy() { animationLibrary?.Dispose(); if (ai != null) { ai.Changed -= RefreshSettings; ai.State.Speech.Dispose(); ai.Dispose(); } }
    }
}
