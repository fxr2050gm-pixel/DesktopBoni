# Guía de desarrollo

Para proponer una mejora o informar un problema, usá las [plantillas de GitHub](https://github.com/fxr2050gm-pixel/DesktopBoni/issues/new/choose). La licencia del código propio está pendiente. Antes de enviar código o recursos externos, acordá con el responsable del proyecto los permisos aplicables.

## Ramas y versiones

| Rama | Uso |
| --- | --- |
| `main` | Código estable y documentación publicada |
| `develop` | Integración de la próxima versión |
| `feature/<tema>` | Cambio acotado desde develop, con solicitud de incorporación a develop |
| `hotfix/<tema>` | Corrección urgente desde main, con incorporación posterior a develop |

Usamos etiquetas `vMAYOR.MENOR.PARCHE`. Por ejemplo, una corrección compatible de 0.1.0 puede publicarse como v0.1.1. La próxima versión planificada es v0.2.0. No reutilices una etiqueta publicada.

## Preparar el proyecto

Usá Windows 11 x64, Git, Unity 6.3 LTS 6000.3.27f2 con soporte Windows Mono y Python 3.9 o superior. La primera apertura necesita conexión para resolver paquetes, incluido UniVRM 0.131.4. Abrí `Assets/Scenes/Desktop.unity`.

```powershell
git clone https://github.com/fxr2050gm-pixel/DesktopBoni.git
Set-Location DesktopBoni
git switch develop
git switch -c feature/mi-cambio
```

## Verificar cambios

Desde PowerShell en la raíz de la copia de desarrollo, ejecutá las pruebas que correspondan. Cerrá el Editor antes de las acciones de Unity.

```powershell
python Tools/Packaging/check_public.py
python -m unittest discover -s Tools/AIService -q
.\Tools\Unity.ps1 -Action Test
.\Tools\Unity.ps1 -Action Build
```

Con otra ubicación de Unity, agregá `-UnityPath` con la ruta completa de Unity.exe. Los resultados de EditMode quedan en `Verification/EditMode-results.xml`. Algunas pruebas se omiten si faltan modelos o animaciones de uso privado. Indicá qué pudiste probar.

El ejecutable se genera en `Artifacts/Windows`. Para probarlo usá `Abrir-Boni.cmd`. El flujo automático de GitHub revisa el contenido versionado y ejecuta las pruebas de Python. Las pruebas de Unity y la validación en escritorio se hacen aparte.

## Antes de publicar

1. Trabajá en una copia separada del proyecto personal. Incorporá archivos explícitamente y revisá `git diff --cached`. El control automático detecta riesgos comunes y no reemplaza la revisión manual.
2. Conservá los archivos .meta de Unity. Usá nombres y comentarios de código en inglés y textos de interfaz y documentación en español.
3. Registrá los cambios visibles en [CHANGELOG.md](CHANGELOG.md) bajo «Sin publicar». Detallá las pruebas y el impacto en rendimiento o privacidad.
4. Para una versión, integrá develop en main y probá el ZIP extraído en una carpeta vacía. Comprobá el primer inicio y la carga de un VRM externo.
5. Distribuí el ZIP y su SHA-256 en Releases. Excluí UserData, modelos particulares, rutas de AnimationTools.json, credenciales, capturas privadas, símbolos de depuración y carpetas DoNotShip. Incluí los avisos de terceros.
