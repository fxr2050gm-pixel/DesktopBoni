# Solución de problemas

[Inicio](../README.md) · [Instalación](Installation.md) · [IA y voz](AI-Providers.md)

| Síntoma | Qué comprobar |
| --- | --- |
| Falta UnityPlayer.dll o una carpeta de datos | Volvé a extraer el ZIP completo y ejecutá el programa desde la carpeta extraída. |
| No aparece el personaje | Pulsá Ctrl + Alt + B o abrí el menú desde la bandeja. En Ajustes → Modelo elegí un VRM Humanoid local con texturas de hasta 2K. |
| El modelo ya no carga | Verificá que conserve su ruta y que el archivo esté disponible en un disco local. |
| El personaje queda quieto | Revisá Pausar, retirale el cursor y cerrá los paneles. Las aplicaciones a pantalla completa también pueden suspender la actividad. |
| No se guardan los cambios | Mové la carpeta completa a una ubicación con permisos de escritura y conservá UserData. |
| Falla la conversión de animaciones | Comprobá que el Editor esté cerrado y que uses un build con las rutas de desarrollo configuradas. Para la versión portátil usá un .bonianim compatible. |
| El chat no responde | Comprobá Python, el proveedor, el servidor o la clave y el modelo guardado. Probá primero sin visión ni voz. |
| El modelo sigue ocupando VRAM | Esperá unos segundos. Revisá las instancias en el servidor. Si hay varias con el mismo nombre, DesktopBoni evita elegir una arbitrariamente. |
| Hay texto pero no audio | Revisá Leer chat, volumen, dispositivo de salida, Voice ID, saldo y cupo diario. Si la lectura excede el cupo restante se omite. |

Si el fallo continúa, [abrí un informe](https://github.com/fxr2050gm-pixel/DesktopBoni/issues/new/choose) con la versión, los pasos y el resultado. Quitá nombres, rutas personales, claves y texto privado. Para vulnerabilidades usá el [canal privado](../SECURITY.md).
