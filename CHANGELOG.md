# Registro de cambios

Todos los cambios relevantes de Task Manager Pro se documentan en este archivo.
El formato sigue [Keep a Changelog](https://keepachangelog.com/es-ES/1.1.0/) y el proyecto usa
[versionado semántico](https://semver.org/lang/es/).

## [Sin publicar]

### Cambiado
- La columna «Nombre» tiene más espacio; el interruptor «Habilitada» ya no muestra el texto ON/OFF.
- Estilo sobrio de herramienta profesional: paleta neutra (grises zinc) con un único acento de marca,
  tomado del icono oficial, reservado para la acción principal, el foco y lo activo. Superficies planas
  con borde de 1 px, radios 6 y 10, sin degradados, brillos ni fondos decorativos. Los diálogos y ventanas
  secundarias usan el mismo lienzo.
- Los indicadores superiores son ahora una franja única dividida por líneas finas (punto de color,
  etiqueta y cifra) en lugar de tarjetas con iconos; cada celda sigue filtrando el listado.
- Estados del listado con marca de estado (glifo + texto) en lugar de píldoras de color: anillo con marca
  (lista), arco que gira (en ejecución), anillo ámbar (en cola) y anillo discontinuo (deshabilitada).
- Interacciones basadas en componentes de React Bits: cifras que ruedan al cambiar tras un refresco
  («Counter»), filtro de estado como control segmentado con pulgar deslizante («RubberSegment»),
  indicador deslizante con marcador fino en el menú lateral («LineSidebar») y marca de estado
  («StatusMark»). Respetan la opción de Windows de desactivar animaciones.
- La etiqueta de actualización automática se muestra en minúsculas («Actualización automática cada 30 s»).
- Movimiento con función tomado de MotionSites (diseños «Smart Home» e «Iris Assistant»); se descartó todo
  lo decorativo (vídeo de fondo, cristal, parallax, halos, ondas, iconos que giran):
  - Curvas de easing comunes de MotionSites (`--out: cubic-bezier(.16,1,.3,1)` para entradas y cambios de
    valor; `--ease: cubic-bezier(.65,0,.35,1)` para los indicadores deslizantes), implementadas como
    `CubicBezierEase` en `Helpers/Easings.cs` y usadas por todas las animaciones.
  - Entrada escalonada de la página de tareas: cabecera, indicadores, filtros y listado aparecen con 40 ms
    de diferencia y 6 px de desplazamiento.
  - El título y la descripción de la página «ruedan» (entran desde abajo) al cambiar de sección.
  - Los avisos suben desde abajo al aparecer y, al cerrarse o caducar, salen con un fundido breve (160 ms)
    en lugar de desaparecer de golpe.
  - Todo sigue respetando la opción de Windows de desactivar animaciones.

### Corregido
- La marca de estado del listado se veía borrosa y con el check pequeño y descentrado. Ahora mide
  16 px, se ajusta a píxeles enteros y el check está centrado dentro del anillo con margen uniforme.

## [1.0.0] - 2026-12-08

Primera versión.

### Añadido
- Listado de todas las tareas del Programador de tareas de Windows (API 2.0), con enumeración recursiva,
  tareas ocultas, deshabilitadas y en ejecución, y tolerancia a carpetas sin acceso.
- Clasificación en tareas personalizadas, Microsoft y Windows, aplicaciones de terceros, ocultas y sin
  clasificar, con reglas configurables y marcado manual.
- Tabla virtualizada con columnas configurables (visibilidad, ancho y orden persistentes), tarjetas de
  resumen, barra lateral con contadores, búsqueda instantánea y filtros combinables.
- Habilitar/deshabilitar con verificación, ejecutar ahora y detener mediante la API oficial.
- Acciones masivas de habilitar/deshabilitar con informe individual.
- Ventana de detalles con pestañas General, Desencadenadores, Acciones, Condiciones, Configuración,
  Historial y XML; interpretación de códigos de resultado.
- Asistente de creación de tareas en 6 pasos (EXE, BAT, CMD, PS1 y PY; varios desencadenadores y modos de
  inicio de sesión) con validación y verificación posterior.
- Eliminación con confirmación y copia XML opcional; exportación XML.
- Protección de tareas del sistema activada por defecto y aplicada en la capa de servicios.
- Refresco manual (F5) y automático configurable sin solapamientos.
- Temas del sistema, claro y oscuro con iconos oficiales por tema; tamaño de texto y densidad.
- Configuración persistente en JSON con escritura segura y recuperación ante corrupción.
- Registros de diagnóstico con rotación y sin datos sensibles.
- Pantalla «Acerca de» con versión, entorno y licencias de terceros.
- Pruebas unitarias y de integración aisladas en `\TaskManagerPro\Test\`.
- Scripts de compilación, publicación (ejecutable único portátil win-x64) y limpieza.
