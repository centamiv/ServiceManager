using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace ServiceManager;

/// <summary>Draws the tray icon (a database cylinder coloured by state) and the status dots used in menus.</summary>
internal static partial class IconFactory
{
    private static readonly Dictionary<(GroupState, int), Icon> IconCache = [];
    private static readonly Dictionary<(GroupState, int), Bitmap> DotCache = [];

    public static Color ColorFor(GroupState state) => state switch
    {
        GroupState.Running => Color.FromArgb(46, 160, 67),
        GroupState.Partial => Color.FromArgb(214, 150, 20),
        GroupState.Pending => Color.FromArgb(56, 139, 253),
        GroupState.Missing => Color.FromArgb(218, 54, 51),
        _ => Color.FromArgb(128, 134, 142),
    };

    public static Icon TrayIcon(GroupState state)
    {
        // Draw at twice the nominal size: Windows scales it down nicely and it stays sharp on high-DPI screens.
        var size = Math.Max(32, SystemInformation.SmallIconSize.Width * 2);
        if (IconCache.TryGetValue((state, size), out var cached)) return cached;

        using var bitmap = DrawDatabase(size, ColorFor(state));
        var handle = bitmap.GetHicon();
        try
        {
            using var temp = Icon.FromHandle(handle);
            var icon = (Icon)temp.Clone();
            IconCache[(state, size)] = icon;
            return icon;
        }
        finally
        {
            DestroyIcon(handle);
        }
    }

    public static Bitmap Dot(GroupState state, int size)
    {
        if (DotCache.TryGetValue((state, size), out var cached)) return cached;

        var bitmap = new Bitmap(size, size);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var color = ColorFor(state);
            var inset = size * 0.2f;
            var rect = new RectangleF(inset, inset, size - 2 * inset, size - 2 * inset);
            using var brush = new SolidBrush(color);
            using var pen = new Pen(ControlPaint.Dark(color, 0.1f), Math.Max(1f, size / 16f));
            g.FillEllipse(brush, rect);
            g.DrawEllipse(pen, rect);
        }
        DotCache[(state, size)] = bitmap;
        return bitmap;
    }

    private static readonly Dictionary<(GroupAction, int), Bitmap> ActionCache = [];

    /// <summary>Menu glyphs: a green "play" triangle, a blue circular arrow and a red square.</summary>
    public static Bitmap ActionIcon(GroupAction action, int size)
    {
        if (ActionCache.TryGetValue((action, size), out var cached)) return cached;

        var bitmap = new Bitmap(size, size);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            float s = size;

            switch (action)
            {
                case GroupAction.Start:
                {
                    var color = ColorFor(GroupState.Running);
                    PointF[] triangle = [new(s * 0.25f, s * 0.15f), new(s * 0.85f, s * 0.5f), new(s * 0.25f, s * 0.85f)];
                    using var brush = new SolidBrush(color);
                    using var pen = new Pen(ControlPaint.Dark(color, 0.1f), Math.Max(1f, s / 16f)) { LineJoin = LineJoin.Round };
                    g.FillPolygon(brush, triangle);
                    g.DrawPolygon(pen, triangle);
                    break;
                }
                case GroupAction.Stop:
                {
                    var color = ColorFor(GroupState.Missing);
                    var rect = new RectangleF(s * 0.2f, s * 0.2f, s * 0.6f, s * 0.6f);
                    using var path = RoundedRect(rect, s * 0.1f);
                    using var brush = new SolidBrush(color);
                    using var pen = new Pen(ControlPaint.Dark(color, 0.1f), Math.Max(1f, s / 16f));
                    g.FillPath(brush, path);
                    g.DrawPath(pen, path);
                    break;
                }
                case GroupAction.Restart:
                {
                    var color = ColorFor(GroupState.Pending);
                    float stroke = Math.Max(1.5f, s * 0.14f);
                    var arc = new RectangleF(s * 0.2f, s * 0.2f, s * 0.6f, s * 0.6f);
                    using var pen = new Pen(color, stroke) { StartCap = LineCap.Round };
                    // Open circle from the top, clockwise, leaving a gap at the top-right for the arrow head.
                    g.DrawArc(pen, arc, -60, 300);

                    // Arrow head at the end of the arc (angle -60°), pointing clockwise.
                    double a = -60 * Math.PI / 180;
                    float r = arc.Width / 2, cx = arc.X + r, cy = arc.Y + r;
                    var tip = new PointF(cx + r * (float)Math.Cos(a), cy + r * (float)Math.Sin(a));
                    float head = s * 0.26f;
                    PointF[] arrow =
                    [
                        new(tip.X - head * 0.15f, tip.Y - head * 0.75f),
                        new(tip.X + head * 0.75f, tip.Y + head * 0.15f),
                        new(tip.X - head * 0.55f, tip.Y + head * 0.45f),
                    ];
                    using var brush = new SolidBrush(color);
                    g.FillPolygon(brush, arrow);
                    break;
                }
            }
        }
        ActionCache[(action, size)] = bitmap;
        return bitmap;
    }

    private static GraphicsPath RoundedRect(RectangleF r, float radius)
    {
        var d = radius * 2;
        var path = new GraphicsPath();
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static Bitmap DrawDatabase(int size, Color color)
    {
        var bitmap = new Bitmap(size, size);
        using var g = Graphics.FromImage(bitmap);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        float s = size;
        float x = s * 0.14f, w = s * 0.72f;
        float top = s * 0.06f, bottom = s * 0.94f;
        float eh = s * 0.26f; // ellipse height

        var outline = ControlPaint.Dark(color, 0.25f);
        var light = ControlPaint.Light(color, 0.6f);
        float stroke = Math.Max(1f, s / 16f);

        using var bodyPath = new GraphicsPath();
        bodyPath.AddArc(x, bottom - eh, w, eh, 0, 180);
        bodyPath.AddLine(x, bottom - eh / 2, x, top + eh / 2);
        bodyPath.AddArc(x, top, w, eh, 180, 180);
        bodyPath.AddLine(x + w, top + eh / 2, x + w, bottom - eh / 2);
        bodyPath.CloseFigure();

        using (var brush = new LinearGradientBrush(new RectangleF(x, top, w, bottom - top),
                   ControlPaint.Light(color, 0.15f), color, LinearGradientMode.Horizontal))
        {
            g.FillPath(brush, bodyPath);
        }

        using var bandPen = new Pen(Color.FromArgb(200, Color.White), stroke);
        float span = (bottom - eh / 2) - (top + eh / 2);
        for (var i = 1; i <= 2; i++)
        {
            float cy = top + eh / 2 + span * i / 3f;
            g.DrawArc(bandPen, x + stroke / 2, cy - eh / 2, w - stroke, eh, 15, 150);
        }

        using (var topBrush = new SolidBrush(light))
            g.FillEllipse(topBrush, x, top, w, eh);

        using var outlinePen = new Pen(outline, stroke);
        g.DrawPath(outlinePen, bodyPath);
        g.DrawEllipse(outlinePen, x, top, w, eh);

        return bitmap;
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyIcon(IntPtr handle);
}
