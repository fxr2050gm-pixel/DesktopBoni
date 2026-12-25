# Animaciones

[Inicio](../README.md) · [Configuración](Configuration.md)

Las acciones base usan clips Humanoid de [Quaternius](../Assets/Animations/Quaternius/PROVENANCE.md). Cada avatar puede tener proporciones distintas. Probá la transición entre acciones antes de dejar un clip asignado.

## Cambiar una acción

1. Abrí **Configuración → Animaciones** y elegí la acción que querés modificar.
2. Seleccioná un clip disponible o usá **Importar animaciones**.
3. Pulsá **Probar**. Si el personaje mira hacia atrás, probá **Girar 180°**.
4. Comprobá también el arrastre, la caída y la postura al sentarse. Usá **Restaurar original** para recuperar el clip base.

## Formatos

- **.bonianim** ya convertido para DesktopBoni en Windows. Se importa directamente.
- **.anim**, **.unitypackage** o **.zip** con animaciones Humanoid. La conversión requiere el Editor y el proyecto fuente configurados. El ZIP portátil omite las rutas de desarrollo.

Para convertir, seguí la [guía de compilación](../CONTRIBUTING.md) y ejecutá la copia generada en `Artifacts/Windows` con el Editor cerrado. El build genera `AnimationTools.json` con las rutas de tu equipo. Después podés usar los archivos convertidos de `UserData/Animations` en la versión portátil.

Un paquete de VRChat puede depender de un rig, componentes o controladores específicos. La extensión por sí sola no garantiza compatibilidad. Usá contenido de confianza y verificá sus condiciones de uso antes de compartirlo.
