using System.Diagnostics;
using System.Net;
using Meter;
using Xunit.Abstractions;

namespace Tests;

public class Stress(ITestOutputHelper output)
{
    [Theory]
    [InlineData(0)]
    [InlineData(1000)]
    public async Task QueueAccountsForEveryFrame(int megabits)
    {
        const int count = 1_000_000;
        var net = new Network([IPAddress.Parse("192.168.1.10")], [IPNetwork.Parse("192.168.1.0/24")]);
        var geo = new GeoCache();
        geo.Replace(_ => "US");
        using var ledger = new Ledger(":memory:");
        var pipe = new Pipeline(geo, (key, bytes) => ledger.Add(key, bytes));
        byte[] frame = new byte[80];
        frame[12] = 8;
        frame[14] = 0x45;
        frame[16] = 5;
        frame[17] = 220;
        frame[23] = 17;
        IPAddress.Parse("8.8.8.8").GetAddressBytes().CopyTo(frame, 26);
        IPAddress.Parse("192.168.1.10").GetAddressBytes().CopyTo(frame, 30);
        var consumer = Task.Run(pipe.Run);
        var timestamp = new DateTime(2026, 12, 30, 12, 0, 0);
        var timer = Stopwatch.StartNew();
        for (int i = 0; i < count; ++i)
        {
            if (megabits > 0 && i % 1000 == 0)
            {
                var delay = i * 1500d * 8 / (1000 * megabits) - timer.Elapsed.TotalMilliseconds;
                if (delay > 1) await Task.Delay((int)delay);
            }
            pipe.Accept(frame, 1514, 1, net, timestamp);
        }
        var submitted = timer.Elapsed.TotalSeconds;
        pipe.Complete();
        await consumer;
        timer.Stop();
        output.WriteLine($"Target={megabits} Frames={count} submitted_s={submitted:F4} total_s={timer.Elapsed.TotalSeconds:F4} lost={pipe.Lost} bytes={ledger.Received}");
        Assert.Equal((count - pipe.Lost) * 1500L, ledger.Received);
        Assert.True(ledger.Received > 0);
        Assert.Equal(0, pipe.Invalid + pipe.Short + pipe.Jumbo + pipe.Unsupported);
    }
}

