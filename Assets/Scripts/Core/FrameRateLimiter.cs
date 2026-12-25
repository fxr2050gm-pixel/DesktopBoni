using System;
using UnityEngine;

namespace DesktopBoni.Core
{
    [DefaultExecutionOrder(-180)]
    [DisallowMultipleComponent]
    public sealed class FrameRateLimiter : MonoBehaviour
    {
        [SerializeField, Range(15, 60)] private int activeFrameRate = 30;
        [SerializeField, Range(10, 30)] private int idleFrameRate = 24;
        [SerializeField] private bool smoothEdges = true;
        private int previousFrameRate;
        private int previousVSync;
        private int previousAntiAliasing;
        private bool previousRunInBackground;
        private bool initialized;
        private bool activeRequested;
        private bool lowQuality;
        private bool hidden;
        public bool IsLowQuality => lowQuality;
        public void Configure(int restingFps, int movingFps, bool antialiasing)
        {
            idleFrameRate = Mathf.Clamp(restingFps, 10, 24);
            activeFrameRate = Mathf.Clamp(movingFps, Mathf.Max(15, idleFrameRate), 30);
            smoothEdges = antialiasing;
            SetLowQuality(lowQuality);
        }

        private void Start()
        {
            previousFrameRate = Application.targetFrameRate;
            previousVSync = QualitySettings.vSyncCount;
            previousAntiAliasing = QualitySettings.antiAliasing;
            previousRunInBackground = Application.runInBackground;
            lowQuality = Array.IndexOf(Environment.GetCommandLineArgs(), "-desktopBoniLowQuality") >= 0;
            initialized = true;
            QualitySettings.vSyncCount = 0;
            QualitySettings.antiAliasing = !lowQuality && smoothEdges ? 2 : 0;
            Application.runInBackground = true;
            SetActive(activeRequested);
            Debug.Log($"Calidad: {Screen.width}x{Screen.height}; MSAA={QualitySettings.antiAliasing}; FPS reposo={(lowQuality ? 15 : Mathf.Clamp(idleFrameRate, 10, 30))}; FPS activo={Mathf.Clamp(activeFrameRate, 15, 60)}.", this);
        }

        public void SetActive(bool isActive)
        {
            activeRequested = isActive;
            ApplyFrameRate();
        }

        public void SetLowQuality(bool value)
        {
            bool changed = lowQuality != value;
            int previousMsaa = QualitySettings.antiAliasing, previousFps = Application.targetFrameRate;
            lowQuality = value;
            if (!initialized) { return; }
            QualitySettings.antiAliasing = !lowQuality && smoothEdges ? 2 : 0;
            ApplyFrameRate();
            if (changed || previousMsaa != QualitySettings.antiAliasing || previousFps != Application.targetFrameRate)
            { Debug.Log($"Rendimiento aplicado: MSAA={QualitySettings.antiAliasing}; FPS reposo={idleFrameRate}; FPS activo={activeFrameRate}; límite actual={Application.targetFrameRate}.", this); }
        }

        public void SetHidden(bool value) { hidden = value; ApplyFrameRate(); }

        private void ApplyFrameRate()
        {
            if (!initialized) { return; }
            Application.targetFrameRate = hidden ? 5 : activeRequested ? Mathf.Clamp(activeFrameRate, 15, 60)
                : lowQuality ? 15 : Mathf.Clamp(idleFrameRate, 10, 30);
        }

        private void OnDestroy()
        {
            if (!initialized) { return; }
            Application.targetFrameRate = previousFrameRate;
            Application.runInBackground = previousRunInBackground;
            QualitySettings.vSyncCount = previousVSync;
            QualitySettings.antiAliasing = previousAntiAliasing;
        }
    }
}
