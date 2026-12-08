# Task Manager Pro

**Administrador de tareas programadas de Windows** — versión 1.0.0

Task Manager Pro es una aplicación de escritorio para Windows 10/11 que permite consultar y administrar las
tareas **reales** del Programador de tareas de Windows (API Task Scheduler 2.0) desde una interfaz moderna de
estilo Fluent. Se distribuye como un único ejecutable portátil: no requiere instalación, no instala servicios,
no se inicia con Windows, no se queda en la bandeja del sistema y no envía datos a ningún servicio externo.

---

## Índice

1. [Requisitos](#requisitos)
2. [Uso rápido](#uso-rápido)
3. [Funciones](#funciones)
4. [Permisos y protección del sistema](#permisos-y-protección-del-sistema)
5. [Clasificación de tareas](#clasificación-de-tareas)
6. [Crear tareas](#crear-tareas)
7. [Atajos de teclado](#atajos-de-teclado)
8. [Configuración, registros y privacidad](#configuración-registros-y-privacidad)
9. [Compilación desde el código fuente](#compilación-desde-el-código-fuente)
10. [Pruebas](#pruebas)
11. [Estructura del proyecto](#estructura-del-proyecto)
12. [Iconos oficiales](#iconos-oficiales)
13. [Limitaciones conocidas](#limitaciones-conocidas)
14. [Licencia](#licencia)

---

## Requisitos

- Windows 10 (1809 o posterior) o Windows 11, 64 bits.
- No necesita .NET instalado: el ejecutable es autocontenido.
- Para modificar tareas del sistema o de otros usuarios hacen falta privilegios de administrador (ver más abajo).

## Uso rápido

1. Copie `releases\TaskManagerPro.exe` a cualquier carpeta.
2. Ejecútelo. Windows mostrará el aviso de Control de cuentas de usuario (UAC) porque el manifiesto solicita
   privilegios de administrador; si los rechaza o la directiva lo impide, la aplicación funciona igualmente en
   modo limitado y lo indica en la cabecera («Sin privilegios de administrador»).
3. Al cerrar la ventana la aplicación termina por completo.

> La primera ejecución tarda algo más: .NET extrae las bibliotecas nativas incluidas en el ejecutable a una
> carpeta de caché temporal del usuario (`%TEMP%\.net`). Es el comportamiento estándar de las aplicaciones
> .NET de archivo único.

## Funciones

**Listado de tareas**
- Enumeración recursiva de todas las carpetas del Programador de tareas, incluidas las ocultas,
  deshabilitadas y en ejecución. Las carpetas inaccesibles se omiten y se informa de ello sin detener la carga.
- Tabla virtualizada (probada con miles de tareas) con columnas: selección, nombre, estado, interruptor
  *Habilitada*, última ejecución, próxima ejecución, resultado, carpeta y acciones.
- Columnas que se pueden mostrar, ocultar, redimensionar y ordenar; la configuración se recuerda.
- Fechas en formato `dd/MM/yyyy HH:mm:ss`. Textos claros cuando no hay fecha: «Nunca», «Sin próxima
  ejecución», «Tarea deshabilitada», «Sin programación temporal».
- Tarjetas de resumen (total, habilitadas, deshabilitadas, en ejecución, con errores) y barra lateral con
  categorías y contadores.

**Búsqueda y filtros**
- Búsqueda instantánea por nombre, descripción, autor, ruta o programa.
- Filtros combinables por categoría (incluida «Ocultas») y por estado: habilitadas, deshabilitadas,
  preparadas, en ejecución, en cola, con errores y nunca ejecutadas. Botón «Limpiar filtros».

**Operaciones**
- Habilitar/deshabilitar con el interruptor; el cambio se verifica leyendo de nuevo el estado en Windows.
- Ejecutar ahora y detener usando el mecanismo oficial del Programador de tareas (nunca se termina un
  proceso por PID).
- Acciones masivas sobre las tareas marcadas (habilitar y deshabilitar), con resumen previo, confirmación
  e informe individual del resultado de cada tarea (correctas, con error y omitidas con su motivo).
- Eliminar con confirmación y oferta de guardar antes una copia XML de la tarea.
- Exportar la definición XML de una tarea; copiar nombre, ruta o código de resultado.
- Menú contextual, botón «Programador de tareas» para abrir `taskschd.msc`.

**Actualización**
- Refresco manual (F5) y automático configurable: desactivado, 5 s, 10 s, 30 s (predeterminado), 1 min o
  5 min. Los refrescos nunca se solapan y conservan selección, orden, filtros y posición de desplazamiento.
- Se detectan los cambios hechos desde otras herramientas (tareas nuevas, eliminadas o modificadas).

**Detalles de la tarea** (doble clic o Intro)
- Pestañas *General*, *Desencadenadores*, *Acciones*, *Condiciones*, *Configuración*, *Historial* y *XML*.
- El historial se lee del registro de eventos `Microsoft-Windows-TaskScheduler/Operational`. Si está
  deshabilitado se informa, pero **la aplicación nunca lo habilita automáticamente**.
- Interpretación de los códigos de resultado (por ejemplo `0x41301` → «La tarea se está ejecutando»,
  `0x8007010B` → «El directorio no es válido»).

**Interfaz**
- Tema del sistema, claro u oscuro (los iconos de la aplicación cambian con el tema), tamaño de texto,
  densidad de la tabla, mostrar u ocultar tarjetas y barra lateral.
- Textos en español (es-ES) centralizados en recursos, preparados para traducción.
- Notificaciones dentro de la aplicación y mensajes de error en español con detalles técnicos copiables.

## Permisos y protección del sistema

- **Sin privilegios de administrador** se pueden consultar casi todas las tareas y administrar las del
  propio usuario. Windows rechazará los cambios en tareas del sistema; la aplicación muestra el motivo.
- **La protección de tareas del sistema está activada por defecto.** Con ella activa no se pueden
  modificar, ejecutar, detener ni eliminar tareas de Microsoft/Windows, ni crear tareas en sus carpetas.
  La protección se aplica en la capa de servicios (no solo en la interfaz).
- Desactivar la protección requiere confirmación explícita y, aun así, cada operación sobre una tarea del
  sistema vuelve a pedir confirmación.
- Marcar una tarea del sistema como «personalizada» **no** elimina su protección.
- La aplicación nunca modifica permisos (ACL) de tareas ni carpetas, no eleva privilegios automáticamente
  y no implementa ningún mecanismo para eludir UAC.

## Clasificación de tareas

| Categoría | Criterio |
|---|---|
| Tareas personalizadas | Creadas con Task Manager Pro, marcadas manualmente o que cumplen una regla «personalizada». Vista predeterminada en el primer inicio. |
| Microsoft y Windows | Carpeta `\Microsoft\…`, autor Microsoft o rutas del sistema. |
| Aplicaciones de terceros | Fabricantes conocidos (Google, Adobe, Mozilla, NVIDIA, Intel…) o reglas configurables. |
| Ocultas | Tareas con el atributo «oculta». |
| Sin clasificar | El resto. |

Las reglas (por carpeta, nombre, autor o programa, con comodines) se editan en *Configuración → Reglas de
clasificación*. Las tareas creadas por la aplicación se marcan como personalizadas automáticamente.

## Crear tareas

El asistente «Nueva tarea» tiene 6 pasos: *General*, *Seguridad*, *Desencadenador*, *Acción*,
*Condiciones y configuración* y *Resumen*.

- Modos de inicio de sesión: solo cuando el usuario ha iniciado sesión, tanto si ha iniciado sesión como si
  no (se pide la contraseña en un cuadro seguro y se entrega directamente a Windows; **nunca se guarda ni se
  registra**), sin almacenar contraseña (S4U, sin acceso a recursos de red) y cuenta SYSTEM (requiere
  administrador).
- Desencadenadores: una vez, diario, semanal, mensual, repetición por intervalo, al iniciar sesión y al
  iniciar el sistema.
- Acciones: `.exe`, `.bat`, `.cmd`, `.ps1` y `.py`. Los scripts se ejecutan con su intérprete
  (`cmd.exe /c`, `powershell.exe -NoProfile -File`, intérprete de Python localizado explícitamente). No se
  da por hecho que Python esté en el PATH y **no se cambia la directiva de ejecución de PowerShell**.
- Validación de nombre, carpeta, rutas y fechas antes de crear. No se sobrescribe una tarea existente sin
  autorización explícita. Tras crearla se verifica que Windows la ha registrado.

## Atajos de teclado

| Tecla | Acción |
|---|---|
| `F5` | Refrescar |
| `Ctrl+F` | Ir al cuadro de búsqueda |
| `Intro` | Abrir detalles de la tarea seleccionada |
| `Supr` | Eliminar la tarea seleccionada (con confirmación) |
| `Espacio` | Marcar o desmarcar la casilla de la fila |
| `Mayús+F10` / tecla Menú | Menú contextual de la fila |
| `Esc` | Cerrar ventanas secundarias |

## Configuración, registros y privacidad

- Preferencias: `%LOCALAPPDATA%\TaskManagerPro\settings.json`. Se escriben de forma segura (archivo
  temporal + reemplazo, con copia `.bak`); si el archivo está dañado se conserva una copia y se restauran
  los valores predeterminados.
- Registros: `%LOCALAPPDATA%\TaskManagerPro\Logs`, con rotación (2 MB por archivo, se conservan 15). No contienen
  contraseñas, credenciales ni argumentos de las acciones (que podrían contener secretos).
- Sin telemetría ni conexiones a servicios externos. La aplicación no escribe en el registro de Windows.
- *Configuración → General → Restablecer configuración* devuelve todos los valores predeterminados.

## Compilación desde el código fuente

Requisitos: SDK de .NET 10 (si existe la carpeta `.dotnet` en la raíz del proyecto, los scripts usan ese
SDK portátil; si no, el `dotnet` del PATH).

```powershell
.\scripts\build.ps1                 # compila (Debug)
.\scripts\build.ps1 -Configuration Release -Test   # compila y ejecuta las pruebas
.\scripts\publish.ps1               # genera releases\TaskManagerPro.exe
.\scripts\clean.ps1                 # elimina bin, obj, artifacts y TestResults
```

`publish.ps1` publica con: `-c Release -r win-x64 --self-contained`, `PublishSingleFile=true`,
`IncludeNativeLibrariesForSelfExtract=true`, `PublishTrimmed=false`, `DebugType=None`. Muestra al final el
tamaño, el SHA-256 y los metadatos de versión del ejecutable. No se usan empaquetadores ni ofuscadores.

## Pruebas

```powershell
.\.dotnet\dotnet.exe test --project tests\TaskManagerPro.Tests\TaskManagerPro.Tests.csproj
```

- **Pruebas unitarias**: clasificación, filtros (incluido rendimiento con 20 000 tareas), códigos de
  resultado, validación del asistente, construcción de comandos, configuración (corrupción, copia de
  seguridad, saneado), protección, traducción de errores, análisis XML, formato y redacción de registros.
- **Pruebas de integración** (`SchedulerIntegrationTests`): crean tareas reales **solo** dentro de
  `\TaskManagerPro\Test\` con nombres únicos `TMP-<guid>`, una acción inocua (`cmd.exe /c exit 0`) y un
  desencadenador dentro de un año; al terminar eliminan únicamente sus propias tareas y carpetas vacías.
  Nunca tocan tareas existentes. Requieren una consola elevada; sin ella se **omiten** (y así se informa),
  no se dan por superadas.

## Estructura del proyecto

```
TaskManagerPro/
├─ TaskManagerPro.sln
├─ src/
│  ├─ TaskManagerPro.Core/     Modelos y servicios (COM, clasificación, filtros, protección, ajustes, registros)
│  └─ TaskManagerPro/          Aplicación WPF (MVVM): vistas, view models, estilos, recursos e iconos
├─ tests/TaskManagerPro.Tests/ Pruebas unitarias y de integración (xUnit v3)
├─ scripts/                    build.ps1, publish.ps1, clean.ps1
├─ releases/                   TaskManagerPro.exe publicado
├─ TaskManagerPro-Icons/       Iconos oficiales (no modificar)
├─ README.md, CHANGELOG.md, LICENSE, THIRD-PARTY-NOTICES.md
```

Arquitectura: todo el acceso COM al Programador de tareas se hace en un hilo MTA dedicado (`ComWorker`), y
la interfaz recibe instantáneas inmutables (`ScheduledTaskInfo`) que se aplican de forma incremental a la
vista, por lo que la interfaz no se bloquea durante las cargas.

## Iconos oficiales

Los iconos de identidad visual están en `TaskManagerPro-Icons/` y son los recursos oficiales del producto:

| Archivo | Uso |
|---|---|
| `TaskManagerPro.ico` | Icono del ejecutable y de las ventanas |
| `TaskManagerPro-Light.png` / `.ico` | Logotipo en el tema claro |
| `TaskManagerPro-Dark.png` / `.ico` | Logotipo en el tema oscuro |
| `TaskManagerPro.png` | Imagen corporativa (pantalla «Acerca de») |

Se copian sin modificar a `src/TaskManagerPro/Assets/Icons` y se incrustan como recursos WPF. Los archivos
originales no deben modificarse.

## Limitaciones conocidas

- El historial depende de que el registro `TaskScheduler/Operational` esté habilitado en el equipo.
- Las tareas de otros usuarios y algunas del sistema solo son visibles o modificables como administrador.
- La edición completa de una tarea existente no está incluida en la versión 1.0.0: se puede consultar todo
  su detalle, habilitar/deshabilitar, ejecutar, detener, exportar y eliminar. Para editarla se puede abrir
  el Programador de tareas de Windows desde la barra de herramientas.

## Licencia

Task Manager Pro se distribuye bajo la licencia MIT (ver [LICENSE](LICENSE)). Las licencias de los
componentes de terceros se recogen en [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
