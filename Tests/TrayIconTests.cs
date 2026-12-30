using Meter;

namespace Tests;

public class TrayIconTests
{
    [Fact]
    public void SmallUsageWithSavedFiftyGbCap()
    {
        foreach (var size in new[] {16,20,24,28,32,40,48,64})
        foreach (long bytes in new long[] {0,1,20,40,80,150,500,1500,3000,5000,10000,50000,100000,500000,1000000,5000000,50000000,500000000,35500000000,50000000000})
        {
            var handle = TrayIcon.Create(size, new Quota(bytes, 50_000_000_000), false);
            Assert.NotEqual(IntPtr.Zero, handle);
            Assert.True(TrayIcon.DestroyIcon(handle));
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(16)]
    [InlineData(20)]
    [InlineData(24)]
    [InlineData(28)]
    [InlineData(32)]
    [InlineData(48)]
    [InlineData(128)]
    public void WindowsAcceptsIconAtDifferentScales(int size)
    {
        foreach (var quota in new[] { new Quota(0,0), new Quota(0,100), new Quota(71,100), new Quota(120,100) })
        foreach (var error in new[] { false, true })
        {
            var handle = TrayIcon.Create(size, quota, error);
            Assert.NotEqual(IntPtr.Zero, handle);
            Assert.True(TrayIcon.DestroyIcon(handle));
        }
    }
}
