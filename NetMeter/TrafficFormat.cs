using System.Globalization;

namespace NetMeter;

public static class TrafficFormat
{
    private static readonly CultureInfo Russian = CultureInfo.GetCultureInfo("ru-RU");

    public static string Volume(long bytes, bool english = false)
    {
        if (bytes == 0) return english ? "0 GB" : "0 ГБ";
        if (bytes < 100) return english ? "< 0.1 KB" : "< 0,1 КБ";

        decimal value = bytes / 1_000m;
        string unit = english ? "KB" : "КБ";
        if (value >= 999.95m)
        {
            value /= 1_000;
            unit = english ? "MB" : "МБ";
        }
        if (value >= 999.95m)
        {
            value /= 1_000;
            unit = english ? "GB" : "ГБ";
        }
        if (value >= 999.95m)
        {
            value /= 1_000;
            unit = english ? "TB" : "ТБ";
        }
        return value.ToString("0.#", english ? CultureInfo.InvariantCulture : Russian) + " " + unit;
    }
}
