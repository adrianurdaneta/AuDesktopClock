using System.Globalization;
using System.IO;
using System.Text.Json;
using FlipClock;

namespace AuDesktopClock.Tests;

public class WeatherServiceTests
{
    [Theory]
    [InlineData(0, true, WeatherIconKind.ClearDay)]
    [InlineData(0, false, WeatherIconKind.ClearNight)]
    [InlineData(2, true, WeatherIconKind.PartlyCloudyDay)]
    [InlineData(2, false, WeatherIconKind.PartlyCloudyNight)]
    [InlineData(3, true, WeatherIconKind.Cloudy)]
    [InlineData(45, true, WeatherIconKind.Fog)]
    [InlineData(61, true, WeatherIconKind.Rain)]
    [InlineData(73, true, WeatherIconKind.Snow)]
    [InlineData(95, true, WeatherIconKind.Storm)]
    public void MapWmoCode_MapsExpectedIconKinds(int code, bool isDay, WeatherIconKind expected)
    {
        Assert.Equal(expected, WeatherService.MapWmoCode(code, isDay));
    }

    [Theory]
    [InlineData(0, "Despejado")]
    [InlineData(2, "Poco nublado")]
    [InlineData(3, "Nublado")]
    [InlineData(45, "Niebla")]
    [InlineData(63, "Lluvia")]
    [InlineData(75, "Nieve")]
    [InlineData(95, "Tormenta")]
    public void DescribeWmoCode_ReturnsSpanishDescription(int code, string expected)
    {
        Assert.Equal(expected, WeatherService.DescribeWmoCode(code));
    }

    [Fact]
    public void ParseGeocodingJson_ExtractsFirstLocation()
    {
        const string json = """{"results":[{"name":"San Fernando de Henares","latitude":40.4239,"longitude":-3.5353}]}""";

        var result = WeatherService.ParseGeocodingJson(json);

        Assert.NotNull(result);
        Assert.Equal("San Fernando de Henares", result.Value.Name);
        Assert.Equal(40.4239, result.Value.Latitude, 4);
        Assert.Equal(-3.5353, result.Value.Longitude, 4);
    }

    [Fact]
    public void ParseForecastJson_ExtractsCurrentAndDailyRange()
    {
        const string json = """
        {
          "current": { "temperature_2m": 4.2, "is_day": 0, "weather_code": 0 },
          "daily": { "temperature_2m_max": [13.1], "temperature_2m_min": [-0.3] }
        }
        """;

        var snapshot = WeatherService.ParseForecastJson(json, "Madrid");

        Assert.NotNull(snapshot);
        Assert.Equal("Madrid", snapshot.City);
        Assert.Equal("4°", snapshot.FormatCurrent(useFahrenheit: false));
        Assert.Equal("13°/0°", snapshot.FormatRange(useFahrenheit: false));
        Assert.Equal("40°", snapshot.FormatCurrent(useFahrenheit: true));
        Assert.False(snapshot.IsDay);
    }

    [Fact]
    public async Task WeatherService_CachesSuccessAndPreservesCacheOnFailure()
    {
        var cachePath = Path.Combine(Path.GetTempPath(), $"weather-cache-{Guid.NewGuid():N}.json");
        var shouldFail = false;

        try
        {
            using var service = new WeatherService(
                (city, _) => shouldFail
                    ? Task.FromException<WeatherSnapshot>(new InvalidOperationException("offline"))
                    : Task.FromResult(new WeatherSnapshot(city, 18.4, 22.0, 11.0, 1, true, DateTimeOffset.UtcNow)),
                cachePath);

            service.Configure(true, "Madrid");
            await service.RefreshNowAsync();

            Assert.NotNull(service.Current);
            Assert.Equal("Madrid", service.Current.City);
            Assert.True(File.Exists(cachePath));

            shouldFail = true;
            await service.RefreshNowAsync();

            Assert.NotNull(service.Current);
            Assert.Equal(18.4, service.Current.TempC);
            Assert.Equal("offline", service.LastError);
        }
        finally
        {
            if (File.Exists(cachePath))
                File.Delete(cachePath);
        }
    }

