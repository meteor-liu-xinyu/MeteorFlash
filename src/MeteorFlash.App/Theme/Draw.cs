using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace MeteorFlash.App.Theme;

/// <summary>pot 风格的自绘基础图元（圆角、文字、图标），供面板/工具条/设置窗复用。</summary>
public static class Draw
{
    public const string UiFont = "Microsoft YaHei UI";
    public const string LatinFont = "Segoe UI";
    public const string IconFont = "Segoe MDL2 Assets";

    private static readonly Dictionary<(string, float, bool, bool), Font> FontCache = new();

    public static Font GetFont(string family, float px, bool bold = false, bool italic = false)
    {
        var key = (family, px, bold, italic);
        if (FontCache.TryGetValue(key, out var f)) return f;
        var style = (bold ? FontStyle.Bold : FontStyle.Regular) | (italic ? FontStyle.Italic : FontStyle.Regular);
        f = new Font(family, px, style, GraphicsUnit.Pixel);
        FontCache[key] = f;
        return f;
    }

    public static GraphicsPath RoundRect(float x, float y, float w, float h, float tl, float tr, float br, float bl)
    {
        var p = new GraphicsPath();
        float max = Math.Min(w, h) / 2f;
        tl = Math.Min(Math.Max(0, tl), max);
        tr = Math.Min(Math.Max(0, tr), max);
        br = Math.Min(Math.Max(0, br), max);
        bl = Math.Min(Math.Max(0, bl), max);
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

    public static GraphicsPath RoundRect(float x, float y, float w, float h, float r) =>
        RoundRect(x, y, w, h, r, r, r, r);

    public static void Fill(Graphics g, Color c, float x, float y, float w, float h, float r)
    {
        if (w <= 0 || h <= 0) return;
        using var path = RoundRect(x, y, w, h, r);
        using var b = new SolidBrush(c);
        g.FillPath(b, path);
    }

    public static void Fill(Graphics g, Color c, float x, float y, float w, float h, float tl, float tr, float br, float bl)
    {
        if (w <= 0 || h <= 0) return;
        using var path = RoundRect(x, y, w, h, tl, tr, br, bl);
        using var b = new SolidBrush(c);
        g.FillPath(b, path);
    }

    public static void Outline(Graphics g, Color c, float x, float y, float w, float h, float r, float width = 1f)
    {
        using var path = RoundRect(x, y, w, h, r);
        using var pen = new Pen(c, width);
        g.DrawPath(pen, path);
    }

    private static StringFormat Fmt(bool wrap = false, StringAlignment align = StringAlignment.Near)
    {
        var f = new StringFormat(StringFormat.GenericTypographic)
        {
            Alignment = align,
            LineAlignment = StringAlignment.Center,
            Trimming = StringTrimming.EllipsisCharacter,
        };
        if (!wrap) f.FormatFlags |= StringFormatFlags.NoWrap | StringFormatFlags.NoClip;
        else f.FormatFlags |= StringFormatFlags.LineLimit;
        return f;
    }

    /// <summary>
    /// 文字绘制上下文：去掉调用方的 DPI 缩放矩阵，按物理像素字号把文字转成字形轮廓（未网格拟合）再填充。
    /// 这样既避免 GDI+ 在 ScaleTransform 下先按逻辑字号光栅化再放大造成的发虚，也避开了 GridFit 提示
    /// 对个别字形（如微软雅黑的「文」）做非线性拉伸导致个别字明显变大、上移的问题。
    /// </summary>
    private sealed class TextScope : IDisposable
    {
        private readonly Graphics _g;
        private readonly GraphicsState _state;

        public float Scale { get; }

        public TextScope(Graphics g)
        {
            _g = g;
            var m = g.Transform;
            float sx = m.Elements[0], sy = m.Elements[3];
            bool uniform = Math.Abs(m.Elements[1]) < 1e-4f && Math.Abs(m.Elements[2]) < 1e-4f &&
                           Math.Abs(sx - sy) < 1e-4f && sx > 0.05f;
            Scale = uniform ? sx : 1f;
            _state = g.Save();
            if (uniform && Math.Abs(sx - 1f) > 1e-4f)
            {
                Region? devClip = null;
                bool clipped = !g.Clip.IsInfinite(g);
                if (clipped)
                {
                    devClip = g.Clip.Clone();
                    devClip.Transform(m);
                }
                g.ResetTransform();
                if (devClip != null)
                {
                    g.SetClip(devClip, CombineMode.Replace);
                    devClip.Dispose();
                }
            }
            g.SmoothingMode = SmoothingMode.AntiAlias;
        }

        public void Dispose() => _g.Restore(_state);
    }

    // 字形轮廓缓存：键为（文本、字体族、物理字号、粗体、斜体）。文本不变时重复绘制直接复用路径。
    private static readonly Dictionary<(string Text, string Fam, float Px, bool Bold, bool Italic), GraphicsPath> PathCache = new();
    private static readonly object PathLock = new();

    private static GraphicsPath GetPath(string text, string fam, float px, bool bold, bool italic)
    {
        var key = (text, fam, px, bold, italic);
        lock (PathLock)
        {
            if (PathCache.TryGetValue(key, out var hit)) return hit;
            if (PathCache.Count > 1500)
            {
                foreach (var v in PathCache.Values) v.Dispose();
                PathCache.Clear();
            }
            var style = (bold ? FontStyle.Bold : FontStyle.Regular) | (italic ? FontStyle.Italic : FontStyle.Regular);
            var path = new GraphicsPath();
            using var ff = new FontFamily(fam);
            path.AddString(text, ff, (int)style, px, PointF.Empty, StringFormat.GenericTypographic);
            PathCache[key] = path;
            return path;
        }
    }

    private static void FillText(Graphics g, string s, string fam, float px, bool bold, bool italic, Color color, float x, float y)
    {
        if (string.IsNullOrEmpty(s)) return;
        var path = GetPath(s, fam, px, bold, italic);
        using var b = new SolidBrush(color);
        var st = g.Save();
        g.TranslateTransform(x, y);
        g.FillPath(b, path);
        g.Restore(st);
    }

    public static void Text(Graphics g, string s, float px, Color color, float x, float y, bool bold = false, string fam = UiFont, bool italic = false)
    {
        if (string.IsNullOrEmpty(s)) return;
        using var scope = new TextScope(g);
        float sc = scope.Scale;
        FillText(g, s, fam, px * sc, bold, italic, color, x * sc, y * sc);
    }

    public static void TextC(Graphics g, string s, float px, Color color, float cx, float cy, float boxW, float boxH, bool bold = false, string fam = UiFont)
    {
        if (string.IsNullOrEmpty(s)) return;
        using var scope = new TextScope(g);
        float sc = scope.Scale;
        var f = GetFont(fam, px * sc, bold);
        using var fmt = new StringFormat(StringFormat.GenericTypographic)
        {
            FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.NoClip,
        };
        var sz = g.MeasureString(s, f, 4000, fmt);
        float rx = (cx - boxW / 2) * sc, ry = (cy - boxH / 2) * sc;
        FillText(g, s, fam, px * sc, bold, false, color,
            rx + (boxW * sc - sz.Width) / 2f, ry + (boxH * sc - sz.Height) / 2f);
    }

    public static void TextR(Graphics g, string s, float px, Color color, float rightX, float y, bool bold = false, string fam = UiFont)
    {
        if (string.IsNullOrEmpty(s)) return;
        using var scope = new TextScope(g);
        float sc = scope.Scale;
        var f = GetFont(fam, px * sc, bold);
        using var fmt = new StringFormat(StringFormat.GenericTypographic)
        {
            FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.NoClip,
        };
        var sz = g.MeasureString(s, f, 2000, fmt);
        FillText(g, s, fam, px * sc, bold, false, color, rightX * sc - sz.Width, y * sc);
    }

    public static SizeF Measure(Graphics g, string s, float px, bool bold = false, string fam = UiFont)
    {
        using var scope = new TextScope(g);
        float sc = scope.Scale;
        var f = GetFont(fam, px * sc, bold);
        using var fmt = new StringFormat(StringFormat.GenericTypographic);
        var sz = g.MeasureString(s, f, 4000, fmt);
        return new SizeF(sz.Width / sc, sz.Height / sc);
    }

    /// <summary>按最大宽度换行绘制，返回实际占用高度（逻辑像素）。</summary>
    public static float TextWrap(Graphics g, string s, float px, Color color, float x, float y, float maxWidth, float lineHeight, bool bold = false, string fam = UiFont, int maxLines = 0)
    {
        if (string.IsNullOrEmpty(s)) return 0;
        using var scope = new TextScope(g);
        float sc = scope.Scale;
        var f = GetFont(fam, px * sc, bold);
        var lines = 0;
        var totalH = 0f;
        foreach (var para in s.Replace("\r\n", "\n").Split('\n'))
        {
            var words = WrapPara(g, para, f, maxWidth * sc);
            foreach (var line in words)
            {
                lines++;
                if (maxLines > 0 && lines > maxLines) return (lines - 1) * lineHeight;
                FillText(g, line, fam, px * sc, bold, false, color, x * sc, (y + (lines - 1) * lineHeight) * sc);
                totalH = lines * lineHeight;
            }
            if (words.Count == 0)
            {
                lines++;
                if (maxLines > 0 && lines > maxLines) return (lines - 1) * lineHeight;
                totalH = lines * lineHeight;
            }
        }
        return totalH;
    }

    public static List<string> WrapLines(Graphics g, string? s, float px, float maxWidth, bool bold = false, string fam = UiFont)
    {
        var res = new List<string>();
        if (string.IsNullOrEmpty(s)) return res;
        using var scope = new TextScope(g);
        float sc = scope.Scale;
        var f = GetFont(fam, px * sc, bold);
        foreach (var para in s.Replace("\r\n", "\n").Split('\n'))
            res.AddRange(WrapPara(g, para, f, maxWidth * sc));
        if (res.Count == 0) res.Add("");
        return res;
    }

    private static List<string> WrapPara(Graphics g, string para, Font f, float maxWidth)
    {
        var res = new List<string>();
        if (para.Length == 0) return res;
        // GenericTypographic 默认会裁掉空格宽度，逐字测量时需显式 MeasureTrailingSpaces，否则含空格的行会超出 maxWidth
        using var mfmt = new StringFormat(StringFormat.GenericTypographic)
        {
            FormatFlags = StringFormatFlags.MeasureTrailingSpaces | StringFormatFlags.NoClip,
        };
        var cur = new System.Text.StringBuilder();
        var curW = 0f;
        foreach (var ch in para)
        {
            var w = g.MeasureString(ch.ToString(), f, 1000, mfmt).Width;
            if (curW + w > maxWidth && cur.Length > 0)
            {
                // 英文尽量在单词边界断行
                var s = cur.ToString();
                int cut = s.Length;
                if (char.IsLetterOrDigit(ch) && char.IsLetterOrDigit(s[^1]))
                {
                    var idx = s.LastIndexOfAny(new[] { ' ', '\t', ',', '.', ';', ':', ')', ']' });
                    if (idx > 0 && idx > s.Length / 2) cut = idx + 1;
                }
                res.Add(s[..cut].TrimEnd());
                var rest = s[cut..] + ch;
                cur.Clear();
                cur.Append(rest);
                curW = g.MeasureString(rest, f, 1000, mfmt).Width;
            }
            else
            {
                cur.Append(ch);
                curW += w;
            }
        }
        if (cur.Length > 0) res.Add(cur.ToString());
        return res;
    }

    public static void Line(Graphics g, Color c, float w, params float[] pts)
    {
        using var p = new Pen(c, w) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        var arr = new PointF[pts.Length / 2];
        for (int i = 0; i < arr.Length; i++) arr[i] = new PointF(pts[i * 2], pts[i * 2 + 1]);
        g.DrawLines(p, arr);
    }

    public static void SetupGraphics(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.CompositingQuality = CompositingQuality.HighQuality;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
    }

    // ---------------- 图标 ----------------

    public static void PinIcon(Graphics g, Color muted, float cx, float cy, bool pinned = false)
    {
        var c = pinned ? Color.FromArgb(255, 73, 206, 233) : muted;
        using var b = new SolidBrush(c);
        using (var r = RoundRect(cx - 4.2f, cy - 6.6f, 8.4f, 2.2f, 1f)) g.FillPath(b, r);
        var body = new[]
        {
            new PointF(cx - 3.2f, cy - 4.4f), new PointF(cx + 3.2f, cy - 4.4f), new PointF(cx + 3.2f, cy - 1.0f),
            new PointF(cx + 1.4f, cy + 1.2f), new PointF(cx - 1.4f, cy + 1.2f), new PointF(cx - 3.2f, cy - 1.0f),
        };
        g.FillPolygon(b, body);
        using var p = new Pen(c, 1.3f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawLine(p, cx, cy + 1.2f, cx, cy + 6.2f);
    }

    public static void CloseBtn(Graphics g, Color bg, Color muted, float cx, float cy, bool hover = false)
    {
        using var b = new SolidBrush(hover ? Color.FromArgb(230, 90, 90) : muted);
        g.FillEllipse(b, cx - 8.5f, cy - 8.5f, 17, 17);
        Line(g, bg, 1.7f, cx - 3.2f, cy - 3.2f, cx + 3.2f, cy + 3.2f);
        Line(g, bg, 1.7f, cx + 3.2f, cy - 3.2f, cx - 3.2f, cy + 3.2f);
    }

    public static void CopyIcon(Graphics g, Color c, float cx, float cy)
    {
        using var p = new Pen(c, 1.4f) { LineJoin = LineJoin.Round };
        using (var back = RoundRect(cx - 5.2f, cy - 6.8f, 8.2f, 9.2f, 1.8f)) g.DrawPath(p, back);
        using var fg = RoundRect(cx - 2.0f, cy - 2.8f, 8.2f, 9.2f, 1.8f);
        using var bg = new SolidBrush(Color.FromArgb(255, 40, 40, 40));
        // 仅描边，不填充，避免盖住背景异色
        g.DrawPath(p, fg);
    }

    /// <summary>移除换行：回折箭头（↵）加合并横线。</summary>
    public static void RemoveNewlineIcon(Graphics g, Color c, float cx, float cy)
    {
        // 回折箭头：右侧竖线向下，横向折回左，箭头指向左
        Line(g, c, 1.5f, cx + 5.0f, cy - 5.4f, cx + 5.0f, cy + 1.4f, cx - 4.4f, cy + 1.4f);
        Line(g, c, 1.5f, cx - 2.2f, cy - 0.8f, cx - 4.6f, cy + 1.4f, cx - 2.2f, cy + 3.6f);
        // 底部合并后的行
        Line(g, c, 1.5f, cx - 4.8f, cy + 5.4f, cx + 5.0f, cy + 5.4f);
    }

    public static void SwapIcon(Graphics g, Color c, float cx, float cy)
    {
        Line(g, c, 1.5f, cx - 7, cy - 2.6f, cx + 7, cy - 2.6f);
        Line(g, c, 1.5f, cx + 4, cy - 5.4f, cx + 7, cy - 2.6f);
        Line(g, c, 1.5f, cx + 4, cy + 0.2f, cx + 7, cy - 2.6f);
        Line(g, c, 1.5f, cx + 7, cy + 2.6f, cx - 7, cy + 2.6f);
        Line(g, c, 1.5f, cx - 4, cy - 0.2f, cx - 7, cy + 2.6f);
        Line(g, c, 1.5f, cx - 4, cy + 5.4f, cx - 7, cy + 2.6f);
    }

    public static void DoubleChevron(Graphics g, Color c, float cx, float cy, bool collapsed = false)
    {
        if (!collapsed)
        {
            Line(g, c, 1.4f, cx - 4.2f, cy - 4.6f, cx, cy - 1.2f, cx + 4.2f, cy - 4.6f);
            Line(g, c, 1.4f, cx - 4.2f, cy + 1.2f, cx, cy + 4.6f, cx + 4.2f, cy + 1.2f);
        }
        else
        {
            Line(g, c, 1.4f, cx - 4.2f, cy - 1.2f, cx, cy - 4.6f, cx + 4.2f, cy - 1.2f);
            Line(g, c, 1.4f, cx - 4.2f, cy + 4.6f, cx, cy + 1.2f, cx + 4.2f, cy + 4.6f);
        }
    }

    public static void RetryIcon(Graphics g, Color c, float cx, float cy)
    {
        using var p = new Pen(c, 1.4f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        using var path = new GraphicsPath();
        path.AddArc(cx - 5.2f, cy - 5.2f, 10.4f, 10.4f, 40, 280);
        g.DrawPath(p, path);
        Line(g, c, 1.4f, cx + 3.0f, cy - 6.6f, cx + 4.8f, cy - 3.4f, cx + 1.4f, cy - 2.6f);
    }

    public static void ServiceBadge(Graphics g, string name, float cx, float cy, float size = 18)
    {
        var (fill, mark) = BadgeFor(name);
        var x = cx - size / 2;
        var y = cy - size / 2;
        Fill(g, fill, x, y, size, size, 4);
        TextC(g, mark, size * 0.56f, Color.White, cx, cy, size, size, true, mark.Length == 1 && mark[0] < 0x250 ? LatinFont : UiFont);
    }

    private static (Color Fill, string Mark) BadgeFor(string name)
    {
        return name switch
        {
            "火山翻译" => (Color.FromArgb(0x2E, 0x6B, 0xFF), "火"),
            "腾讯翻译君" => (Color.FromArgb(0x1A, 0xAD, 0xE9), "腾"),
            "彩云小译" => (Color.FromArgb(0x2E, 0x9E, 0x5B), "彩"),
            "Papago" => (Color.FromArgb(0x03, 0xC7, 0x5A), "P"),
            "OpenAI 兼容" => (Color.FromArgb(0x10, 0xA3, 0x7F), "AI"),
            "离线翻译" => (Color.FromArgb(0x6B, 0x6B, 0xF0), "离"),
            _ => (Color.FromArgb(0x8A, 0x8A, 0x8A), string.IsNullOrEmpty(name) ? "?" : name[..1]),
        };
    }

    public static void LangDot(Graphics g, string lang, float cx, float cy)
    {
        Color c = lang switch
        {
            "zh_cn" or "zh_tw" => Color.FromArgb(0xA6, 0x6B, 0xFF),
            "en" => Color.FromArgb(0x42, 0x85, 0xF4),
            "ja" => Color.FromArgb(0xE0, 0x4F, 0x5F),
            "ko" => Color.FromArgb(0x2E, 0x9E, 0x5B),
            "fr" => Color.FromArgb(0x2E, 0x6B, 0xFF),
            "de" => Color.FromArgb(0xC9, 0x8A, 0x1E),
            "es" => Color.FromArgb(0xE0, 0x8A, 0x2E),
            "ru" => Color.FromArgb(0x5B, 0x8D, 0xEF),
            _ => Color.FromArgb(0x9A, 0x9A, 0x9A),
        };
        using var b = new SolidBrush(c);
        g.FillEllipse(b, cx - 3, cy - 3, 6, 6);
    }

    public static void Spinner(Graphics g, Color c, float cx, float cy, float phase)
    {
        using var p = new Pen(c, 1.6f) { StartCap = LineCap.Round };
        using var path = new GraphicsPath();
        path.AddArc(cx - 5, cy - 5, 10, 10, phase, 250);
        g.DrawPath(p, path);
    }
}
