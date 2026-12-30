namespace Tests;

public class FormatTests
{
    [Theory]
    [InlineData(0, "0 ГБ")]
    [InlineData(40, "< 0,1 КБ")]
    [InlineData(100, "0,1 КБ")]
    [InlineData(1500, "1,5 КБ")]
    [InlineData(999949, "999,9 КБ")]
    [InlineData(999950, "1 МБ")]
    [InlineData(1000000, "1 МБ")]
    [InlineData(412345678, "412,3 МБ")]
    [InlineData(1000000000, "1 ГБ")]
    [InlineData(35500000000, "35,5 ГБ")]
    [InlineData(1000000000000, "1 ТБ")]
    public void Volume(long bytes, string expected) =>
        Assert.Equal(expected, NetMeter.TrafficFormat.Volume(bytes));

    [Theory]
    [InlineData(0, "0 GB")]
    [InlineData(50, "< 0.1 KB")]
    [InlineData(1500, "1.5 KB")]
    [InlineData(1000000, "1 MB")]
    [InlineData(35500000000, "35.5 GB")]
    [InlineData(1000000000000, "1 TB")]
    public void EnglishVolume(long bytes, string expected) =>
        Assert.Equal(expected, NetMeter.TrafficFormat.Volume(bytes, true));
}
