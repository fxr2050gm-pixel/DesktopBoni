# Chat, visión y voz

[Inicio](../README.md) · [Configuración](Configuration.md) · [Privacidad y seguridad](../SECURITY.md)

Para el servicio de chat y voz instalá Python 3.9 o superior. Comprobá que `python.exe --version` o `py -3 --version` funcione en PowerShell. El servicio usa la biblioteca estándar de Python.

## Elegir el proveedor

En **IA y personalidad**, elegí un proveedor, verificá los modelos disponibles, seleccioná uno y pulsá **Guardar ajustes**. Probá el chat con un saludo breve.

| Proveedor | Requisito | Dónde se procesa el chat |
| --- | --- | --- |
| LM Studio | Servidor local en 127.0.0.1, puerto 1234, con un modelo descargado | En el equipo |
| Ollama | Servidor local en 127.0.0.1, puerto 11434, con un modelo descargado | En el equipo |
| DeepSeek | Clave propia y modelo disponible | En DeepSeek |
| Gemini | Clave propia y modelo disponible | En Google |

Los servidores locales deben aceptar solicitudes sin autenticación en la interfaz local. Evitá exponerlos a la red. Los proveedores remotos reciben el mensaje, el contexto de conversación y el prompt de personalidad. Pueden cobrar por su uso.

Al salir, DesktopBoni intenta descargar de memoria los modelos locales usados durante la sesión. Si otra app usa esa misma instancia, puede necesitar cargarla otra vez. Los servidores permanecen abiertos.

## Compartir pantalla

Con LM Studio y un modelo visual compatible, o con DeepSeek Flash y el permiso remoto activado, escribí al inicio del mensaje:

- `/pantalla ¿Qué ves?` para el monitor del personaje.
- `/pantalla principal ¿Qué aplicación está abierta?` para el monitor principal.

La captura incluye el monitor completo. Se procesa en memoria y, si usás DeepSeek, se envía al proveedor. Ocultá información sensible y notificaciones antes de probar.

La **visión espontánea** tiene controles independientes en Visión. Empieza desactivada. Revisá monitor, intervalo, máximo diario y autorización de envío remoto. Desactivala cuando no quieras capturas automáticas.

## Dictado y lectura

- **Dictado local**. Colocá `whisper-cli.exe` de whisper.cpp, sus DLL y el modelo multilingüe `ggml-base.bin` en `UserData/Whisper`. Mantené pulsado **Hablar** o tu atajo y soltalo para transcribir. Revisá el borrador antes de enviarlo.
- **Lectura remota**. En Voz, cargá la clave y el Voice ID de una voz de ElevenLabs que puedas utilizar. Elegí el modelo, la longitud por respuesta y el límite diario. Pulsá **Guardar ajustes**. **Probar voz** guarda y consume créditos.
- **Coste**. El tope de lectura inicial es de 500 caracteres por respuesta. El contador diario incluye pruebas y lecturas. Los caracteres no equivalen necesariamente a créditos. Para detener el envío de respuestas a ElevenLabs, desactivá **Leer chat** y guardá. Bajar el volumen a cero solo silencia la reproducción.

Si una respuesta describe tu pantalla, la lectura puede transmitir esa descripción a ElevenLabs aunque la captura se haya procesado localmente.
