using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace KhsDualSound.App.Services;

public static class TrayIconHelper
{
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    public static Icon CreateKhsIcon()
    {
        using var bmp = new Bitmap(64, 64);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);

        // KHS ink rounded tile (#161715)
        using var bgBrush = new SolidBrush(Color.FromArgb(0x16, 0x17, 0x15));
        using var path = CreateRoundedRect(new RectangleF(2, 2, 60, 60), 16);
        g.FillPath(bgBrush, path);

        // Subtle border
        using var borderPen = new Pen(Color.FromArgb(0x3F, 0x45, 0x3A), 2f);
        g.DrawPath(borderPen, path);

        // Primary Lime dual-output sound arcs (#D4FA56)
        using var limePen = new Pen(Color.FromArgb(0xD4, 0xFA, 0x56), 5f)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round
        };
        using var limeBrush = new SolidBrush(Color.FromArgb(0xD4, 0xFA, 0x56));

        // Center node
        g.FillEllipse(limeBrush, 27, 27, 10, 10);

        // Left & Right output waves (dual sound symbol)
        g.DrawArc(limePen, 12, 16, 18, 32, 125, 110);
        g.DrawArc(limePen, 34, 16, 18, 32, -55, 110);

        IntPtr hIcon = bmp.GetHicon();
        try
        {
            using var temp = Icon.FromHandle(hIcon);
            return (Icon)temp.Clone();
        }
        finally
        {
            DestroyIcon(hIcon);
        }
    }

    private static GraphicsPath CreateRoundedRect(RectangleF bounds, float radius)
    {
        float d = radius * 2f;
        var gp = new GraphicsPath();
        gp.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
        gp.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
        gp.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
        gp.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
        gp.CloseFigure();
        return gp;
    }
}
