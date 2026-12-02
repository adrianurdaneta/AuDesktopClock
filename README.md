# AuDesktopClock

Fork de uso personal basado en [DesktopClock](https://github.com/danielchalmers/DesktopClock) de Daniel Chalmers, migrado a **.NET 11 (`net11.0-windows`) / WPF** con mejoras visuales para Windows 11, sincronización NTP y configuración simplificada.

## Características principales

- **Reloj personalizable y cuenta atrás:** formato de fecha/hora configurable con vista previa en vivo, soporte para zonas horarias y cuenta atrás hacia fecha objetivo.
- **Sincronización NTP con fallback automático:** cliente SNTPv4 integrado (`pool.ntp.org` o servidor personalizado) con resolución asíncrona y retorno automático a la hora del sistema si el servidor no responde.
- **Systray por defecto y barra de tareas limpia:** inicia visible en la bandeja del sistema y oculto de la barra de tareas (`ShowInTaskbar = false`), con opción de ocultar de `Alt+Tab` y modo *click-through*.
- **Acabado visual Windows 11:**
  - **Modo Flip Clock (tarjetas abatibles):** vista opcional estilo *Sense Flip Clock* con animación de giro, segundos opcionales, formato 12/24 h (`a. m. / p. m.`) y barra de fecha.
  - **Dígitos tabulares** (`TabularDigits`) para evitar vibración horizontal en fuentes proporcionales.
  - **Fondo traslúcido Acrylic** nativo (`WindowBackdrop`) con esquinas redondeadas.
  - **Sombra proyectada** configurable (`DropShadowEnabled`).
  - Resolución correcta de subfamilias tipográficas condensadas y negritas (p. ej. `Arial Narrow` + `Bold`).
- **Alarma diaria y controles al pasar el ratón:** alarma diaria configurable con parpadeo en rojo (se silencia con un clic y se detiene sola tras 1 minuto), más botones discretos de *Pin* y *Campana* al pasar el cursor sobre el reloj.
- **Integración con el escritorio:** capa configurable (*Siempre encima*, *Normal*, *Fijar al escritorio* compatible con `Win+D`), **anclaje compacto sobre la barra de tareas**, ocultación automática en pantalla completa, ajuste a bordes y al centro de la pantalla (mantén `Ctrl` al arrastrar para moverlo libremente), **redimensionado arrastrando bordes/esquinas**, desplazamiento de píxeles OLED y **alertas de audio `.wav`/`.mp3` con volumen y duración máxima configurables**.
- **Colores:** selector propio con campo de saturación/brillo, barra de tono, campo `#HEX`, últimos 5 colores y vista previa en vivo en el reloj; opción de contraste automático del texto según el fondo.
- **Configuración por páginas:** ventana de ajustes reorganizada en 5 secciones (*Reloj y Hora*, *Cuenta atrás*, *Apariencia*, *Ventana*, *Alertas y Atajos*) con persistencia JSON portable junto al ejecutable (`.settings`).

## Requisitos y desarrollo

- **SDK:** [.NET 11 SDK](https://dotnet.microsoft.com/download) (`11.0.100`, configurado en [global.json](global.json)) sobre Windows 10/11.

```powershell
# Restaurar y compilar en Release
dotnet restore
dotnet build -c Release --no-restore

# Ejecutar la suite de pruebas (xUnit)
dotnet test -c Release --no-build --no-restore

# Verificar formato según .editorconfig
dotnet format --verify-no-changes --no-restore
```

### Publicación en un solo archivo (*Single-File*)

```powershell
# Versión self-contained (incluye runtime de .NET 11)
dotnet publish ./DesktopClock/DesktopClock.csproj -o publish/x64 -c Release --os win --arch x64

# Versión ligera framework-dependent (requiere .NET 11 Desktop Runtime instalado)
dotnet publish ./DesktopClock/DesktopClock.csproj -o publish/x64-lite -c Release --os win --arch x64 --self-contained false
```

## Estructura del repositorio

- [DesktopClock/](DesktopClock/) — Aplicación WPF principal (`MainWindow`, `SettingsWindow`, `OutlinedTextBlock`, `ClockTheme`, `Properties/Settings.cs`, `Utilities/`, `Themes/`, `Localization/`).
- [DesktopClock.Tests/](DesktopClock.Tests/) — Suite de pruebas unitarias con xUnit (`net11.0-windows`).
- [BACKLOG.md](BACKLOG.md) — Backlog consolidado de mejoras y nuevas funcionalidades planificadas.
- [Product.wxs](Product.wxs) — Definición de instalador MSI (WiX v4) heredada del proyecto original.

## Licencia

Distribuido bajo la licencia indicada en [LICENSE](LICENSE).
