using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DesktopBoni.Window
{
    [DefaultExecutionOrder(-200)]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Camera))]
    public sealed class TransparentWindow : MonoBehaviour
    {
        public int SelectedVoiceKey
        {
            get
            {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
                return nativeWindow?.SelectedVoiceKey ?? 0;
#else
                return 0;
#endif
            }
        }
        [SerializeField, Range(1, 255)] private int alphaThreshold = 24;
        [SerializeField, Range(5, 30)] private int samplesPerSecond = 15;
        private Camera viewCamera;
        private CameraClearFlags originalClearFlags;
        private Color originalBackground;
        private bool originalHdr;
        private bool originalMsaa;
        private bool hasStarted;
        private bool initialized;
        private ClickThroughPolicy policy;
        private Material maskMaterial;
        private RenderTexture maskTexture;
        private Texture2D fallbackTexture;
        private byte[] alpha;
        private bool maskReady;
        private bool topRowFirst;
        private bool pointerOverCharacter;
        private AsyncGPUReadbackRequest pendingRequest;
        private bool readbackPending;
        private bool useAsyncReadback;
        private Action<AsyncGPUReadbackRequest> readbackCallback;
        private float nextSampleTime;
        private int maskWidth;
        private int maskHeight;
        private readonly DesktopPlatform[] simulatedPlatforms = new DesktopPlatform[1];
        private Func<int, int, int, int, bool> overlayHitTest;
        private bool hidden;
        private bool coveredByFullscreen;
        public bool IsInputProtected { get; private set; }
        public bool IsPresentationSuppressed => hidden || coveredByFullscreen;
        private bool cameraWasEnabled;
        private int lastMenuInputFrame = -1;
        private Transform chatHead;

#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        private Win32Window nativeWindow;
#endif
        public bool IsClickThrough { get; private set; } = true;
        public bool IsPointerOverCharacter => pointerOverCharacter;
        public bool CanRecoverHidden
        {
            get
            {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
                return nativeWindow != null && nativeWindow.CanRecoverHidden;
#else
                return false;
#endif
            }
        }
        public IReadOnlyList<DesktopPlatform> Platforms
        {
            get
            {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
                return nativeWindow != null ? nativeWindow.Platforms : Array.Empty<DesktopPlatform>();
#else
                simulatedPlatforms[0] = new DesktopPlatform(-1, Screen.width * 0.15f, Screen.width * 0.85f, Screen.height * 0.5f, Screen.width * 0.15f);
                return simulatedPlatforms;
#endif
            }
        }
        public bool IsSimulation
        {
            get
            {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
                return false;
#else
                return true;
#endif
            }
        }

        public bool IsPlatformMinimizedOrClosed(long id)
        {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            return nativeWindow != null && nativeWindow.IsPlatformMinimizedOrClosed(id);
#else
            return false;
#endif
        }

        private void Start() { hasStarted = true; Initialize(); }
        private void OnEnable() { if (hasStarted) { Initialize(); } }

        private void Initialize()
        {
            viewCamera = GetComponent<Camera>();
            originalClearFlags = viewCamera.clearFlags;
            originalBackground = viewCamera.backgroundColor;
            originalHdr = viewCamera.allowHDR;
            originalMsaa = viewCamera.allowMSAA;
            viewCamera.clearFlags = CameraClearFlags.SolidColor;
            viewCamera.backgroundColor = Color.clear;
            viewCamera.allowHDR = false;
            viewCamera.allowMSAA = true;
            initialized = true;
            policy = new ClickThroughPolicy();
            nextSampleTime = 0;
            try
            {
                if (GraphicsSettings.currentRenderPipeline != null) { throw new InvalidOperationException("TransparentWindow requiere Built-in Render Pipeline."); }
                Shader shader = Resources.Load<Shader>("PointerAlpha");
                if (shader == null || !shader.isSupported) { throw new InvalidOperationException("No se puede usar el shader de detección del cursor."); }
                maskMaterial = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
                readbackCallback = OnReadbackCompleted;
                useAsyncReadback = SystemInfo.supportsAsyncGPUReadback;
                if (useAsyncReadback) { CalibrateReadbackOrigin(); }
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
                nativeWindow = Win32Window.Create(IsOpaqueClientPoint, IsOverlayClientPoint);
#endif
                Debug.Log(IsSimulation ? "Ventana en simulación; se conserva el Editor."
                    : "Ventana transparente activa. Ctrl+Alt+Q cierra el prototipo.", this);
            }
            catch (Exception exception) { Debug.LogException(exception, this); enabled = false; }
        }

        private void Update()
        {
            if (!initialized) { return; }
            int x, y, width, height;
            bool held;
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            if (nativeWindow == null) { return; }
            if (nativeWindow.IsExitRequested) { Application.Quit(); return; }
            bool wasSuppressed = IsPresentationSuppressed;
            bool wasProtected = IsInputProtected;
            IsInputProtected = nativeWindow.RefreshInputProtection();
            coveredByFullscreen = IsInputProtected && nativeWindow.CoversFullscreenMonitor;
            UpdatePresentation(wasSuppressed);
            if (wasProtected != IsInputProtected)
            { Debug.Log(IsInputProtected ? "Juego o pantalla completa en primer plano: movimiento e interacción suspendidos." : "Movimiento e interacción restaurados al salir del juego o de pantalla completa.", this); }
            if (hidden) { return; }
            bool inside = nativeWindow.TryGetPointer(out x, out y, out width, out height) && !IsInputProtected;
            held = Win32Window.IsPointerButtonDown;
#else
            width = Screen.width;
            height = Screen.height;
            Vector3 cursor = UnityEngine.Input.mousePosition;
            x = Mathf.FloorToInt(cursor.x);
            y = height - 1 - Mathf.FloorToInt(cursor.y);
            bool inside = x >= 0 && y >= 0 && x < width && y < height;
            held = UnityEngine.Input.GetMouseButton(0) || UnityEngine.Input.GetMouseButton(1) || UnityEngine.Input.GetMouseButton(2);
#endif
            byte value = 0;
            bool valid = maskReady && inside && maskTexture != null;
            if (valid && PointerPixelMapper.TryMap(x, y, width, height, maskTexture.width, maskTexture.height, out int px, out int py))
            {
                value = AlphaMaskHitTest.Sample(alpha, maskTexture.width, maskTexture.height, px, py, topRowFirst);
            }
            else { valid = false; }
            pointerOverCharacter = valid && value >= alphaThreshold;
            if (inside && IsOverlayClientPoint(x, y, width, height)) { value = 255; valid = true; pointerOverCharacter = false; }
            IsClickThrough = policy.Evaluate(value, (byte)Mathf.Clamp(alphaThreshold, 1, 255), valid, held, IsInputProtected);
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            if (nativeWindow.IsMouseCaptured) { IsClickThrough = false; }
            try { nativeWindow.SetClickThrough(IsClickThrough); }
            catch (Exception exception) { Debug.LogException(exception, this); enabled = false; }
#endif
        }

        public bool TryReadDesktopFrame(bool followPointerMonitor, out DesktopFrame frame)
        {
            frame = default;
            if (!initialized) { return false; }
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            return nativeWindow != null && nativeWindow.TryReadDesktopFrame(followPointerMonitor, out frame);
#else
            Vector3 cursor = UnityEngine.Input.mousePosition;
            var pointer = new Vector2(cursor.x, Screen.height - cursor.y);
            bool held = UnityEngine.Input.GetMouseButton(0);
            frame = new DesktopFrame(new RectInt(0, 0, Screen.width, Screen.height),
                new RectInt(0, 0, Screen.width, Screen.height), pointer, pointer,
                UnityEngine.Input.GetMouseButtonDown(0) && IsPointerOverCharacter, held,
                UnityEngine.Input.GetMouseButtonUp(0), held && !Application.isFocused);
            return true;
#endif
        }

        public void MoveDesktopWindow(Vector2 position)
        {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            if (nativeWindow == null) { return; }
            try { nativeWindow.MoveTo(Mathf.RoundToInt(position.x), Mathf.RoundToInt(position.y)); }
            catch (Exception exception) { Debug.LogException(exception, this); enabled = false; }
#endif
        }

        public void EndDragCapture()
        {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            nativeWindow?.EndMouseCapture();
#endif
        }

        public bool TryGetClientPointer(out Vector2 point, out Vector2 size)
        {
            point = size = Vector2.zero;
            if (!initialized || hidden) { return false; }
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            if (nativeWindow == null) { return false; }
            nativeWindow.TryGetPointer(out int x, out int y, out int width, out int height);
            point = new Vector2(x, y); size = new Vector2(width, height);
#else
            Vector3 cursor = UnityEngine.Input.mousePosition;
            point = new Vector2(cursor.x, Screen.height - cursor.y); size = new Vector2(Screen.width, Screen.height);
#endif
            return size.x > 0 && size.y > 0;
        }

        public void SetOverlayHitTest(Func<int, int, int, int, bool> value) { overlayHitTest = value; }

        private bool IsOverlayClientPoint(int x, int y, int width, int height) => overlayHitTest != null && overlayHitTest(x, y, width, height);

        public bool TryDequeueCommand(out DesktopCommand command)
        {
            command = DesktopCommand.None;
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            return nativeWindow != null && nativeWindow.TryDequeueCommand(out command);
#else
            if (lastMenuInputFrame != Time.frameCount && UnityEngine.Input.GetMouseButtonUp(1) && IsPointerOverCharacter)
            {
                lastMenuInputFrame = Time.frameCount;
                command = DesktopCommand.ToggleMenu;
            }
            return command != DesktopCommand.None;
#endif
        }

        public void SetOverlayOpen(bool value)
        {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            nativeWindow?.SetOverlayOpen(value);
#endif
        }

        public void SetHidden(bool value)
        {
            if (hidden == value || viewCamera == null) { return; }
            bool wasSuppressed = IsPresentationSuppressed;
            hidden = value;
            if (hidden) { EndDragCapture(); }
            UpdatePresentation(wasSuppressed);
        }

        private void UpdatePresentation(bool wasSuppressed)
        {
            bool suppress = IsPresentationSuppressed;
            if (suppress == wasSuppressed) { return; }
            if (suppress) { cameraWasEnabled = viewCamera.enabled; viewCamera.enabled = false; }
            else { viewCamera.enabled = cameraWasEnabled; }
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            nativeWindow?.SetVisible(!suppress);
#endif
        }

        public void SetPinned(bool value)
        {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            nativeWindow?.SetPinned(value);
#endif
        }

        public void UpdateTrayStatus(bool paused, bool lowQuality, bool isHidden)
        {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            nativeWindow?.UpdateTrayStatus(paused, lowQuality, isHidden);
#endif
        }

        public bool ShowControlPanel(bool paused, bool lowQuality, bool pinned)
        {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            return nativeWindow != null && nativeWindow.ShowControlPanel(GetNormalizedCharacterBounds(), paused, lowQuality, pinned);
#else
            return false;
#endif
        }

        public void UpdateControlPanel(bool paused, bool lowQuality, bool pinned)
        {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            nativeWindow?.UpdateControlPanel(paused, lowQuality, pinned);
#endif
        }

        public void SetChatHead(Transform head) { chatHead = head; }

        public bool ShowChat(DesktopBoni.Core.ChatSession session, Vector2 position, bool seated, bool ready, bool inputOpen)
        {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            return nativeWindow != null && nativeWindow.ShowChat(session, GetNormalizedCharacterBounds(4), GetChatHead(), position, seated, ready, inputOpen);
#else
            return false;
#endif
        }

        public bool IsChatInputOpen
        {
            get
            {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
                return nativeWindow != null && nativeWindow.IsChatInputOpen;
#else
                return false;
#endif
            }
        }

        public bool IsChatFocused
        {
            get
            {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
                return nativeWindow != null && nativeWindow.IsChatFocused;
#else
                return false;
#endif
            }
        }
        internal System.Threading.Tasks.Task<string> CaptureMonitorAsync(bool primary)
            => CaptureMonitorAsync(primary, null);

        internal System.Threading.Tasks.Task<string> CaptureMonitorAsync(bool primary, System.Func<DesktopBoni.AI.ScreenFingerprint, bool> changed)
        {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            if (nativeWindow != null) { return nativeWindow.CaptureMonitorAsync(primary, changed); }
#endif
            throw new InvalidOperationException("La captura está disponible en DesktopBoni para Windows.");
        }

        public void TickChat(double elapsed, Vector2 position, bool seated, bool ready)
        {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            nativeWindow?.TickChat(GetNormalizedCharacterBounds(4), GetChatHead(), elapsed, position, seated, ready);
#endif
        }
        public void HideChat()
        {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            nativeWindow?.HideChat();
#endif
        }
        private Vector2 GetChatHead()
        {
            if (chatHead != null && viewCamera != null)
            {
                Vector3 head = viewCamera.WorldToViewportPoint(chatHead.position);
                if (head.z > 0) { return new Vector2(head.x, 1 - head.y); }
            }
            Rect bounds = GetNormalizedCharacterBounds(4);
            return new Vector2(bounds.center.x, bounds.yMin + bounds.height * .14f);
        }
        public Rect GetCharacterClientBounds()
        {
            Rect bounds = GetNormalizedCharacterBounds(4);
            return new Rect(bounds.x * Screen.width, bounds.y * Screen.height, bounds.width * Screen.width, bounds.height * Screen.height);
        }

        public void HideControlPanel()
        {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            nativeWindow?.HideControlPanel();
#endif
        }

        public void SetCharacterName(string value)
        {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            nativeWindow?.SetCharacterName(value);
#endif
        }

        public bool ShowSettingsPanel(DesktopBoni.Config.CompanionPreferences preferences, string model, string status, bool busy, DesktopBoni.Core.AnimationSettingsView animations = null, DesktopBoni.Core.ExpressionSettingsView expressions = null, DesktopBoni.AI.AiSettingsState ai = null)
        {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            return nativeWindow != null && nativeWindow.ShowSettingsPanel(preferences, model, status, busy, animations, expressions, ai);
#else
            return false;
#endif
        }
        public void UpdateSettingsPanel(DesktopBoni.Config.CompanionPreferences preferences, string model, string status, bool busy, DesktopBoni.Core.AnimationSettingsView animations = null, DesktopBoni.Core.ExpressionSettingsView expressions = null, DesktopBoni.AI.AiSettingsState ai = null)
        {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            nativeWindow?.UpdateSettingsPanel(preferences, model, status, busy, animations, expressions, ai);
#endif
        }
        public void HideSettingsPanel()
        {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            nativeWindow?.HideSettingsPanel();
#endif
        }
        public string SelectModelFile()
        {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            return nativeWindow?.SelectModelFile();
#elif UNITY_EDITOR
            return UnityEditor.EditorUtility.OpenFilePanel("Elegir un VRM local", "", "vrm");
#else
            return null;
#endif
        }
        public string SelectAnimationFile()
        {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            return nativeWindow?.SelectAnimationFile();
#elif UNITY_EDITOR
            return UnityEditor.EditorUtility.OpenFilePanel("Importar animaciones", "", "");
#else
            return null;
#endif
        }

        private Rect GetNormalizedCharacterBounds(int stride = 1)
        {
            if (!maskReady || alpha == null || maskWidth < 1 || maskHeight < 1) { return new Rect(0.25f, 0.2f, 0.5f, 0.75f); }
            int left = maskWidth, top = maskHeight, right = -1, bottom = -1;
            for (int y = 0; y < maskHeight; y += stride)
            {
                int row = (topRowFirst ? y : maskHeight - 1 - y) * maskWidth;
                for (int x = 0; x < maskWidth; x += stride)
                {
                    if (alpha[row + x] < alphaThreshold) { continue; }
                    left = Mathf.Min(left, Mathf.Max(0, x - stride + 1)); right = Mathf.Max(right, Mathf.Min(maskWidth - 1, x + stride - 1));
                    top = Mathf.Min(top, Mathf.Max(0, y - stride + 1)); bottom = Mathf.Max(bottom, Mathf.Min(maskHeight - 1, y + stride - 1));
                }
            }
            return right >= left ? new Rect(left / (float)maskWidth, top / (float)maskHeight,
                (right - left + 1) / (float)maskWidth, (bottom - top + 1) / (float)maskHeight)
                : new Rect(0.25f, 0.2f, 0.5f, 0.75f);
        }

        public void RecoverDesktopWindow()
        {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            nativeWindow?.RecoverToWorkArea();
#endif
        }

        public Rect GetVisibleClientArea()
        {
            if (!TryReadDesktopFrame(false, out DesktopFrame frame)) { return new Rect(0, 0, Screen.width, Screen.height); }
            float xMin = Mathf.Max(0, frame.WorkArea.xMin - frame.Window.x);
            float yMin = Mathf.Max(0, frame.WorkArea.yMin - frame.Window.y);
            float xMax = Mathf.Min(frame.Window.width, frame.WorkArea.xMax - frame.Window.x);
            float yMax = Mathf.Min(frame.Window.height, frame.WorkArea.yMax - frame.Window.y);
            float sx = Screen.width / (float)Mathf.Max(1, frame.Window.width), sy = Screen.height / (float)Mathf.Max(1, frame.Window.height);
            return Rect.MinMaxRect(xMin * sx, yMin * sy, xMax * sx, yMax * sy);
        }

        private bool IsOpaqueClientPoint(int x, int y, int width, int height)
        {
            if (IsOverlayClientPoint(x, y, width, height)) { return true; }
            return maskReady && PointerPixelMapper.TryMap(x, y, width, height, maskWidth, maskHeight, out int px, out int py)
                && AlphaMaskHitTest.Sample(alpha, maskWidth, maskHeight, px, py, topRowFirst) >= alphaThreshold;
        }

        private void OnRenderImage(RenderTexture source, RenderTexture destination)
        {
            Graphics.Blit(source, destination);
            if (!initialized || maskMaterial == null || readbackPending || Time.unscaledTime < nextSampleTime) { return; }
            if (maskTexture == null || maskTexture.width != source.width || maskTexture.height != source.height)
            {
                ReleaseMask();
                maskTexture = new RenderTexture(source.width, source.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear)
                    { name = "CharacterAlphaMask", hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Point };
                if (!maskTexture.Create()) { Debug.LogError("No se pudo crear la máscara de alfa.", this); enabled = false; return; }
                alpha = new byte[source.width * source.height];
                maskWidth = source.width;
                maskHeight = source.height;
            }
            nextSampleTime = Time.unscaledTime + 1f / Mathf.Clamp(samplesPerSecond, 5, 30);
            RenderTexture previous = RenderTexture.active;
            try { Graphics.Blit(source, maskTexture, maskMaterial); }
            finally { RenderTexture.active = previous; }
            if (useAsyncReadback)
            {
                readbackPending = true;
                pendingRequest = AsyncGPUReadback.Request(maskTexture, 0, TextureFormat.RGBA32, readbackCallback);
            }
            else { ReadSynchronously(); }
        }

        private void OnReadbackCompleted(AsyncGPUReadbackRequest request)
        {
            readbackPending = false;
            if (!this || !initialized || !isActiveAndEnabled) { return; }
            if (request.hasError)
            {
                useAsyncReadback = false;
                maskReady = false;
                Debug.LogWarning("Lectura GPU asíncrona no disponible; se usará lectura síncrona limitada en frecuencia.", this);
                return;
            }
            var pixels = request.GetData<Color32>();
            for (int index = 0; index < alpha.Length; index++) { alpha[index] = pixels[index].a; }
            maskReady = true;
        }

        private void ReadSynchronously()
        {
            if (fallbackTexture == null)
            {
                fallbackTexture = new Texture2D(maskTexture.width, maskTexture.height, TextureFormat.RGBA32, false, true)
                    { hideFlags = HideFlags.HideAndDontSave };
            }
            RenderTexture previous = RenderTexture.active;
            try
            {
                RenderTexture.active = maskTexture;
                fallbackTexture.ReadPixels(new Rect(0, 0, maskTexture.width, maskTexture.height), 0, 0, false);
                var pixels = fallbackTexture.GetPixelData<Color32>(0);
                for (int index = 0; index < alpha.Length; index++) { alpha[index] = pixels[index].a; }
                topRowFirst = false;
                maskReady = true;
            }
            finally { RenderTexture.active = previous; }
        }

        private void CalibrateReadbackOrigin()
        {
            // One tiny startup read avoids assuming a graphics API's row ordering.
            var pattern = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
            var source = new RenderTexture(2, 2, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            var target = new RenderTexture(2, 2, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            RenderTexture previous = RenderTexture.active;
            try
            {
                pattern.SetPixels(new[] { Color.red, Color.red, Color.green, Color.green });
                pattern.Apply();
                source.Create(); target.Create();
                Graphics.Blit(pattern, source);
                Graphics.Blit(source, target, maskMaterial);
                var request = AsyncGPUReadback.Request(target, 0, TextureFormat.RGBA32);
                request.WaitForCompletion();
                if (request.hasError) { useAsyncReadback = false; return; }
                Color32 first = request.GetData<Color32>()[0];
                topRowFirst = first.g > first.r;
            }
            finally
            {
                RenderTexture.active = previous;
                source.Release(); target.Release();
                Destroy(source); Destroy(target); Destroy(pattern);
            }
        }

        private void ReleaseMask()
        {
            maskReady = false;
            if (maskTexture != null) { maskTexture.Release(); Destroy(maskTexture); }
            if (fallbackTexture != null) { Destroy(fallbackTexture); }
            maskTexture = null;
            fallbackTexture = null;
            alpha = null;
        }

        [ContextMenu("Log Pointer Simulation State")]
        private void LogSimulationState() { Debug.Log($"Simulación: {IsSimulation}; sobre personaje: {IsPointerOverCharacter}; click-through: {IsClickThrough}", this); }

        private void OnDisable()
        {
            initialized = false;
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            nativeWindow?.Dispose(); nativeWindow = null;
#endif
            if (readbackPending) { pendingRequest.WaitForCompletion(); readbackPending = false; }
            ReleaseMask();
            if (maskMaterial != null) { Destroy(maskMaterial); maskMaterial = null; }
            pointerOverCharacter = false;
            IsClickThrough = true;
            if (viewCamera == null) { return; }
            if (IsPresentationSuppressed) { viewCamera.enabled = cameraWasEnabled; }
            hidden = coveredByFullscreen = IsInputProtected = false;
            viewCamera.clearFlags = originalClearFlags;
            viewCamera.backgroundColor = originalBackground;
            viewCamera.allowHDR = originalHdr;
            viewCamera.allowMSAA = originalMsaa;
        }
    }
}
