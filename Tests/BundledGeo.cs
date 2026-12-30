using System.Net;
using Meter;

namespace Tests;

public class BundledGeo
{
    [Fact]
    public void StartupUsesBundleWithoutOverwritingImport()
    {
        var testDir = Directory.CreateTempSubdirectory("NetMeterTest");
        var user = Path.Combine(testDir.FullName, "Country.mmdb");
        var bundle = Path.Combine(testDir.FullName, Geo.BundledName);
        try
        {
            var cache = new GeoCache();
            using var geo = new Geo(cache, user);
            geo.LoadStartup(testDir.FullName);
            Assert.False(geo.Ready);

            var fixture = Path.Combine(AppContext.BaseDirectory, "test.mmdb");
            var release = Environment.GetEnvironmentVariable("NETMETER_RELEASE_DB");
            File.Copy(release ?? fixture, bundle);
            geo.LoadStartup(testDir.FullName);
            Assert.True(geo.Ready);
            Assert.False(File.Exists(user));
            Assert.Contains("из комплекта", geo.Status);
            if (release != null)
            {
                Assert.Contains("DBIP-Country-Lite", geo.Status);
                Assert.Equal(Kind.Foreign, cache.Get(IPAddress.Parse("8.8.8.8")));
                Assert.Equal(Kind.Russia, cache.Get(IPAddress.Parse("77.88.8.8")));
            }

            File.Copy(fixture, user);
            geo.LoadStartup(testDir.FullName);
            Assert.Contains("GeoIP2-Country", geo.Status);
            Assert.DoesNotContain("из комплекта", geo.Status);

            File.WriteAllText(user, "invalid");
            geo.LoadStartup(testDir.FullName);
            Assert.True(geo.Ready);
            Assert.Contains("ошибки импорта", geo.Status);
            Assert.Equal("invalid", File.ReadAllText(user));
        }
        finally
        {
            File.Delete(bundle);
            File.Delete(user);
            testDir.Delete();
        }
    }
}
