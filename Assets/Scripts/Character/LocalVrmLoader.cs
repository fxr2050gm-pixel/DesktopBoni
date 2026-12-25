using System;
using System.IO;
using System.Threading.Tasks;
using DesktopBoni.Core;
using DesktopBoni.Config;
using UniVRM10;
using UnityEngine;

namespace DesktopBoni.Character
{
    [DefaultExecutionOrder(-130)]
    [DisallowMultipleComponent]
    public sealed class LocalVrmLoader : MonoBehaviour
    {
        [SerializeField] private string modelPath = "";
        [SerializeField] private FrameRateLimiter frameRateLimiter;
        [SerializeField] private Vector3 modelRotation = new Vector3(0, 180, 0);
        private Vrm10Instance loadedModel;
        private bool destroyed;
        public bool IsLoaded => loadedModel != null;
        public Vrm10Instance Instance => loadedModel;
        public ExpressionCatalog Expressions { get; private set; } = ExpressionCatalog.Empty;
        public FacialCompatibility FacialCompatibility { get; private set; }
        public ExpressionPreview FacialPreview { get; private set; }
        public FacialProfile FacialProfile { get; private set; } = new FacialProfile();
        public string FacialProfileError { get; private set; }
        private FacialProfileStore facialStore;
        private string facialFolder;
        public void SetFacialProfileFolder(string folder) { facialFolder = folder; }
        public bool SaveFacialProfile(FacialProfile profile, out string error)
        {
            error = null;
            if (facialStore == null) { error = "No hay un modelo cargado."; return false; }
            if (!facialStore.Save(profile, out error)) { return false; }
            FacialPreview?.Stop(); FacialProfile = profile; FacialProfileError = null;
            return true;
        }
        public Bounds ModelBounds { get; private set; }
        public int Revision { get; private set; }
        public bool IsLoading { get; private set; }
        public string CurrentPath { get; private set; } = "";
        public string ModelIdentity { get; private set; } = "";
        public string LastError { get; private set; }
        public bool IsDefaultModel => !string.IsNullOrWhiteSpace(modelPath) && string.Equals(CurrentPath,
            Path.GetFullPath(Path.IsPathRooted(modelPath) ? modelPath : Path.Combine(Application.dataPath, "..", modelPath)), StringComparison.OrdinalIgnoreCase);
        private string startupPath;
        public event Action Changed;

        public void SetStartupPath(string value) { startupPath = value; }

        private async void Start()
        {
            try
            {
                string path = string.IsNullOrEmpty(startupPath) ? modelPath : startupPath;
                if (string.IsNullOrWhiteSpace(path)) { Changed?.Invoke(); return; }
                await LoadAsync(path);
            }
            catch (Exception exception)
            {
                string startupError = exception.Message;
                LastError = startupError;
                Debug.LogWarning("No se pudo abrir el modelo guardado: " + exception.Message, this);
                if (!string.IsNullOrEmpty(startupPath) && !string.IsNullOrWhiteSpace(modelPath))
                {
                    try { await LoadAsync(modelPath); LastError = startupError; }
                    catch (Exception fallback) { LastError = fallback.Message; Debug.LogException(fallback, this); }
                }
                Changed?.Invoke();
            }
        }

