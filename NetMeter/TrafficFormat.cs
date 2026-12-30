using System.Globalization;

namespace NetMeter;

public static class TrafficFormat
{
    private static readonly CultureInfo Russian = CultureInfo.GetCultureInfo("ru-RU");

    public static string Volume(long bytes)
    {
        if (bytes == 0) return "0 ГБ";
        if (bytes < 100) return "< 0,1 КБ";

        decimal value = bytes / 1_000m;
        string unit = "КБ";
        if (value >= 999.95m)
        {
            value /= 1_000;
            unit = "МБ";
        }
        if (value >= 999.95m)
        {
            value /= 1_000;
            unit = "ГБ";
        }
        if (value >= 999.95m)
        {
            value /= 1_000;
            unit = "ТБ";
        }
        return value.ToString("0.#", Russian) + " " + unit;
    }
}
