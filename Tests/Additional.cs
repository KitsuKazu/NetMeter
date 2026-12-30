using System.Net;
using Meter;

namespace Tests;

public class Additional
{
    [Fact]
    public void InvalidReplacementPreservesDatabase()
    {
        var fixture = Path.Combine(AppContext.BaseDirectory,"test.mmdb");
        Assert.True(File.Exists(fixture), "Test MMDB fixture missing");
        var installed = Path.GetTempFileName();
        var corrupt = Path.GetTempFileName();
        try
        {
            var cache = new GeoCache();
            using var geo = new Geo(cache, installed);
            geo.Load(fixture!, true);
            var original = File.ReadAllBytes(installed);
            File.WriteAllBytes(corrupt, original[..50]);
            Assert.ThrowsAny<Exception>(() => geo.Load(corrupt, true));
            Assert.Equal(original, File.ReadAllBytes(installed));
            Assert.Equal(Kind.Foreign, cache.Get(IPAddress.Parse("81.2.69.160")));
            Assert.False(File.Exists(installed + ".tmp"));
        }
        finally
        {
            File.Delete(installed);
            File.Delete(corrupt);
        }
    }

    [Fact]
    public void CacheIsBounded()
    {
        var cache = new GeoCache(2);
        var calls = 0;
        cache.Replace(_ => { calls++; return "RU"; });
        foreach (var address in new[] { "8.8.8.8", "8.8.8.8", "1.1.1.1", "9.9.9.9", "8.8.8.8" })
            Assert.Equal(Kind.Russia, cache.Get(IPAddress.Parse(address)));
        Assert.Equal(4, calls);
    }

    [Fact]
    public void QinQAndRawIPWithPadding()
    {
        byte[] frame = new byte[64];
        frame[12] = 0x88;
        frame[13] = 0xa8;
        frame[16] = 0x81;
        frame[20] = 8;
        frame[22] = 0x45;
        frame[25] = 28;
        frame[31] = 1;
        Assert.Equal(Result.Ok, Parser.Read(frame, 64, 1, out var tagged));
        Assert.Equal(28, tagged.Bytes);
        Assert.Equal(Result.Ok, Parser.Read(frame.AsSpan(22, 20), 28, 101, out var raw));
        Assert.Equal(tagged, raw);
        Assert.Equal(Result.Invalid, Parser.Read(frame.AsSpan(22, 20), 27, 101, out _));
    }

    [Fact]
    public void ManualChoiceExcludesUnderlyingAdapter()
    {
        var physical = new Adapter("one", "Ethernet", true, true, true);
        var tunnel = new Adapter("two", "Tailscale", false, true, true);
        Assert.False(physical.Select("two"));
        Assert.True(tunnel.Select("two"));
        Assert.False((tunnel with { Physical = true }).Auto);
        Assert.False((physical with { Gateway = false }).Auto);
        Assert.False((physical with { Active = false }).Auto);
    }

    [Fact]
    public void ConnectedPublicSubnetAndSpecialIPv6Excluded()
    {
        var local = IPAddress.Parse("2001:4860::10");
        var net = new Network([local], [IPNetwork.Parse("2001:4860::/64")]);
        foreach (var remote in new[] { "2001:4860::20", "::1", "fc00::1", "fe80::1", "ff02::1", "2001:db8::1", "::ffff:10.1.1.1" })
            Assert.Null(net.Route(new(local, IPAddress.Parse(remote), 60)));
        Assert.True(net.Route(new(local, IPAddress.Parse("2606:4700::1111"), 60))!.Value.Sent);
    }

    [Fact]
    public async Task PacketsAroundMidnightKeepTheirOriginalDates()
    {
        var net = new Network([IPAddress.Parse("192.168.1.10")], []);
        var geo = new GeoCache();
        geo.Replace(_ => "US");
        using var ledger = new Ledger(":memory:");
        var pipe = new Pipeline(geo, (key, bytes) => ledger.Add(key, bytes));
        byte[] ip = [0x45, 0, 0, 80, 0, 0, 0, 0, 64, 17, 0, 0, 192, 168, 1, 10, 1, 1, 1, 1];
        var first = new DateTime(2027, 1, 1);
        pipe.Accept(ip, 80, 101, net, first.AddTicks(-1));
        pipe.Accept(ip, 80, 101, net, first);
        pipe.Complete();
        await pipe.Run();
        var next = DateOnly.FromDateTime(first);
        var prev = next.AddDays(-1);
        Assert.Equal(80, ledger.Sum(Quota.Month(prev), prev)[3]);
        Assert.Equal(80, ledger.Sum(Quota.Month(next), next)[3]);
        Assert.Equal(2, ledger.Daily(prev, next).Count);
    }
}

