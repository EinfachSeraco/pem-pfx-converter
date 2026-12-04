// Draws app.ico (16–256 px, PNG entries) and an optional preview PNG.
// Usage: dotnet run --project Tools/IconGen -- <output.ico> [preview.png]
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

int[] sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256];
var pngs = sizes.Select(s => (Size: s, Data: Render(s))).ToList();

using (var fs = File.Create(args[0]))
using (var w = new BinaryWriter(fs))
{
    w.Write((short)0); w.Write((short)1); w.Write((short)pngs.Count);
    int offset = 6 + 16 * pngs.Count;
    foreach (var (s, data) in pngs)
    {
        w.Write((byte)(s >= 256 ? 0 : s)); w.Write((byte)(s >= 256 ? 0 : s));
        w.Write((byte)0); w.Write((byte)0);
        w.Write((short)1); w.Write((short)32);
        w.Write(data.Length); w.Write(offset);
        offset += data.Length;
    }
    foreach (var (_, data) in pngs) w.Write(data);
}

if (args.Length > 1)
{
    // Preview: all sizes side by side on a light and a dark background
    using var sheet = new Bitmap(900, 600);
    using var g = Graphics.FromImage(sheet);
    g.Clear(Color.White);
    g.FillRectangle(new SolidBrush(Color.FromArgb(32, 32, 32)), 0, 300, 900, 300);
    foreach (var y0 in new[] { 20, 320 })
    {
        int x = 20;
        foreach (var (s, data) in pngs)
        {
            using var img = Image.FromStream(new MemoryStream(data));
            g.DrawImage(img, x, y0 + (256 - s) / 2, s, s);
            x += s + 16;
        }
    }
    sheet.Save(args[1], ImageFormat.Png);
}

static byte[] Render(int size)
{
    using var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
    using (var g = Graphics.FromImage(bmp))
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.CompositingQuality = CompositingQuality.HighQuality;
        g.Clear(Color.Transparent);
        float k = size / 256f;
        g.ScaleTransform(k, k);
        bool small = size <= 32;
        bool tiny = size <= 20;

        // Background: rounded square with a blue gradient
        var bg = new RectangleF(tiny ? 0 : 8, tiny ? 0 : 8, tiny ? 256 : 240, tiny ? 256 : 240);
        using (var path = RoundRect(bg, tiny ? 40 : 52))
        using (var brush = new LinearGradientBrush(new PointF(0, 0), new PointF(256, 256),
                   Color.FromArgb(0x3B, 0x82, 0xF6), Color.FromArgb(0x1E, 0x3A, 0x8A)))
        {
            g.FillPath(brush, path);
        }

        // Certificate (document)
        var doc = tiny ? new RectangleF(44, 24, 150, 140) : small ? new RectangleF(44, 22, 150, 124) : new RectangleF(58, 28, 124, 128);
        using (var path = RoundRect(doc, small ? 20 : 14))
        {
            using var shadow = new SolidBrush(Color.FromArgb(50, 0, 0, 30));
            g.TranslateTransform(0, 6);
            g.FillPath(shadow, path);
            g.TranslateTransform(0, -6);
            g.FillPath(Brushes.White, path);
        }

        // Text lines
        using (var linePen = new Pen(Color.FromArgb(0x9F, 0xB4, 0xD9), small ? 18 : 10) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            if (small)
            {
                g.DrawLine(linePen, 72, 64, 166, 64);
                if (!tiny) g.DrawLine(linePen, 72, 100, 130, 100);
            }
            else
            {
                g.DrawLine(linePen, 80, 58, 160, 58);
                g.DrawLine(linePen, 80, 80, 160, 80);
                g.DrawLine(linePen, 80, 102, 124, 102);
            }
        }

        // Seal with ribbons
        var amber = Color.FromArgb(0xF5, 0x9E, 0x0B);
        var amberDark = Color.FromArgb(0xD9, 0x77, 0x06);
        float cx = small ? 170 : 160, cy = small ? 128 : 128, r = small ? 36 : 28;
        if (!small)
        {
            using var rb = new SolidBrush(amberDark);
            g.FillPolygon(rb, [new PointF(cx - 20, cy + 10), new PointF(cx - 4, cy + 14), new PointF(cx - 14, cy + 46), new PointF(cx - 22, cy + 36), new PointF(cx - 32, cy + 40)]);
            g.FillPolygon(rb, [new PointF(cx + 20, cy + 10), new PointF(cx + 4, cy + 14), new PointF(cx + 14, cy + 46), new PointF(cx + 22, cy + 36), new PointF(cx + 32, cy + 40)]);
        }
        using (var sb = new SolidBrush(amber)) g.FillEllipse(sb, cx - r, cy - r, 2 * r, 2 * r);
        if (!small)
        {
            using var ring = new Pen(Color.FromArgb(220, 255, 255, 255), 4);
            g.DrawEllipse(ring, cx - r + 8, cy - r + 8, 2 * r - 16, 2 * r - 16);
        }

        // Arrows ⇄
        float t = small ? 22 : 13;
        using var arrowPen = new Pen(Color.White, t) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        float y1 = tiny ? 206 : small ? 180 : 184, y2 = small ? 222 : 216;
        float head = small ? 22 : 17;
        float xl = small ? 50 : 70, xr = small ? 206 : 186;
        g.DrawLine(arrowPen, xl, y1, xr, y1);
        g.DrawLines(arrowPen, [new PointF(xr - head, y1 - head), new PointF(xr, y1), new PointF(xr - head, y1 + head)]);
        if (!tiny)
        {
            g.DrawLine(arrowPen, xr, y2, xl, y2);
            g.DrawLines(arrowPen, [new PointF(xl + head, y2 - head), new PointF(xl, y2), new PointF(xl + head, y2 + head)]);
        }
    }
    using var ms = new MemoryStream();
    bmp.Save(ms, ImageFormat.Png);
    return ms.ToArray();
}

static GraphicsPath RoundRect(RectangleF r, float radius)
{
    float d = radius * 2;
    var p = new GraphicsPath();
    p.AddArc(r.X, r.Y, d, d, 180, 90);
    p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
    p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
    p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
    p.CloseFigure();
    return p;
}
