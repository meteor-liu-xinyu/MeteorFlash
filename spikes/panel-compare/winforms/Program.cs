using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Windows.Forms;

// pot-meteor / 方案对比原型：WinForms 自绘 pot 风格翻译面板（深色主题）
// 全部内容用 GDI+ 在离屏位图上绘制，和 WPF 原型、pot 截图并排对比
static class Program
{
    const string Ui = "Microsoft YaHei UI";
    const string Latin = "Segoe UI";
    const string Icons = "Segoe MDL2 Assets";
    const string Sym = "Segoe UI Symbol";

    static readonly Color Bg = C("#202020"), Fg = C("#E7E7E7"), C1 = C("#282828"), C2 = C("#303030"),
        Muted = C("#686868"), Dim = C("#A7A7A7"), Primary = C("#49CEE9"), PrimaryFg = C("#181818"),
        PillBorder = C("#4A4A4A"), Green = C("#1FB141"), Blue = C("#2E6BFF"), GoogleBlue = C("#4285F4"),
        Red = C("#D93025"), Purple = C("#A66BFF");

    static Color C(string hex) => ColorTranslator.FromHtml(hex);

    [STAThread]
    static void Main(string[] args)
    {
        string outPath = args.Length > 0 ? args[0] : "winforms-dark.png";
        double scale = args.Length > 1 ? double.Parse(args[1]) : 2.0;
        int w = (int)Math.Round(350 * scale), h = (int)Math.Round(542 * scale);

        using var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.Clear(Color.Transparent);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.CompositingQuality = CompositingQuality.HighQuality;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.ScaleTransform((float)scale, (float)scale);
        g.PageUnit = GraphicsUnit.Pixel;

        Draw(g);
        bmp.Save(outPath, ImageFormat.Png);
        Console.WriteLine($"winforms rendered -> {outPath} ({w}x{h})");
    }

    // ---------- 基础绘制 ----------
    static GraphicsPath RoundRect(float x, float y, float w, float h, float tl, float tr, float br, float bl)
    {
        var p = new GraphicsPath();
        // 限制半径
        float max = Math.Min(w, h) / 2f;
        tl = Math.Min(tl, max); tr = Math.Min(tr, max); br = Math.Min(br, max); bl = Math.Min(bl, max);
        // 必须显式补上直线段：GDI+ 的 CloseFigure 会把最后一个弧的终点直线连回起点
        if (tl > 0) p.AddArc(x, y, tl * 2, tl * 2, 180, 90);
        p.AddLine(x + tl, y, x + w - tr, y);
        if (tr > 0) p.AddArc(x + w - tr * 2, y, tr * 2, tr * 2, 270, 90);
        p.AddLine(x + w, y + tr, x + w, y + h - br);
        if (br > 0) p.AddArc(x + w - br * 2, y + h - br * 2, br * 2, br * 2, 0, 90);
        p.AddLine(x + w - br, y + h, x + bl, y + h);
        if (bl > 0) p.AddArc(x, y + h - bl * 2, bl * 2, bl * 2, 90, 90);
        p.AddLine(x, y + h - bl, x, y + tl);
        p.CloseFigure();
        return p;
    }

    static void Fill(Graphics g, Color c, float x, float y, float w, float h, float radius)
    {
        using var path = RoundRect(x, y, w, h, radius, radius, radius, radius);
        using var b = new SolidBrush(c);
        g.FillPath(b, path);
    }

    static void Fill(Graphics g, Color c, float x, float y, float w, float h, float tl, float tr, float br, float bl)
    {
        using var path = RoundRect(x, y, w, h, tl, tr, br, bl);
        using var b = new SolidBrush(c);
        g.FillPath(b, path);
    }

