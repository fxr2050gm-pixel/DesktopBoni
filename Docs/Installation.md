# Instalación y respaldo

[Inicio](../README.md) · [Solución de problemas](Troubleshooting.md)

## Primera instalación

1. En [la última versión publicada](https://github.com/fxr2050gm-pixel/DesktopBoni/releases/latest), buscá el ZIP que termina en `Windows-x64.zip`. Los archivos «Source code» sirven para desarrollo.
2. Extraé la carpeta completa en un disco local con permisos de escritura. Conservá juntos el ejecutable, las DLL, `DesktopBoni_Data`, `MonoBleedingEdge` y las demás carpetas del paquete.
3. Abrí `DesktopBoni.exe`. En **Modelo → Elegir archivo VRM**, seleccioná un avatar humanoide local compatible. El programa recuerda su ubicación.
4. Cerrá Configuración. Si movés el VRM, elegilo de nuevo desde su nueva carpeta.

### Cómo comprobar la descarga

La v0.1.0 se distribuye sin firma digital. Descargá también `SHA256SUMS.txt` de la misma versión. En PowerShell, desde la carpeta de descargas, ejecutá estos comandos para la v0.1.0.

```powershell
Get-FileHash .\DesktopBoni-0.1.0-Windows-x64.zip -Algorithm SHA256
Get-Content .\SHA256SUMS.txt
```

Compará las cadenas de 64 caracteres, sin distinguir mayúsculas. Si difieren, descartá la descarga. El hash permite comprobar que el archivo coincide con el publicado.

## Actualización manual desde v0.1.0

1. Cerrá DesktopBoni con **Ctrl + Alt + Q**. Respaldá la carpeta anterior y tus archivos VRM.
2. Extraé la nueva versión en otra carpeta. Consultá las notas de esa versión por si cambia la ubicación de los datos.
3. Si mantiene el formato de v0.1.0, copiá la carpeta `UserData` anterior junto al nuevo ejecutable **antes de abrirlo**. Conservá la copia original.
4. Abrí la nueva versión y comprobá el modelo, las animaciones y los ajustes. Si algo falla, cerrala y volvé a abrir la copia anterior.

Las claves están en el Administrador de credenciales de Windows. Al cambiar de PC o usuario tendrás que configurarlas nuevamente. El actualizador automático todavía está en desarrollo.
