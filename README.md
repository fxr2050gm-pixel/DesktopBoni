# DesktopBoni 0.1.0

Compañero de escritorio 3D para Windows 11 x64. Cargá tu propio personaje VRM, arrastralo por el escritorio o dejalo caminar, descansar y sentarse en ventanas.

## Primer inicio

1. Descargá **DesktopBoni-0.1.0-Windows-x64.zip** en [Releases](https://github.com/fxr2050gm-pixel/DesktopBoni/releases/tag/v0.1.0).
2. Extraé la carpeta completa en una ubicación con permiso de escritura. Conservá juntos el ejecutable, las bibliotecas y las carpetas.
3. Abrí **DesktopBoni.exe**. En Configuración → Modelo, pulsá **Elegir archivo VRM**. Usá un VRM 0.x o 1.0 Humanoid local, con texturas de hasta 2048 × 2048.
4. Cerrá Configuración. Arrastrá el personaje con el botón izquierdo y usá el derecho para abrir su menú. Ctrl+Alt+B recupera el panel. Ctrl+Alt+Q cierra la aplicación.

El personaje, las animaciones base de Quaternius y los controles de escritorio funcionan sin instalar Unity ni configurar la IA. No se incluyen avatares, voces clonadas ni bibliotecas privadas de animaciones. Las expresiones y los movimientos disponibles dependen del avatar y los clips asignados.

## Funciones opcionales

- **Chat**. Instalá Python 3.9 o superior con python.exe en PATH. En IA y personalidad elegí LM Studio (localhost, puerto 1234), Ollama (11434), DeepSeek o Gemini. Verificá la conexión, elegí el modelo y guardá. Los servidores y modelos locales se instalan por separado. Al salir, DesktopBoni intenta descargar de memoria los modelos locales usados, incluso si otra aplicación comparte esa instancia.
- **Visión**. Requiere un modelo compatible. Las capturas se procesan en memoria. Si habilitás visión remota, la imagen del monitor seleccionado se envía al proveedor. Revisá los permisos de visión automática antes de activarla.
- **Voz**. ElevenLabs necesita tu propia clave y Voice ID. La lectura envía el diálogo al proveedor, incluso con un modelo de chat local, y consume créditos. Configurá los límites antes de usarla. Silenciar el volumen no desactiva las consultas.
- **Dictado en español**. Colocá whisper-cli.exe de whisper.cpp, sus DLL y ggml-base.bin en UserData/Whisper. El dictado se incorpora al borrador.
- **Animaciones**. La conversión de clips requiere el proyecto fuente y el Editor. La distribución portátil no incluye las rutas del equipo de desarrollo.

Los ajustes y perfiles se guardan en UserData junto al ejecutable. Las claves se guardan en el Administrador de credenciales de Windows. Para actualizar, cerrá la app y conservá tu carpeta UserData. No la compartas.

## Desarrollo

Usá Unity 6000.3.27f2 con soporte Windows x64 Mono, Git y conexión para resolver los paquetes, incluido UniVRM 0.131.4. Abrí Assets/Scenes/Desktop.unity. Con el Editor cerrado, desde PowerShell en la raíz del proyecto ejecutá:

```powershell
.\Tools\Unity.ps1 -Action Test
python -m unittest discover -s Tools/AIService -q
.\Tools\Unity.ps1 -Action Build
```

El build queda en Artifacts/Windows. Si instalaste Unity en otra ruta, pasá -UnityPath con la ruta de Unity.exe. Algunas pruebas de integración requieren archivos externos y se omiten si faltan. Los recursos de terceros conservan sus [licencias](Licencias/).
