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

public sealed record WeatherLocation(
    string Name,
    string? Admin1,
    string? Country,
    string? CountryCode,
    double Latitude,
    double Longitude)
{
    public string DisplayLabel
    {
        get
        {
            var parts = new List<string>();
            if (!string.IsNullOrWhiteSpace(Name)) parts.Add(Name.Trim());
            if (!string.IsNullOrWhiteSpace(Admin1) && !string.Equals(Admin1.Trim(), Name?.Trim(), StringComparison.OrdinalIgnoreCase))
                parts.Add(Admin1.Trim());
            if (!string.IsNullOrWhiteSpace(Country)) parts.Add(Country.Trim());
            return string.Join(", ", parts);
        }
    }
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

    /// <summary>
    /// How old a reading on disk may be before it is dropped instead of shown: past a day the temperature is
    /// worse than no temperature, and the clock is offline for hours at a time without saying so.
    /// </summary>
    public static readonly TimeSpan MaxCacheAge = TimeSpan.FromHours(24);

    private static readonly HttpClient SharedHttp = new() { Timeout = TimeSpan.FromSeconds(8) };

    private readonly Func<string, CancellationToken, Task<WeatherSnapshot>>? _customFetchAsync;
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
        _customFetchAsync = fetchAsync;
        _cachePath = cachePath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "AuDesktopClock",
            "weather-cache.json");
        _timer = new Timer(_ => _ = RefreshNowAsync());
    }

    public bool Enabled { get; private set; }
    public string City { get; private set; } = "Madrid";
    public double? Latitude { get; private set; }
    public double? Longitude { get; private set; }
    public WeatherSnapshot? Current { get; private set; }
    public string? LastError { get; private set; }

    public event EventHandler? WeatherUpdated;

    public void Configure(bool enabled, string? city, double? latitude = null, double? longitude = null)
    {
        var normalizedCity = string.IsNullOrWhiteSpace(city) ? "Madrid" : city.Trim();

        lock (_lock)
        {
            if (_disposed)
                return;

            _generation++;
            CancelInFlightLocked();

            Enabled = enabled;
            bool locationChanged = !string.Equals(City, normalizedCity, StringComparison.OrdinalIgnoreCase)
                || Latitude != latitude
                || Longitude != longitude;
            if (locationChanged)
                Current = null;

            City = normalizedCity;
            Latitude = latitude;
            Longitude = longitude;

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
        double? lat;
        double? lon;
        CancellationTokenSource cts;

        lock (_lock)
        {
            if (_disposed || !Enabled)
                return;

            CancelInFlightLocked();
            _generation++;
            generation = _generation;
            city = City;
            lat = Latitude;
            lon = Longitude;
            _cts = new CancellationTokenSource();
            cts = _cts;
        }

        try
        {
            var snapshot = await Task.Run(() =>
                _customFetchAsync != null
                    ? _customFetchAsync(city, cts.Token)
                    : FetchFromOpenMeteoAsync(city, lat, lon, cts.Token), cts.Token).ConfigureAwait(false);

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

    public static string DescribeWmoCode(int code, CultureInfo? culture = null)
    {
        bool english = culture != null && culture.TwoLetterISOLanguageName.Equals("en", StringComparison.OrdinalIgnoreCase);
        if (english)
        {
            return code switch
            {
                0 => "Clear",
                1 => "Mostly clear",
                2 => "Partly cloudy",
                3 => "Cloudy",
                45 or 48 => "Fog",
                >= 51 and <= 57 => "Drizzle",
                >= 61 and <= 67 => "Rain",
                >= 71 and <= 77 => "Snow",
                >= 80 and <= 82 => "Showers",
                85 or 86 => "Snow",
                >= 95 and <= 99 => "Thunderstorm",
                _ => "Cloudy",
            };
        }

        return code switch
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
    }

    public static IReadOnlyList<WeatherLocation> ParseGeocodingResultsJson(string json)
    {
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("results", out var results) || results.ValueKind != JsonValueKind.Array)
            return Array.Empty<WeatherLocation>();

        var list = new List<WeatherLocation>();
        foreach (var item in results.EnumerateArray())
        {
            var name = item.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
            if (string.IsNullOrWhiteSpace(name)) continue;
            var admin1 = item.TryGetProperty("admin1", out var a1) ? a1.GetString() : null;
            var country = item.TryGetProperty("country", out var c) ? c.GetString() : null;
            var countryCode = item.TryGetProperty("country_code", out var cc) ? cc.GetString() : null;
            var lat = item.GetProperty("latitude").GetDouble();
            var lon = item.GetProperty("longitude").GetDouble();
            list.Add(new WeatherLocation(name, admin1, country, countryCode, lat, lon));
        }
        return list;
    }

    public static async Task<IReadOnlyList<WeatherLocation>> SearchLocationsAsync(
        string query,
        string language = "es",
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(query) || query.Trim().Length < 2)
            return Array.Empty<WeatherLocation>();

        var lang = string.IsNullOrWhiteSpace(language) ? "es" : language.Trim();
        var url = $"https://geocoding-api.open-meteo.com/v1/search?name={Uri.EscapeDataString(query.Trim())}&count=8&language={Uri.EscapeDataString(lang)}&format=json";
        var json = await SharedHttp.GetStringAsync(url, cancellationToken).ConfigureAwait(false);
        return ParseGeocodingResultsJson(json);
    }

    public static WeatherLocation? ParseIpLocationJson(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.TryGetProperty("success", out var ok) && ok.ValueKind == JsonValueKind.False)
            return null;

        var city = root.TryGetProperty("city", out var c) ? c.GetString() : null;
        if (string.IsNullOrWhiteSpace(city))
            return null;

        var region = root.TryGetProperty("region", out var r) ? r.GetString() : null;
        var country = root.TryGetProperty("country", out var co) ? co.GetString() : null;
        var countryCode = root.TryGetProperty("country_code", out var cc) ? cc.GetString() : null;
        var lat = root.GetProperty("latitude").GetDouble();
        var lon = root.GetProperty("longitude").GetDouble();
        return new WeatherLocation(city, region, country, countryCode, lat, lon);
    }

    public static async Task<WeatherLocation?> DetectLocationByIpAsync(CancellationToken cancellationToken = default)
    {
        var json = await SharedHttp.GetStringAsync("https://ipwho.is/", cancellationToken).ConfigureAwait(false);
        return ParseIpLocationJson(json);
    }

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

    private static async Task<WeatherSnapshot> FetchFromOpenMeteoAsync(
        string city,
        double? latitude,
        double? longitude,
        CancellationToken cancellationToken)
    {
        string resolvedName = city;
        double latVal;
        double lonVal;

        if (latitude.HasValue && longitude.HasValue)
        {
            latVal = latitude.Value;
            lonVal = longitude.Value;
        }
        else
        {
            var geoUrl = $"https://geocoding-api.open-meteo.com/v1/search?name={Uri.EscapeDataString(city)}&count=1&language=es&format=json";
            var geoJson = await SharedHttp.GetStringAsync(geoUrl, cancellationToken).ConfigureAwait(false);
            var location = ParseGeocodingJson(geoJson)
                ?? throw new InvalidOperationException($"City '{city}' not found.");
            if (!string.IsNullOrWhiteSpace(location.Name))
                resolvedName = location.Name;
            latVal = location.Latitude;
            lonVal = location.Longitude;
        }

        var lat = latVal.ToString(CultureInfo.InvariantCulture);
        var lon = lonVal.ToString(CultureInfo.InvariantCulture);
        var forecastUrl = $"https://api.open-meteo.com/v1/forecast?latitude={lat}&longitude={lon}&current=temperature_2m,is_day,weather_code&daily=temperature_2m_max,temperature_2m_min&timezone=auto&forecast_days=1";
        var forecastJson = await SharedHttp.GetStringAsync(forecastUrl, cancellationToken).ConfigureAwait(false);

        return ParseForecastJson(forecastJson, resolvedName)
            ?? throw new InvalidOperationException("Invalid forecast response.");
    }

    /// <summary>
    /// Is this reading close enough to now to be shown? Both directions are checked, so a cache written while
    /// the machine clock was wrong (and therefore stamped in the future) cannot stay fresh forever.
    /// </summary>
    public static bool IsCacheFresh(WeatherSnapshot cached, DateTimeOffset now) =>
        (now - cached.UpdatedUtc).Duration() <= MaxCacheAge;

    private WeatherSnapshot? TryLoadCache(string city)
    {
        try
        {
            if (!File.Exists(_cachePath))
                return null;

            var cached = JsonSerializer.Deserialize<WeatherSnapshot>(File.ReadAllText(_cachePath));
            if (cached != null
                && string.Equals(cached.City, city, StringComparison.OrdinalIgnoreCase)
                && IsCacheFresh(cached, DateTimeOffset.UtcNow))
            {
                return cached;
            }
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
