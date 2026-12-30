using System.Runtime.InteropServices;
using System.Buffers.Binary;
using System.Globalization;

namespace Meter;

public static class TrayIcon
{
    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern nint CreateIconFromResourceEx(byte[] data, uint length, bool icon,
        uint version, int width, int height, uint flags);

    [DllImport("user32.dll", ExactSpelling = true)]
    public static extern bool DestroyIcon(nint icon);

    public static nint Create(int pixels, Quota quota, bool error)
    {
        int size = Math.Clamp(pixels, 16, 128);
        var data = Render(size, quota, error);
        return CreateIconFromResourceEx(data, (uint)data.Length, true, 0x30000, size, size, 0);
    }

    // Standard icon resource: 40-byte DIB header, bottom-up BGRA pixels, padded AND mask.
    internal static byte[] Render(int size, Quota quota, bool error)
    {
        int maskStride = (size + 31) / 32 * 4;
        int mask = 40 + size * size * 4;
        byte[] image = new byte[mask + maskStride * size];
        BinaryPrimitives.WriteInt32LittleEndian(image, 40);
        BinaryPrimitives.WriteInt32LittleEndian(image.AsSpan(4), size);
        BinaryPrimitives.WriteInt32LittleEndian(image.AsSpan(8), size * 2);
        image[12] = 1;
        image[14] = 32;
        var color = int.Parse(quota.Color.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        double sweep = quota.Limit <= 0 ? Math.Tau : Math.Tau * (double)Math.Min(quota.Percent,100m) / 100;
        double radius = size * .425 - .5;
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            double dx = x + .5 - size / 2d;
            double dy = y + .5 - size / 2d;
            var angle = Math.Atan2(dx, -dy);
            if (angle < 0) angle += Math.Tau;
            bool filled = angle < sweep;
            double coverage = Math.Clamp(size * .075 + .5 - Math.Abs(Math.Sqrt(dx*dx + dy*dy) - radius), 0, 1);
            int rgb = filled ? color : 0x7C99B7;
            int alpha = (int)Math.Round(coverage * (filled ? 255 : 155));
            if (error && Math.Abs(dx + dy) <= size * .10 && Math.Max(Math.Abs(dx), Math.Abs(dy)) < size * .42)
            {
                rgb = 0xDC143C;
                alpha = 255;
            }
            int row = size - 1 - y;
            int offset = 40 + (row * size + x) * 4;
            if (alpha == 0) image[mask + row * maskStride + x / 8] |= (byte)(128 >> (x % 8));
            for (int channel = 0; channel < 3; channel++)
                image[offset + channel] = (byte)(((rgb >> (8 * channel)) & 255) * alpha / 255);
            image[offset + 3] = (byte)alpha;
        }
        return image;
    }
}
