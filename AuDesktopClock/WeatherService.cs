using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Text.Json;

namespace FlipClock;

public enum WeatherIconKind
{
    ClearDay,
    ClearNight,
    PartlyCloudyDay,
    PartlyCloudyNight,
    Cloudy,
    Fog,
    Rain,
    Snow,
    Storm,
}

public sealed record WeatherSnapshot(
    string City,
    double TempC,
    double HighC,
    double LowC,
    int WeatherCode,
    bool IsDay,
    DateTimeOffset UpdatedUtc)
{
    public static string FormatTemp(double tempC, bool useFahrenheit)
    {
        var value = useFahrenheit ? (tempC * 9 / 5) + 32 : tempC;
        var rounded = (int)Math.Round(value);
        return $"{rounded}°";
    }

    public string FormatCurrent(bool useFahrenheit) => FormatTemp(TempC, useFahrenheit);

    public string FormatRange(bool useFahrenheit) => $"{FormatTemp(HighC, useFahrenheit)}/{FormatTemp(LowC, useFahrenheit)}";
}

/// <summary>
/// Periodically fetches weather data from Open-Meteo (free, no API key) with local disk cache fallback.
/// </summary>
public sealed class WeatherService : IDisposable
{
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan RetryInterval = TimeSpan.FromMinutes(5);
    private static readonly HttpClient SharedHttp = new() { Timeout = TimeSpan.FromSeconds(8) };

    private readonly Func<string, CancellationToken, Task<WeatherSnapshot>> _fetchAsync;
    private readonly string _cachePath;
    private readonly object _lock = new();
    private readonly Timer _timer;

    private CancellationTokenSource? _cts;
    private int _generation;
    private bool _disposed;

