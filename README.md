# AuDesktopClock

Fork de uso personal basado en [Flip Clock](https://github.com/harrycat1494/flip-clock) (licencia MIT), migrado a **.NET 11 (`net11.0-windows`) / WPF** con sincronización NTP, icono en la bandeja del sistema (*systray*), modo *Click-Through* y soporte de zona horaria.

*(La base anterior basada en DesktopClock queda archivada en la rama `archive/desktopclock-base`).*

## Características principales

- **Reloj split-flap exacto (Flip Clock):** tarjetas abatibles vectoriales con animación física, carcasa con bisel/grano, modo compacto automático al reducir el tamaño, tema **Black / White** y selector de color HSV de 3 partes (*Digits / Flaps / Frame* con últimos 5 colores).
- **Sonido mecánico real:** mezcla WASAPI de baja latencia con 8 muestras reales de solapa (`Assets/flap1..8.wav`), configurable (*cada giro*, *a la hora en punto* o *apagado*).
- **Alarma integrada:** ajuste directo sobre las tarjetas con flechas, parpadeo en rojo al sonar, silenciado con clic y parada automática tras 1 minuto.
- **Sincronización NTP con fallback:** cliente SNTPv4 asíncrono (`pool.ntp.org` o servidor en `settings.json`) con retorno automático a la hora del sistema si no hay conexión.
- **Datos del clima estilo *Sense Flip Clock*:** consulta gratuita sin API key a Open-Meteo (ciudad, estado, icono vectorial día/noche, temperatura actual y máx./mín. en °C o °F) con caché local en disco.
- **Pantalla de configuración moderna:** ventana dedicada (`Configuración…` en el menú contextual o desde el *systray*) con estética oscura y acento ámbar, organizada por secciones (*Reloj y hora*, *Apariencia*, *Textos*, *Clima*, *Alarma y sonido*, *Ventana y sistema*) con cambios en vivo (transparencia, idioma/cultura, formato de fecha, tamaños/colores de textos, buscador geográfico de clima y segunda hora con clima asociado en banda inferior).
- **Systray y barra de tareas limpia:** icono en la bandeja del sistema (clic izquierdo trae al frente, doble clic alterna *Click-Through*, clic derecho abre el menú) y ocultación garantizada de la barra de tareas y `Alt+Tab`.
- **Integración con el escritorio:** *Always on top* con pin rápido, anclaje compacto sobre la barra de tareas (*Put on the taskbar*), **atajos de teclado globales**, ***Fade / Peek* al pasar el cursor** (`Ctrl` para interactuar), **anclaje rápido a esquinas/centro** con retorno a la posición previa, imán al centro de pantalla (mantén `Ctrl` para mover libremente), redimensionado arrastrando bordes/esquinas y ocultación en pantalla completa.

## Requisitos y desarrollo

- **SDK:** [.NET 11 SDK](https://dotnet.microsoft.com/download) (`11.0.100`, configurado en [global.json](global.json)) sobre Windows 10/11.

```powershell
# Restaurar y compilar en Release
dotnet restore
dotnet build -c Release --no-restore

# Ejecutar la suite de pruebas (xUnit)
dotnet test -c Release --no-build --no-restore
```

### Publicación en un solo archivo (*Single-File*)

```powershell
# Versión ligera framework-dependent (requiere .NET 11 Desktop Runtime instalado)
dotnet publish ./AuDesktopClock/AuDesktopClock.csproj -o publish/x64-lite -c Release --os win --arch x64 --self-contained false

# Versión self-contained (incluye runtime de .NET 11)
dotnet publish ./AuDesktopClock/AuDesktopClock.csproj -o publish/x64 -c Release --os win --arch x64
```

## Estructura del repositorio

- [AuDesktopClock/](AuDesktopClock/) — Aplicación WPF principal (`ClockWindow`, `ClockFace`, `Flaps`, `FlapSound`, `ColorWindow`, `SettingsWindow`, `NtpTimeService`, `WeatherService`, `Settings`, `Assets/`).
- [AuDesktopClock.Tests/](AuDesktopClock.Tests/) — Suite de pruebas unitarias con xUnit (`net11.0-windows`).
- [BACKLOG.md](BACKLOG.md) — Backlog de mejoras futuras (incluyendo `BL-36` datos del clima con iconos estilo *Sense Flip Clock*).
- [LICENSE](LICENSE) y [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) — Licencia MIT y avisos de terceros.