    [Fact]
    public void ParseGeocodingResultsJson_ReturnsMultipleMatchesWithDisplayLabels()
    {
        const string json = """
        {
          "results": [
            { "name": "Valencia", "admin1": "Comunidad Valenciana", "country": "España", "country_code": "ES", "latitude": 39.4697, "longitude": -0.3774 },
            { "name": "Valencia", "admin1": "Carabobo", "country": "Venezuela", "country_code": "VE", "latitude": 10.162, "longitude": -68.0077 }
          ]
        }
        """;

        var results = WeatherService.ParseGeocodingResultsJson(json);

        Assert.Equal(2, results.Count);
        Assert.Equal("Valencia, Comunidad Valenciana, España", results[0].DisplayLabel);
        Assert.Equal(39.4697, results[0].Latitude, 4);
        Assert.Equal("Valencia, Carabobo, Venezuela", results[1].DisplayLabel);
        Assert.Equal(-68.0077, results[1].Longitude, 4);
    }

    [Fact]
    public void ParseIpLocationJson_HandlesValidAndFailedPayloads()
    {
        const string validJson = """
        {
          "success": true,
          "city": "Madrid",
          "region": "Madrid",
          "country": "Spain",
          "country_code": "ES",
          "latitude": 40.4165,
          "longitude": -3.7026
        }
        """;
        var loc = WeatherService.ParseIpLocationJson(validJson);
        Assert.NotNull(loc);
        Assert.Equal("Madrid, Spain", loc.DisplayLabel);
        Assert.Equal(40.4165, loc.Latitude, 4);

        const string failedJson = """{ "success": false, "message": "reserved range" }""";
        Assert.Null(WeatherService.ParseIpLocationJson(failedJson));
    }

    [Fact]
    public void DescribeWmoCode_SupportsSpanishAndEnglish()
    {
        Assert.Equal("Tormenta", WeatherService.DescribeWmoCode(95, CultureInfo.GetCultureInfo("es-ES")));
        Assert.Equal("Thunderstorm", WeatherService.DescribeWmoCode(95, CultureInfo.GetCultureInfo("en-US")));
    }

    [Theory]
    [InlineData(10, true)]
    [InlineData(1439, true)]
    [InlineData(1441, false)]
    [InlineData(-1441, false)]
    public void IsCacheFresh_AcceptsReadingsWithinADayOfNowInEitherDirection(int ageMinutes, bool expected)
    {
        var now = new DateTimeOffset(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);
        var cached = new WeatherSnapshot("Madrid", 18.4, 22.0, 11.0, 1, true, now.AddMinutes(-ageMinutes));

        Assert.Equal(expected, WeatherService.IsCacheFresh(cached, now));
    }

    [Fact]
    public async Task CachedWeather_IsShownOnlyWhileItIsRecent()
    {
        var cachePath = Path.Combine(Path.GetTempPath(), $"weather-cache-{Guid.NewGuid():N}.json");

        try
        {
            var offline = new InvalidOperationException("offline");

            // Two days old: the footer stays empty instead of showing a temperature nobody measured.
            var stale = new WeatherSnapshot("Madrid", 18.4, 22.0, 11.0, 1, true, DateTimeOffset.UtcNow.AddDays(-2));
            File.WriteAllText(cachePath, JsonSerializer.Serialize(stale));
            using (var staleService = new WeatherService(
                (_, _) => Task.FromException<WeatherSnapshot>(offline), cachePath))
            {
                staleService.Configure(true, "Madrid");
                await staleService.RefreshNowAsync();

                Assert.Null(staleService.Current);
            }

            // Ten minutes old: shown, and the failed refresh is reported next to it.
            var recent = stale with { UpdatedUtc = DateTimeOffset.UtcNow.AddMinutes(-10) };
            File.WriteAllText(cachePath, JsonSerializer.Serialize(recent));
            using (var recentService = new WeatherService(
                (_, _) => Task.FromException<WeatherSnapshot>(offline), cachePath))
            {
                recentService.Configure(true, "Madrid");

                Assert.NotNull(recentService.Current);
                Assert.Equal(18.4, recentService.Current.TempC);

                await recentService.RefreshNowAsync();
                Assert.Equal("offline", recentService.LastError);
                Assert.NotNull(recentService.Current);
            }
        }
        finally
        {
            if (File.Exists(cachePath))
                File.Delete(cachePath);
        }
    }
}