        public async Task LoadAsync(string requestedPath)
        {
            if (IsLoading) { throw new InvalidOperationException("Ya se está cargando un modelo."); }
            string path = LocalModelPath.Resolve(requestedPath, Path.Combine(Application.dataPath, ".."));
            IsLoading = true;
            if (frameRateLimiter != null) { frameRateLimiter.SetActive(true); }
            Vrm10Instance candidate = null;
            try
            {
                string identity = await Task.Run(() => FacialProfileStore.Identify(path));
                // Unity Humanoid retargets directly to the model's own Avatar; no extra ControlRig is needed.
                Vrm10Instance instance = await Vrm10.LoadPathAsync(path, canLoadVrm0X: true,
                    controlRigGenerationOption: ControlRigGenerationOption.None, showMeshes: false);
                candidate = instance;
                if (instance == null) { throw new InvalidOperationException("UniVRM no devolvió un personaje."); }
                if (destroyed || this == null)
                {
                    Destroy(instance.gameObject);
                    return;
                }
                ValidateTextures(instance);
                var scan = System.Diagnostics.Stopwatch.StartNew();
                ExpressionCatalog expressions = ExpressionCatalog.Build(instance);
                var compatibility = new FacialCompatibility(instance);
                scan.Stop();
                var candidateStore = new FacialProfileStore(facialFolder ?? Path.Combine(Application.persistentDataPath, "FacialProfiles"), identity);
                FacialProfile candidateProfile = candidateStore.Load(expressions, out string profileError);
                Debug.Log($"Catálogo facial: {expressions.AvailableCount}/{expressions.Entries.Count} expresiones con vínculos efectivos; {scan.ElapsedMilliseconds} ms al cargar.", this);
                instance.transform.SetParent(transform, false);
                instance.transform.localPosition = Vector3.zero;
                instance.transform.localRotation = Quaternion.Euler(modelRotation);
                instance.transform.localScale = Vector3.one;
                Renderer[] renderers = instance.GetComponentsInChildren<Renderer>(true);
                Bounds bounds = new Bounds(transform.position, Vector3.zero);
                bool found = false;
                foreach (Renderer modelRenderer in renderers)
                {
                    if (!found) { bounds = modelRenderer.bounds; found = true; }
                    else { bounds.Encapsulate(modelRenderer.bounds); }
                }
                if (!found || bounds.size.y < 0.1f) { throw new InvalidDataException("El VRM no contiene una figura visible válida."); }
                CharacterAnimationController animationController = GetComponent<CharacterAnimationController>();
                if (animationController != null) { animationController.Initialize(instance.GetComponent<Animator>()); }
                Vrm10Instance previous = loadedModel;
                FacialPreview?.Stop();
                loadedModel = instance;
                Expressions = expressions; FacialCompatibility = compatibility;
                facialStore = candidateStore; FacialProfile = candidateProfile; FacialProfileError = profileError;
                FacialPreview = new ExpressionPreview(instance, expressions);
                candidate = null;
                ModelBounds = bounds;
                CurrentPath = path;
                ModelIdentity = identity;
                LastError = null;
                Revision++;
                instance.GetComponent<UniGLTF.RuntimeGltfInstance>().ShowMeshes();
                if (previous != null) { previous.gameObject.SetActive(false); Destroy(previous.gameObject); }
                Changed?.Invoke();
                Debug.Log("VRM local cargado. Los modelos 0.x se convierten a 1.0 en memoria.", this);
            }
            finally
            {
                IsLoading = false;
                if (candidate != null) { Destroy(candidate.gameObject); }
                if (!destroyed && frameRateLimiter != null)
                {
                    CharacterAnimationController animationController = GetComponent<CharacterAnimationController>();
                    frameRateLimiter.SetActive(animationController != null && animationController.IsActive);
                }
            }
        }

        private void ValidateTextures(Vrm10Instance instance)
        {
            // This inspection runs only once after loading, never in the frame loop.
            foreach (Renderer modelRenderer in instance.GetComponentsInChildren<Renderer>(true))
            {
                foreach (Material material in modelRenderer.sharedMaterials)
                {
                    if (material == null) { continue; }
                    foreach (string property in material.GetTexturePropertyNames())
                    {
                        Texture texture = material.GetTexture(property);
                        if (texture != null && (texture.width > 2048 || texture.height > 2048))
                        {
                            throw new InvalidDataException("El modelo contiene texturas mayores a 2K. Reducilas antes de cargarlo.");
                        }
                    }
                }
            }
        }

        private void OnDestroy()
        {
            destroyed = true;
            FacialPreview?.Stop();
            if (loadedModel != null) { Destroy(loadedModel.gameObject); }
        }
    }
}