    static void Text(Graphics g, string s, float px, Color color, float x, float y, bool bold = false, string fam = Ui, bool italic = false)
    {
        var style = (bold ? FontStyle.Bold : FontStyle.Regular) | (italic ? FontStyle.Italic : FontStyle.Regular);
        using var f = new Font(fam, px, style, GraphicsUnit.Pixel);
        using var b = new SolidBrush(color);
        using var fmt = new StringFormat(StringFormat.GenericTypographic) { FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.NoClip | StringFormatFlags.MeasureTrailingSpaces };
        g.DrawString(s, f, b, x, y, fmt);
    }

    // 以给定矩形做水平/垂直居中绘制
    static void TextC(Graphics g, string s, float px, Color color, float cx, float cy, float boxW, float boxH, bool bold = false, string fam = Ui)
    {
        var style = bold ? FontStyle.Bold : FontStyle.Regular;
        using var f = new Font(fam, px, style, GraphicsUnit.Pixel);
        using var b = new SolidBrush(color);
        using var fmt = new StringFormat(StringFormat.GenericTypographic) { FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.NoClip };
        using var fmtC = new StringFormat(StringFormat.GenericTypographic) { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.NoClip };
        var sz = g.MeasureString(s, f, 1000, fmt);
        g.DrawString(s, f, b, new RectangleF(cx - boxW / 2, cy - boxH / 2, boxW, boxH), fmtC);
    }

