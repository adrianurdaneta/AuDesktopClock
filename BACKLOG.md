# AuDesktopClock — Backlog de Mejoras y Funcionalidades

Fork de uso personal basado directamente en [Flip Clock](https://github.com/harrycat1494/flip-clock) (licencia MIT), ejecutándose sobre **.NET 11 (`net11.0-windows`) / WPF**. *(La versión anterior basada en DesktopClock se conserva en la rama `archive/desktopclock-base`).*

Este documento consolida el estado actual sobre la nueva base exacta de Flip Clock y las próximas mejoras planificadas (como `BL-36` datos del clima con iconos estilo *Sense Flip Clock*).

---

## Completado recientemente (Base Flip Clock + .NET 11)

- [x] **Base exacta de `flip-clock`** — Motor vectorial completo de solapas (`Flaps.cs`, `ClockFace.cs`), carcasa con grano, modo compacto automático, selector de color HSV de 3 partes, sonido WASAPI (`flap1..8.wav`), alarma con parpadeo, botones pin/campana en hover, anclaje sobre taskbar y redimensionado por bordes (`BL-03`, `BL-13`, `BL-14`, `BL-16`, `BL-17`, `BL-22`, `BL-23`, `BL-27`, `BL-28`).
- [x] **Migración a .NET 11 (`net11.0-windows`)** — `PublishSingleFile` nativo y `System.Globalization.UseNls=true` (`BL-30`).
- [x] **Sincronización de hora NTP (SNTPv4) con fallback automático** — Cliente UDP SNTPv4 asíncrono (`NtpTimeService`) con opciones en el menú contextual y retorno automático a la hora del sistema si falla.
- [x] **Icono en Systray, Click-Through y Zona Horaria** — Icono en bandeja (`H.NotifyIcon.Wpf`) con doble clic para alternar *Click-Through* (`WS_EX_TRANSPARENT`) y soporte de `TimeZoneId` en `settings.json`.
- [x] **Pantalla de configuración moderna (`SettingsWindow`)** — Ventana oscura/ámbar con barra lateral de navegación, barra de título DWM oscura y actualización en vivo.
- [x] **Clima estilo Sense (`BL-36`) + buscador geográfico** — Open-Meteo sin API key, búsqueda con múltiples resultados (`Ciudad, Región, País`), coordenadas guardadas, detección por IP e historial reciente.
- [x] **Localización, formato de fecha, opacidad y tipografía** — Selector de `CultureInfo`, presets + formato personalizado de fecha, slider de transparencia (`25%–100%`) y sección `Textos` (tamaño y color de Fecha, Alarma y Clima).
- [x] **Segunda hora y clima secundario en banda inferior** — Zona horaria y etiqueta configurables con segunda instancia `SecondaryWeatherService` y caché independiente.

---

## Backlog consolidado (36 ítems)

### 1. Tiempo, Alarmas y Productividad

| ID | Estado | Prioridad | Funcionalidad / Mejora | Descripción | Origen |
|---|---|---|---|---|---|
| `BL-01` | [ ] | Alta | **Temporizador rápido y Cronómetro** | Presets rápidos de duración (5, 15, 25 min, personalizado) con pausar/reanudar/reiniciar y modo cronómetro desde el menú contextual/systray. | Análisis inicial |
| `BL-02` | [ ] | Alta | **Ciclos Pomodoro + contador diario** | Bloques de enfoque y descanso configurables (ej. `25/5 min`) con transición automática y estadística ligera de bloques completados al día. | `AuFocusBar` |
| `BL-03` | [x] | Alta | **Alarmas programables con parpadeo** | Alarma diaria configurable (hora, minuto, etiqueta) que hace parpadear el reloj en rojo al dispararse, se silencia con un clic y se detiene sola tras 1 minuto. | `flip-clock`, `AlarmClock`, `ClockApp` |
| `BL-04` | [x] | Media | **Control de volumen, duración y MP3** | Reemplazado `SoundPlayer` por `MediaPlayer` (`AlertAudioPlayer`) con soporte `.wav`/`.mp3`/`.m4a`/`.wma`, volumen independiente (`0–100%`), duración máxima configurable y botón «Probar sonido». | `AlarmClock`, `ClockApp` |
| `BL-05` | [ ] | Media | **Notificaciones flotantes en esquina** | Aviso visual discreto en la esquina inferior derecha cuando vence una alarma o cuenta atrás (útil con el audio silenciado). | `ClockApp`, Análisis inicial |
| `BL-06` | [ ] | Media | **Banda de avisos inline junto al reloj** | Micro-banda no intrusiva pegada al reloj para avisos rápidos (*"NTP sin conexión"*, *"Hora copiada"*, *"Descanso terminado"*) que desaparece sola o al clic. | `AuFocusBar` |
| `BL-07` | [-] | — | **Ahorro de CPU sin segundos** | *Descartado:* con el formato sin segundos el texto no cambia entre ticks y `PropertyChanged` no se dispara, así que despertar cada segundo no repinta nada; el ahorro sería ínfimo y pondría en riesgo la reafirmación de *Siempre encima* y la ocultación en pantalla completa, que dependen del tick de 1 s. | `flip-clock` |
| `BL-08` | [ ] | Baja | **Modo Reloj con Palabras (*Word Clock*)** | Modo visual opcional que muestra la hora escrita en lenguaje natural (ej. *"Son las diez y cuarto"* / matriz de palabras). | **Nuevo:** `windows-hangul-clock` |

### 2. Interacción, Ventana y Systray

| ID | Estado | Prioridad | Funcionalidad / Mejora | Descripción | Origen |
|---|---|---|---|---|---|
| `BL-09` | [ ] | Alta | **Atajos de teclado globales** | Registrar hotkeys del sistema (`RegisterHotKey`) para mostrar/ocultar el reloj, alternar `Click-Through`, copiar hora o pausar temporizador. | Análisis inicial |
| `BL-10` | [ ] | Alta | **Flyout de Acceso Rápido en systray** | Clic izquierdo en el tray abre un panel compacto anclado a la bandeja (respetando DPI y cerrable con `Esc`) para toggles rápidos, temas y temporizador. | `AuFocusBar` |
| `BL-11` | [x] | Alta | **Doble clic en tray para `Click-Through`** | Asignar el doble clic izquierdo en el icono de la bandeja a alternar `Click-Through` al instante (manteniendo clic derecho para el menú completo). | `AuFocusBar` |
| `BL-12` | [ ] | Media | ***Fade / Peek* al pasar el cursor** | En modo `AlwaysOnTop`, reducir la opacidad y dejar pasar clics temporalmente mientras el puntero esté encima para no tapar botones o pestañas. | Análisis inicial |
| `BL-13` | [x] | Media | **Anclar sobre la barra de tareas** | Modo compacto desde el menú contextual que coloca el reloj sobre el extremo derecho de la taskbar y restaura tamaño/posición al desactivarlo. | `flip-clock` |
| `BL-14` | [x] | Media | **Imán al centro + `Ctrl` para mover libre** | El reloj se imanta al centro horizontal y vertical de la pantalla (por separado) y mantener `Ctrl` al arrastrar desactiva todo el imán. | `flip-clock` |
| `BL-15` | [ ] | Media | **Anclaje rápido a posiciones predefinidas** | Acción rápida para saltar entre posiciones favoritas (borde superior centro, esquina superior/inferior derecha) y volver a la posición libre previa. | `AuFocusBar` |
| `BL-16` | [x] | Baja | **Redimensionar arrastrando bordes** | Permite cambiar el tamaño del reloj arrastrando cualquiera de sus bordes o esquinas, manteniendo la proporción. | **Nuevo:** `flip-clock` |
| `BL-17` | [x] | Media | **Botones flotantes discretos al hover** | Muestra al pasar el ratón un mini icono de **Pin** (Always on Top) y **Campana** (alarma rápida / silenciar), ocultos en reposo. | **Nuevo:** `flip-clock`, `Clock_Sprite` |
| `BL-18` | [ ] | Media | **Anclaje relativo multimonitor y DPI** | Guardar posición relativa a una esquina del monitor y reaccionar a `DisplaySettingsChanged` para no descolocarse al conectar/desconectar pantallas. | Análisis inicial |
| `BL-19` | [ ] | Media | **Gestión multimonitor en una instancia** | Administrar varios relojes (por monitor o por zona horaria) desde la misma aplicación sin necesidad de duplicar el ejecutable `.exe`. | `windows-hangul-clock`, `DesktopWidgets`, Análisis inicial |

### 3. Apariencia, Temas y Tipografía

| ID | Estado | Prioridad | Funcionalidad / Mejora | Descripción | Origen |
|---|---|---|---|---|---|
| `BL-20` | [x] | Alta | **Dígitos tabulares, Acrylic y sombra** | Ranuras fijas `0-9`, fondo Acrylic nativo de Windows 11 y sombra proyectada configurable (ya implementado). | Análisis inicial |
| `BL-21` | [ ] | Media | **Acrylic con textura de ruido e intensidad** | Añadir grano/ruido sutil estilo Fluent y slider de intensidad `0–100%` con previsualización en vivo sobre el fondo Acrylic. | `AuFocusBar` |
| `BL-22` | [x] | Media | **Selector de color moderno en vivo** | Selector propio (campo SV, barra de tono, `#HEX`, últimos 5 colores) que muestra el color en el reloj mientras se elige; Cancelar o `Esc` restauran el anterior. | `flip-clock` |
| `BL-23` | [x] | Media | **Contraste automático inteligente** | Opción «Contraste automático del texto»: con fondo sólido, el texto pasa a claro u oscuro según el contraste WCAG del color de fondo. | **Nuevo:** `flip-clock` |
| `BL-24` | [ ] | Baja | **Color de acento unificado en la UI** | Permitir elegir un color de acento personalizado (o seguir Windows) para botones activos, sliders y menús en `SettingsWindow` y `MainWindow`. | `AuFocusBar` |
| `BL-25` | [ ] | Media | **Temas propios y exportar/importar** | Guardar la apariencia actual como tema en `ThemePresetPicker` y exportar/importar archivos de tema o configuración `.settings`. | Análisis inicial |
| `BL-26` | [ ] | Media | **Perfiles completos en caliente** | Cambiar en un clic entre perfiles guardados (*Trabajo*, *Juego*, *Minimal*, *Viaje*) que agrupan formato, zona horaria, tema, capa y Acrylic. | `AuFocusBar` |
| `BL-27` | [x] | Baja | **Modo visual *Split-Flap* opcional** | Vista alternativa estilo *Sense Flip Clock* (`FlipClockView` / `FlipTileControl`) con tarjetas abatibles animadas (hora, minuto, segundos opcionales, 12/24h y barra de fecha opcional). | `flip-clock` |
| `BL-28` | [x] | Media | **Subtítulo opcional y modo compacto** | Segunda línea discreta configurable (ej. `"Tokio"`, recordatorio) y ocultación automática de elementos secundarios al escalar a tamaño muy pequeño. | `windows-hangul-clock`, `Clock_Sprite`, `flip-clock` |
| `BL-29` | [ ] | Baja | **Modo marquesina para textos largos** | Desplazamiento horizontal suave en bucle cuando se usa un formato largo o etiqueta dentro de un ancho máximo fijo. | `AuFocusBar` |

### 4. Plataforma, Empaquetado y Automatización

| ID | Estado | Prioridad | Funcionalidad / Mejora | Descripción | Origen |
|---|---|---|---|---|---|
| `BL-30` | [x] | Alta | **Migración a .NET 11 (`net11.0-windows`)** | Actualización desde `.NET Framework 4.8.1` a `.NET 11` con `PublishSingleFile` nativo (ya implementado). | Análisis inicial |
| `BL-31` | [ ] | Media | **Interfaz CLI para automatización** | Flags de línea de comandos (`--toggle`, `--countdown 15m`, `--profile Trabajo`) comunicándose con la instancia activa para Stream Deck o scripts. | Análisis inicial |
| `BL-32` | [x] | Alta | **Build ligero *framework-dependent*** | Perfil de publicación `--self-contained false` (~1–2 MB aprovechando .NET 11 instalado) frente al binario *all-in-one* de ~181 MB. | `flip-clock` |
| `BL-33` | [ ] | Media | **Scripts de publicación y *smoke test*** | Carpeta `scripts/` en PowerShell para publicar el `.exe` único, validar que arranca sin fallos tras publicar y capturar capturas limpias del reloj. | `AuFocusBar` |
| `BL-34` | [ ] | Baja | **Comprobador de actualizaciones** | Consultar GitHub Releases bajo demanda o al iniciar (si se habilita) comparando con `FileVersion`. | Análisis inicial |
| `BL-35` | [-] | — | **Reemplazo limpio al cambiar de carpeta** | *Descartado:* choca con el diseño de varios relojes, donde cada `.exe` copiado es un reloj independiente con su propio mutex y `.settings`. | **Nuevo:** `flip-clock` |

### 5. Información en pantalla

| ID | Estado | Prioridad | Funcionalidad / Mejora | Descripción | Origen |
|---|---|---|---|---|---|
| `BL-36` | [x] | Media | **Datos del clima con iconos** | Implementado con Open-Meteo (`WeatherService`), caché en disco, iconos vectoriales (`WeatherIcon`) y pie estilo *Sense Flip Clock* en `ClockFace` (ciudad, estado, icono día/noche, temperatura y máx./mín. en °C/°F). | Petición del usuario (*Sense Flip Clock*) |

**Notas de diseño de `BL-36`** (a validar al empezar):
- **Fuente de datos:** [Open-Meteo](https://open-meteo.com/) (gratuita, sin clave de API, para uso no comercial). Devuelve temperatura, mín./máx. del día, código de estado WMO y si es de día; alcanza con una petición `forecast` más la búsqueda de ciudades (`geocoding`).
- **Ubicación:** ciudad elegida a mano en ajustes (con buscador) y, opcionalmente, ubicación de Windows; sin permiso de ubicación se usa la ciudad manual.
- **Iconos:** mapear el código WMO + día/noche a glifos de `Segoe Fluent Icons`/`Segoe MDL2 Assets` (ya presentes en Windows 10/11) o a un set vectorial propio; la elección se decide con una prueba visual de ambos.
- **Presentación:** nueva línea o *subtítulo* bajo el reloj (se apoya en `BL-28`), con tokens nuevos para el formato (por ejemplo `{weather}`, `{temp}`, `{city}`) y opción de unidades °C/°F.
- **Robustez:** petición asíncrona fuera del hilo de UI (como en NTP), actualización cada 30 min, caché en disco con la última lectura, y si falla se muestra el último dato con indicación de antigüedad, o nada, sin afectar al reloj.
- **Privacidad:** solo se envían coordenadas aproximadas a Open-Meteo y solo con la opción activada (desactivada por defecto).
- **Relación con otros ítems:** encaja con la vista del *Sense Flip Clock* de `BL-27` (fecha, lugar y clima bajo las tarjetas) y con el segundo reloj por zona horaria de `BL-19`.

---

## Hoja de ruta de adopción de `flip-clock`

Estado: `[x]` hecho, `[-]` descartado. Lo tomado de `flip-clock` se reimplementó en nuestro código (no se copió).

| Fase | Contenido | Estado |
|---|---|---|
| 1 | `BL-14` imán al centro, `BL-22` selector de color, `BL-23` contraste automático (`BL-07` y `BL-35` descartados, ver tabla) | Hecha |
| 2 | `BL-03` alarma con parpadeo, `BL-17` botones al pasar el ratón, `BL-13` anclar sobre la barra de tareas, `BL-16` redimensionar por bordes | Hecha |
| 3 | `BL-04` volumen y MP3 con `MediaPlayer` y «clack» ligero opcional (sin el mezclador WASAPI de `flip-clock`) | Hecha |
| 4 | `BL-27` vista split-flap limitada a hora y minuto (segundos opcionales), con la estética del *Sense Flip Clock* de HTC: tarjetas claras, dígitos finos, «a. m.» pequeño, línea de fecha/lugar y segundo reloj para otra zona horaria | Hecha |

---

## Repositorios de referencia analizados

- `C:\dev\AuFocusBar` (barra de foco personal en Avalonia / .NET)
- `harrycat1494/flip-clock`
- `xairaven/AlarmClock`
- `grinefimov/ClockApp`
- `dsa28s/windows-hangul-clock`
- `monodyle/DigitalClock`
- `khalidabuhakmeh/AvaloniaClock`
- `GSCmax/Clock_Sprite`
- `danielchalmers/DesktopWidgets`