    public WeatherService(
        Func<string, CancellationToken, Task<WeatherSnapshot>>? fetchAsync = null,
        string? cachePath = null)
    {
        _fetchAsync = fetchAsync ?? FetchFromOpenMeteoAsync;
        _cachePath = cachePath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "AuDesktopClock",
            "weather-cache.json");
        _timer = new Timer(_ => _ = RefreshNowAsync());
    }

    public bool Enabled { get; private set; }
    public string City { get; private set; } = "Madrid";
    public WeatherSnapshot? Current { get; private set; }
    public string? LastError { get; private set; }

    public event EventHandler? WeatherUpdated;

    public void Configure(bool enabled, string? city)
    {
        var normalizedCity = string.IsNullOrWhiteSpace(city) ? "Madrid" : city.Trim();

        lock (_lock)
        {
            if (_disposed)
                return;

            _generation++;
            CancelInFlightLocked();

            Enabled = enabled;
            if (!string.Equals(City, normalizedCity, StringComparison.OrdinalIgnoreCase))
                Current = null;

            City = normalizedCity;

            if (!enabled)
            {
                _timer.Change(Timeout.Infinite, Timeout.Infinite);
                LastError = null;
            }
            else if (Current == null)
            {
                Current = TryLoadCache(normalizedCity);
            }
        }

        WeatherUpdated?.Invoke(this, EventArgs.Empty);

        if (enabled)
            _ = RefreshNowAsync();
    }

    public async Task RefreshNowAsync()
    {
        int generation;
        string city;
        CancellationTokenSource cts;

        lock (_lock)
        {
            if (_disposed || !Enabled)
                return;

            CancelInFlightLocked();
            _generation++;
            generation = _generation;
            city = City;
            _cts = new CancellationTokenSource();
            cts = _cts;
        }

        try
        {
            var snapshot = await Task.Run(() => _fetchAsync(city, cts.Token), cts.Token).ConfigureAwait(false);

            lock (_lock)
            {
                if (_disposed || !Enabled || generation != _generation)
                    return;

                Current = snapshot;
                LastError = null;
                _timer.Change(RefreshInterval, Timeout.InfiniteTimeSpan);
            }

            TrySaveCache(snapshot);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception ex)
        {
            lock (_lock)
            {
                if (_disposed || !Enabled || generation != _generation)
                    return;

                LastError = ex.Message;
                _timer.Change(RetryInterval, Timeout.InfiniteTimeSpan);
            }
        }

        WeatherUpdated?.Invoke(this, EventArgs.Empty);
    }

    public void Dispose()
    {
        lock (_lock)
        {
            if (_disposed)
                return;

            _disposed = true;
            _generation++;
            CancelInFlightLocked();
        }

        _timer.Dispose();
    }

    private void CancelInFlightLocked()
    {
        if (_cts == null)
            return;

        try { _cts.Cancel(); }
        catch { }

        _cts.Dispose();
        _cts = null;
    }

    public static WeatherIconKind MapWmoCode(int code, bool isDay) => code switch
    {
        0 or 1 => isDay ? WeatherIconKind.ClearDay : WeatherIconKind.ClearNight,
        2 => isDay ? WeatherIconKind.PartlyCloudyDay : WeatherIconKind.PartlyCloudyNight,
        3 => WeatherIconKind.Cloudy,
        45 or 48 => WeatherIconKind.Fog,
        >= 51 and <= 67 => WeatherIconKind.Rain,
        >= 71 and <= 77 => WeatherIconKind.Snow,
        >= 80 and <= 82 => WeatherIconKind.Rain,
        85 or 86 => WeatherIconKind.Snow,
        >= 95 and <= 99 => WeatherIconKind.Storm,
        _ => WeatherIconKind.Cloudy,
    };

    public static string DescribeWmoCode(int code) => code switch
    {
        0 => "Despejado",
        1 => "Mayormente despejado",
        2 => "Poco nublado",
        3 => "Nublado",
        45 or 48 => "Niebla",
        >= 51 and <= 57 => "Llovizna",
        >= 61 and <= 67 => "Lluvia",
        >= 71 and <= 77 => "Nieve",
        >= 80 and <= 82 => "Chubascos",
        85 or 86 => "Nieve",
        >= 95 and <= 99 => "Tormenta",
        _ => "Nublado",
    };

    public static (string Name, double Latitude, double Longitude)? ParseGeocodingJson(string json)
    {
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("results", out var results) || results.GetArrayLength() == 0)
            return null;

        var first = results[0];
        var name = first.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
        var lat = first.GetProperty("latitude").GetDouble();
        var lon = first.GetProperty("longitude").GetDouble();
        return (name, lat, lon);
    }

    public static WeatherSnapshot? ParseForecastJson(string json, string city)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (!root.TryGetProperty("current", out var current) || !root.TryGetProperty("daily", out var daily))
            return null;

        var tempC = current.GetProperty("temperature_2m").GetDouble();
        var code = current.GetProperty("weather_code").GetInt32();
        var isDay = !current.TryGetProperty("is_day", out var dayProp) || dayProp.GetInt32() != 0;

        var highC = daily.GetProperty("temperature_2m_max")[0].GetDouble();
        var lowC = daily.GetProperty("temperature_2m_min")[0].GetDouble();

        return new WeatherSnapshot(city, tempC, highC, lowC, code, isDay, DateTimeOffset.UtcNow);
    }

    private static async Task<WeatherSnapshot> FetchFromOpenMeteoAsync(string city, CancellationToken cancellationToken)
    {
        var geoUrl = $"https://geocoding-api.open-meteo.com/v1/search?name={Uri.EscapeDataString(city)}&count=1&language=es&format=json";
        var geoJson = await SharedHttp.GetStringAsync(geoUrl, cancellationToken).ConfigureAwait(false);
        var location = ParseGeocodingJson(geoJson)
            ?? throw new InvalidOperationException($"City '{city}' not found.");

        var lat = location.Latitude.ToString(CultureInfo.InvariantCulture);
        var lon = location.Longitude.ToString(CultureInfo.InvariantCulture);
        var forecastUrl = $"https://api.open-meteo.com/v1/forecast?latitude={lat}&longitude={lon}&current=temperature_2m,is_day,weather_code&daily=temperature_2m_max,temperature_2m_min&timezone=auto&forecast_days=1";
        var forecastJson = await SharedHttp.GetStringAsync(forecastUrl, cancellationToken).ConfigureAwait(false);

        return ParseForecastJson(forecastJson, string.IsNullOrWhiteSpace(location.Name) ? city : location.Name)
            ?? throw new InvalidOperationException("Invalid forecast response.");
    }

    private WeatherSnapshot? TryLoadCache(string city)
    {
        try
        {
            if (!File.Exists(_cachePath))
                return null;

            var cached = JsonSerializer.Deserialize<WeatherSnapshot>(File.ReadAllText(_cachePath));
            if (cached != null && string.Equals(cached.City, city, StringComparison.OrdinalIgnoreCase))
                return cached;
        }
        catch
        {
        }

        return null;
    }

    private void TrySaveCache(WeatherSnapshot snapshot)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_cachePath)!);
            File.WriteAllText(_cachePath, JsonSerializer.Serialize(snapshot));
        }
        catch
        {
        }
    }
}
