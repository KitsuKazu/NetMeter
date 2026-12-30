using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace NetMeter.Design;

public static class Ring
{
    // Windows. Caller owns the transparent bitmap. Null limit disables quota.
    public static Bitmap Render(int size, long used, long? limit)
    {
        if (size < 8) throw new ArgumentOutOfRangeException(nameof(size));
        if (used < 0) throw new ArgumentOutOfRangeException(nameof(used));
        decimal p = limit is > 0 ? 100m * used / limit.Value : 0m;
        var color = ColorTranslator.FromHtml(p switch {
            >= 95m => "#DC3545", >= 85m => "#EB701B",
            >= 70m => "#D6A000", _ => "#008B83"
        });
        var bmp = new Bitmap(size, size, PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float w = size * .15f;
        float d = size - w - 1f;
        var rect = new RectangleF((size-d)/2, (size-d)/2, d, d);
        using var track = new Pen(Color.FromArgb(155, 124, 153, 183), w);
        using var arc = new Pen(color, w);
        g.DrawEllipse(track, rect);
        if (limit is null or <= 0 || p >= 100m) g.DrawEllipse(arc, rect);
        else if (p > 0) g.DrawArc(arc, rect, -90f, (float)(3.6m*p));
        return bmp;
    }
}
