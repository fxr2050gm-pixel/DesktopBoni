using System;
using System.IO;
using UniGLTF;
using UniVRM10;
using UnityEngine;

public static class LocalVrmValidation
{
    public static void Validate()
    {
        string path = null;
        string[] arguments = Environment.GetCommandLineArgs();
        for (int index = 0; index < arguments.Length - 1; index++)
        {
            if (arguments[index] == "-desktopBoniModel") { path = arguments[index + 1]; break; }
        }
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathRooted(path) || !File.Exists(path) ||
            !string.Equals(Path.GetExtension(path), ".vrm", StringComparison.OrdinalIgnoreCase) ||
            path.StartsWith(@"\\", StringComparison.Ordinal) || path.StartsWith("//", StringComparison.Ordinal))
        {
            throw new ArgumentException("Indicá un archivo VRM de disco local mediante -desktopBoniModel.");
        }

        Vrm10Instance instance = null;
        try
        {
            // ImmediateCaller keeps this batch-only validation on the Unity thread without saving a scene.
            instance = Vrm10.LoadPathAsync(path, canLoadVrm0X: true, showMeshes: true,
                awaitCaller: new ImmediateCaller()).GetAwaiter().GetResult();
            if (instance == null) { throw new InvalidDataException("UniVRM no devolvió un modelo."); }
            Renderer[] renderers = instance.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0) { throw new InvalidDataException("El modelo no contiene renderers."); }
            foreach (Renderer modelRenderer in renderers)
            {
                foreach (Material material in modelRenderer.sharedMaterials)
                {
                    if (material == null || material.shader == null)
                    {
                        throw new InvalidDataException("El modelo contiene materiales sin shader.");
                    }
                    foreach (string property in material.GetTexturePropertyNames())
                    {
                        Texture texture = material.GetTexture(property);
                        if (texture != null && (texture.width > 2048 || texture.height > 2048))
                        {
                            throw new InvalidDataException("El modelo contiene texturas mayores a 2K.");
                        }
                    }
                }
            }
            Debug.Log($"Validación VRM aprobada: {Path.GetFileName(path)}; {renderers.Length} renderers; texturas dentro del límite de 2K. Falta verificar la imagen en el ejecutable.");
        }
        finally
        {
            if (instance != null) { UnityEngine.Object.DestroyImmediate(instance.gameObject); }
        }
    }
}