    // 右对齐文字
    static void TextR(Graphics g, string s, float px, Color color, float rightX, float y, bool bold = false, string fam = Ui)
    {
        using var f = new Font(fam, px, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
        using var b = new SolidBrush(color);
        using var fmt = new StringFormat(StringFormat.GenericTypographic) { FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.NoClip | StringFormatFlags.MeasureTrailingSpaces };
        var sz = g.MeasureString(s, f, 1000, fmt);
        g.DrawString(s, f, b, rightX - sz.Width, y, fmt);
    }

    static void TextInk(Graphics g, string s, float px, Color color, float rightX, float y)
    {
        // 同上，但以字符串实际绘制宽度（去尾部空白）右对齐
        using var f = new Font(Ui, px, FontStyle.Regular, GraphicsUnit.Pixel);
        using var b = new SolidBrush(color);
        using var fmt = new StringFormat(StringFormat.GenericTypographic) { FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.NoClip };
        var sz = g.MeasureString(s, f, 1000, fmt);
        g.DrawString(s, f, b, rightX - sz.Width + 1, y, fmt);
    }

    static void Line(Graphics g, Color c, float w, params float[] pts)
    {
        using var p = new Pen(c, w) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        var arr = new PointF[pts.Length / 2];
        for (int i = 0; i < arr.Length; i++) arr[i] = new PointF(pts[i * 2], pts[i * 2 + 1]);
        g.DrawLines(p, arr);
    }

    // ---------- 图标 ----------
    static void PinIcon(Graphics g, float cx, float cy)
    {
        using var b = new SolidBrush(Muted);
        // 顶帽
        using (var r = RoundRect(cx - 4.2f, cy - 6.6f, 8.4f, 2.2f, 1f, 1f, 1f, 1f)) g.FillPath(b, r);
        // 躯干
        var body = new[]
        {
            new PointF(cx - 3.2f, cy - 4.4f), new PointF(cx + 3.2f, cy - 4.4f), new PointF(cx + 3.2f, cy - 1.0f),
            new PointF(cx + 1.4f, cy + 1.2f), new PointF(cx - 1.4f, cy + 1.2f), new PointF(cx - 3.2f, cy - 1.0f)
        };
        g.FillPolygon(b, body);
        using var p = new Pen(Muted, 1.3f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawLine(p, cx, cy + 1.2f, cx, cy + 6.2f);
    }

    static void IconGlyph(Graphics g, string glyph, float px, Color c, float cx, float cy)
    {
        TextC(g, glyph, px, c, cx, cy, 24, 24, false, Icons);
    }

    static void CloseBtn(Graphics g, float cx, float cy)
    {
        using var b = new SolidBrush(Muted);
        g.FillEllipse(b, cx - 8.5f, cy - 8.5f, 17, 17);
        Line(g, Bg, 1.7f, cx - 3.2f, cy - 3.2f, cx + 3.2f, cy + 3.2f);
        Line(g, Bg, 1.7f, cx + 3.2f, cy - 3.2f, cx - 3.2f, cy + 3.2f);
    }

    // 扫描框 + 小闪（近似 pot 的第三个图标）
    static void ScanIcon(Graphics g, float cx, float cy)
    {
        using var p = new Pen(Dim, 1.4f) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
        using var path = RoundRect(cx - 7, cy - 4, 14, 8, 1.6f, 1.6f, 1.6f, 1.6f);
        g.DrawPath(p, path);
        Line(g, Dim, 1.4f, cx - 2.5f, cy, cx + 2.5f, cy);
    }

    // 退格：五边形 + x
    static void BackspaceIcon(Graphics g, float cx, float cy)
    {
        using var p = new Pen(Fg, 1.4f) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
        var pts = new[]
        {
            new PointF(cx - 6.5f, cy), new PointF(cx - 2.8f, cy - 4.6f), new PointF(cx + 6.3f, cy - 4.6f),
            new PointF(cx + 7.6f, cy - 3.2f), new PointF(cx + 7.6f, cy + 3.2f), new PointF(cx + 6.3f, cy + 4.6f), new PointF(cx - 2.8f, cy + 4.6f)
        };
        g.DrawPolygon(p, pts);
        Line(g, Fg, 1.4f, cx - 1.6f, cy - 1.8f, cx + 2.2f, cy + 1.8f);
        Line(g, Fg, 1.4f, cx + 2.2f, cy - 1.8f, cx - 1.6f, cy + 1.8f);
    }

    static void SwapIcon(Graphics g, float cx, float cy)
    {
        // ⇄ 样式：上箭头向右、下箭头向左
        Line(g, Fg, 1.5f, cx - 7, cy - 2.6f, cx + 7, cy - 2.6f);
        Line(g, Fg, 1.5f, cx + 4, cy - 5.4f, cx + 7, cy - 2.6f);
        Line(g, Fg, 1.5f, cx + 4, cy + 0.2f, cx + 7, cy - 2.6f);
        Line(g, Fg, 1.5f, cx + 7, cy + 2.6f, cx - 7, cy + 2.6f);
        Line(g, Fg, 1.5f, cx - 4, cy - 0.2f, cx - 7, cy + 2.6f);
        Line(g, Fg, 1.5f, cx - 4, cy + 5.4f, cx - 7, cy + 2.6f);
    }

    static void DoubleChevron(Graphics g, float cx, float cy)
    {
        Line(g, Fg, 1.4f, cx - 4.2f, cy - 4.6f, cx, cy - 1.2f, cx + 4.2f, cy - 4.6f);
        Line(g, Fg, 1.4f, cx - 4.2f, cy + 1.2f, cx, cy + 4.6f, cx + 4.2f, cy + 1.2f);
    }

    static void ServiceIcon(Graphics g, int index, float cx, float cy)
    {
        if (index == 0)
        {
            using var p = new Pen(Green, 1.7f) { LineJoin = LineJoin.Round };
            var s1 = g.Save();
            g.TranslateTransform(cx, cy);
            g.RotateTransform(45);
            using (var r = RoundRect(-6.5f, -6.5f, 13, 13, 4.5f, 4.5f, 4.5f, 4.5f)) g.DrawPath(p, r);
            g.Restore(s1);
            var s2 = g.Save();
            g.TranslateTransform(cx, cy);
            g.RotateTransform(-45);
            using (var r = RoundRect(-6.5f, -6.5f, 13, 13, 4.5f, 4.5f, 4.5f, 4.5f)) g.DrawPath(p, r);
            g.Restore(s2);
        }
        else if (index == 1)
        {
            TextC(g, "G", 17, GoogleBlue, cx, cy, 20, 20, true, Latin);
        }
        else
        {
            Fill(g, Blue, cx - 9, cy - 9, 18, 18, 4);
            TextC(g, "A", 10.5f, Color.White, cx, cy, 18, 18, true, Latin);
        }
    }

    static void PluginSquare(Graphics g, float x, float cy, string mark, Color fill)
    {
        Fill(g, fill, x, cy - 9, 18, 18, 4);
        TextC(g, mark, 10, Color.White, x + 9, cy, 18, 18, false, Ui);
    }

    // ---------- 面板 ----------
    static void Draw(Graphics g)
    {
        // 窗口底
        Fill(g, Bg, 0, 0, 350, 542, 10);

        // 顶栏（高 35）
        PinIcon(g, 24, 16.5f);
        CloseBtn(g, 330, 17);

        // 源文本卡
        Fill(g, C1, 8, 35, 334, 104, 10);
        Text(g, "Hello World", 18, Fg, 20, 47.5f, false, Latin);

        // 源卡底栏
        float cy = 114.5f;
        IconGlyph(g, "\uE767", 16, Fg, 27, cy);
        IconGlyph(g, "\uE8C8", 16, Fg, 58, cy);
        ScanIcon(g, 89, cy);
        BackspaceIcon(g, 120, cy);
        // 语言胶囊
        float px = 139, py = 102, pw = 60, ph = 25;
        using (var path = RoundRect(px, py, pw, ph, 12.5f, 12.5f, 12.5f, 12.5f))
        using (var pen = new Pen(PillBorder, 1f))
            g.DrawPath(pen, path);
        using (var b = new SolidBrush(Purple)) g.FillEllipse(b, px + 9, cy - 3, 6, 6);
        TextC(g, "英语", 14.5f, Fg, px + 41, cy - 0.3f, 44, 25);
        // 翻译按钮
        Fill(g, Primary, 262, 102.5f, 76, 32, 8);
        TextC(g, "文", 9.5f, PrimaryFg, 283.5f, 113.2f, 12, 12, true, Ui);
        TextC(g, "A", 12, PrimaryFg, 291.5f, 120.5f, 12, 14, true, Latin);
        TextC(g, "翻译", 14, PrimaryFg, 315, 118.5f, 40, 20, true, Ui);

        // 语言栏
        Fill(g, C2, 8, 148, 334, 35, 10);
        TextC(g, "自动检测", 16, Fg, 48, 165.5f, 64, 22);
        SwapIcon(g, 175, 165.5f);
        TextInk(g, "简体中文", 16, Fg, 330, 155.8f);

        // 三张结果卡
        string[] names = { "OpenAI", "谷歌翻译", "火山翻译" };
        string[] bodies = { "你好，世界", "你好世界", "你好世界" };
        for (int i = 0; i < 3; i++)
        {
            float y0 = 192 + i * 118;
            // 头
            Fill(g, C2, 8, y0, 334, 30, 10, 10, 0, 0);
            ServiceIcon(g, i, 26, y0 + 15);
            bool latinName = i == 0;
            Text(g, names[i], 14, Fg, 40, y0 + 8.2f, false, latinName ? Latin : Ui);
            DoubleChevron(g, 330, y0 + 15);
            // 体
            Fill(g, C1, 8, y0 + 30, 334, 78, 0, 0, 10, 10);
            Text(g, bodies[i], 16, Fg, 20, y0 + 45f, false, Ui);
            // 底栏图标
            float fy = y0 + 30 + 62;
            IconGlyph(g, "\uE767", 16, Fg, 27, fy);
            IconGlyph(g, "\uE8C8", 16, Fg, 56, fy);
            TextC(g, "\u2726", 11, Fg, 84, fy, 20, 20, false, Sym);
            PluginSquare(g, 95, fy, "A", Blue);
            PluginSquare(g, 121, fy, "译", Red);
            PluginSquare(g, 147, fy, "\u2726", C("#2E9E5B"));
        }
    }
}
