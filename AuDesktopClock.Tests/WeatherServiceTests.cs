using System.IO;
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
}
