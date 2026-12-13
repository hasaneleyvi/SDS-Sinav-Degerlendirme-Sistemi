using System.Globalization;
using Sds.Web.Data;
using Sds.Web.Services;

namespace Sds.Tests;

/// <summary>
/// Görev 47-A: canlı sürüm (Linux konteyneri, Render.com) hazırlığı — PORT, Türkçe kültür ve Linux'ta harf duyarlı dosya yolları.
/// </summary>
public class Gorev47Tests
{
    [Theory]
    [InlineData("10000", "http://0.0.0.0:10000")]
    [InlineData(" 8080 ", "http://0.0.0.0:8080")]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("abc", null)]
    [InlineData("0", null)]
    [InlineData("70000", null)]
    [InlineData("-5", null)]
    public void Port_environment_variable_becomes_listen_url(string? port, string? expected) =>
        Assert.Equal(expected, HostingSettings.UrlFromPort(port));

    [Fact]
    public void Turkish_culture_formats_numbers_with_comma_and_dotted_capital_i()
    {
        var culture = HostingSettings.ApplyTurkishCulture();

        Assert.Equal("tr-TR", culture.Name);
        Assert.Equal("tr-TR", CultureInfo.DefaultThreadCurrentCulture?.Name);
        Assert.Equal("62,74", 62.74m.ToString("0.00"));
        Assert.Equal("İ", "i".ToUpper());
        Assert.Equal("ı", "I".ToLower());
    }

    [Fact]
    public void Istanbul_time_zone_is_known()
    {
        // Dockerfile TZ=Europe/Istanbul (tzdata); Windows'ta da IANA adı ICU ile çözülür
        var zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Istanbul");
        Assert.Equal(TimeSpan.FromHours(3), zone.BaseUtcOffset);
    }

    /// <summary>Koddaki örnek dosya yolları diskteki adlarla HARFİ HARFİNE aynı olmalı: Windows harf duyarsızdır,
    /// Linux (canlı sürüm) değildir — "hoca/..." Windows'ta açılır, konteynerde "bulunamadı" olur.</summary>
    [Fact]
    public void Sample_file_paths_in_code_match_disk_names_exactly()
    {
        var paths = OptikSettingsService.SampleFileNames
            .Concat(new[]
            {
                $"{DemoPastTermSeeder.DemoFolder}/{DemoPastTermSeeder.VizeOptikFile}",
                $"{DemoPastTermSeeder.DemoFolder}/{DemoPastTermSeeder.FinalOptikFile}",
                $"{DemoPastTermSeeder.DemoFolder}/{DemoPastTermSeeder.ClassListFile}",
                $"Bologna/{DemoBolognaService.DefaultFile}"
            });

        foreach (var path in paths)
        {
            var current = TestSamples.Root;
            foreach (var part in path.Split('/'))
            {
                var names = Directory.GetFileSystemEntries(current).Select(Path.GetFileName).ToList();
                Assert.True(names.Contains(part, StringComparer.Ordinal), $"'{path}': '{part}' diskte bu harflerle yok ({current}).");
                current = Path.Combine(current, part);
            }
        }
    }
}
