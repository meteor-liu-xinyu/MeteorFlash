using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

// pot-meteor / 方案对比原型：WPF 复刻 pot 翻译面板（深色主题）
// 只做静态渲染，用于和 pot 原版截图、WinForms 自绘版做观感对比
static class Program
{
    const string UiFont = "Segoe UI, Microsoft YaHei UI";
    const string IconFont = "Segoe MDL2 Assets";
    const string SymFont = "Segoe UI Symbol";

    static SolidColorBrush B(string hex) => (SolidColorBrush)new BrushConverter().ConvertFromString(hex);
    static readonly SolidColorBrush Bg = B("#202020"), Fg = B("#E7E7E7"), C1 = B("#282828"), C2 = B("#303030"),
        Muted = B("#686868"), Dim = B("#A7A7A7"), Primary = B("#49CEE9"), PrimaryFg = B("#181818"),
        PillBorder = B("#4A4A4A"), Green = B("#1FB141"), Blue = B("#2E6BFF"), GoogleBlue = B("#4285F4"),
        Red = B("#D93025"), Purple = B("#A66BFF");

    [STAThread]
    static void Main(string[] args)
    {
        string outPath = args.Length > 0 ? args[0] : "wpf-dark.png";
        double scale = args.Length > 1 ? double.Parse(args[1]) : 2.0;

        var root = Build();
        root.Measure(new Size(350, 542));
        root.Arrange(new Rect(0, 0, 350, 542));
        root.UpdateLayout();

        int w = (int)Math.Round(350 * scale), h = (int)Math.Round(542 * scale);
        var rtb = new RenderTargetBitmap(w, h, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        rtb.Render(root);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(rtb));
        using (var fs = System.IO.File.Create(outPath)) enc.Save(fs);
        Console.WriteLine($"wpf rendered -> {outPath} ({w}x{h})");
    }

    static TextBlock Txt(string s, double size, Brush fg, bool bold = false, string family = UiFont)
    {
        return new TextBlock
        {
            Text = s,
            FontSize = size,
            Foreground = fg,
            FontFamily = new FontFamily(family),
            FontWeight = bold ? FontWeights.Bold : FontWeights.Normal,
            VerticalAlignment = VerticalAlignment.Center,
        };
    }

    static FrameworkElement Cell(FrameworkElement child, double w, double h, Thickness? margin = null)
    {
        var g = new Grid { Width = w, Height = h };
        if (margin != null) g.Margin = margin.Value;
        child.HorizontalAlignment = HorizontalAlignment.Center;
        child.VerticalAlignment = VerticalAlignment.Center;
        g.Children.Add(child);
        return g;
    }

    static FrameworkElement Glyph(string glyph, double size, Brush fg, double box = 28, Thickness? margin = null)
        => Cell(Txt(glyph, size, fg, false, IconFont), box, box, margin);

    // 手绘线性图标（与 pot 的 react-icons 线性图标对应）
    static FrameworkElement PathIcon(string data, Brush stroke, double thick = 1.5, double w = 18, double h = 18, Thickness? margin = null)
    {
        var p = new Path
        {
            Data = Geometry.Parse(data),
            Stroke = stroke,
            StrokeThickness = thick,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            SnapsToDevicePixels = false,
        };
        return Cell(p, w, h, margin);
    }

    static FrameworkElement PinIcon()
    {
        var canvas = new Canvas { Width = 18, Height = 18 };
        canvas.Children.Add(new Path
        {
            Fill = Muted,
            Data = Geometry.Parse("M 5.2,3.4 H 12.8 A 0.9,0.9 0 0 1 12.8,5.2 H 12.2 V 8.4 L 10.6,10.2 V 10.6 H 7.4 V 10.2 L 5.8,8.4 V 5.2 H 5.2 A 0.9,0.9 0 0 1 5.2,3.4 Z"),
        });
        canvas.Children.Add(new Path
        {
            Stroke = Muted, StrokeThickness = 1.3,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
            Data = Geometry.Parse("M 9,10.6 V 15.6"),
        });
        return canvas;
    }

    static FrameworkElement CloseBtn()
    {
        var g = new Grid { Width = 18, Height = 18 };
        g.Children.Add(new Ellipse { Fill = Muted, Width = 17, Height = 17 });
        g.Children.Add(new Path
        {
            Stroke = Bg, StrokeThickness = 1.7,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
            Data = Geometry.Parse("M 5.8,5.8 L 12.2,12.2 M 12.2,5.8 L 5.8,12.2"),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        });
        return g;
    }

    static FrameworkElement SourceCard()
    {
        var card = new Border { Height = 104, Background = C1, CornerRadius = new CornerRadius(10) };
        var g = new Grid();
        g.RowDefinitions.Add(new RowDefinition());
        g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(36) });

        var src = Txt("Hello World", 18, Fg);
        src.HorizontalAlignment = HorizontalAlignment.Left;
        src.Margin = new Thickness(12, 11, 12, 0);
        src.VerticalAlignment = VerticalAlignment.Top;
        g.Children.Add(src);

        // 底栏：4 个图标 + 语言胶囊 + 翻译按钮
        var footer = new Grid { Margin = new Thickness(12, 0, 12, 3) };
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        footer.ColumnDefinitions.Add(new ColumnDefinition());
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetRow(footer, 1);

        var left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        left.Children.Add(Glyph("\uE767", 16, Fg));                       // 朗读
        left.Children.Add(Glyph("\uE8C8", 16, Fg));                       // 复制
        // 划词/取词（扫描框 + 小闪）
        left.Children.Add(PathIcon("M 2.5,5.5 H 12.5 A 1.5,1.5 0 0 1 14,7 V 11 A 1.5,1.5 0 0 1 12.5,12.5 H 2.5 A 1.5,1.5 0 0 1 1,11 V 7 A 1.5,1.5 0 0 1 2.5,5.5 Z M 5,9 H 9", Dim, 1.4));
        // 退格（五边形 + x）
        left.Children.Add(PathIcon("M 5.2,3.2 L 14.5,3.2 A 1.3,1.3 0 0 1 15.8,4.5 V 11.5 A 1.3,1.3 0 0 1 14.5,12.8 L 5.2,12.8 L 1.4,8 Z M 6.2,6 L 10.6,10.4 M 10.6,6 L 6.2,10.4", Fg, 1.4));

        // 语言胶囊
        var pill = new Border
        {
            Height = 25, CornerRadius = new CornerRadius(12.5), BorderBrush = PillBorder, BorderThickness = new Thickness(1),
            Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Background = Brushes.Transparent,
        };
        var pillRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        pillRow.Children.Add(new Ellipse { Width = 6, Height = 6, Fill = Purple, Margin = new Thickness(9, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center });
        pillRow.Children.Add(new TextBlock { Text = "英语", FontSize = 14.5, Foreground = Fg, FontFamily = new FontFamily(UiFont), Margin = new Thickness(0, 0, 9, 0), VerticalAlignment = VerticalAlignment.Center });
        pill.Child = pillRow;
        left.Children.Add(pill);
        footer.Children.Add(left);

        // 翻译按钮
        var btn = new Border { Width = 76, Height = 32, CornerRadius = new CornerRadius(8), Background = Primary, VerticalAlignment = VerticalAlignment.Center };
        var bRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var icon = new Grid { Width = 17, Height = 16, Margin = new Thickness(0, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center };
        var wen = new TextBlock { Text = "文", FontSize = 9.5, FontWeight = FontWeights.Bold, Foreground = PrimaryFg, FontFamily = new FontFamily(UiFont), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 0, 0, 0) };
        var a = new TextBlock { Text = "A", FontSize = 12, FontWeight = FontWeights.Bold, Foreground = PrimaryFg, FontFamily = new FontFamily("Segoe UI"), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 0) };
        icon.Children.Add(wen); icon.Children.Add(a);
        bRow.Children.Add(icon);
        bRow.Children.Add(new TextBlock { Text = "翻译", FontSize = 14, FontWeight = FontWeights.Bold, Foreground = PrimaryFg, FontFamily = new FontFamily(UiFont), VerticalAlignment = VerticalAlignment.Center });
        btn.Child = bRow;
        Grid.SetColumn(btn, 2);
        footer.Children.Add(btn);

        g.Children.Add(footer);
        card.Child = g;
        return card;
    }

    static FrameworkElement LanguageBar()
    {
        var bar = new Border { Height = 35, Background = C2, CornerRadius = new CornerRadius(10), Margin = new Thickness(0, 9, 0, 0) };
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition());
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition());

        var l = Txt("自动检测", 16, Fg);
        l.HorizontalAlignment = HorizontalAlignment.Left; l.Margin = new Thickness(12, 0, 0, 0);
        g.Children.Add(l);

        var swap = Txt("\u21C4", 17, Fg, false, SymFont);
        swap.HorizontalAlignment = HorizontalAlignment.Center;
        Grid.SetColumn(swap, 1);
        g.Children.Add(swap);

        var r = Txt("简体中文", 16, Fg);
        r.HorizontalAlignment = HorizontalAlignment.Right; r.Margin = new Thickness(0, 0, 12, 0);
        Grid.SetColumn(r, 2);
        g.Children.Add(r);

        bar.Child = g;
        return bar;
    }

    static FrameworkElement ServiceIcon(int index, double size = 20)
    {
        if (index == 0)
        {
            // OpenAI：绿色双环结（近似）
            var g = new Grid { Width = size, Height = size };
            g.Children.Add(new Border { Width = 13, Height = 13, CornerRadius = new CornerRadius(4.5), BorderBrush = Green, BorderThickness = new Thickness(1.7), RenderTransform = new RotateTransform(45), RenderTransformOrigin = new Point(0.5, 0.5) });
            g.Children.Add(new Border { Width = 13, Height = 13, CornerRadius = new CornerRadius(4.5), BorderBrush = Green, BorderThickness = new Thickness(1.7), RenderTransform = new RotateTransform(-45), RenderTransformOrigin = new Point(0.5, 0.5) });
            return g;
        }
        if (index == 1)
        {
            var t = Txt("G", 17, GoogleBlue, true, "Segoe UI");
            return Cell(t, size, size);
        }
        var box = new Border { Width = 18, Height = 18, CornerRadius = new CornerRadius(4), Background = Blue };
        box.Child = Txt("A", 10.5, Brushes.White, true, "Segoe UI");
        box.Child.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        box.Child.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        return box;
    }

    static FrameworkElement PluginSquare(string mark, Brush fill)
    {
        var box = new Border { Width = 18, Height = 18, CornerRadius = new CornerRadius(4), Background = fill, Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center };
        var t = new TextBlock { Text = mark, FontSize = 10, Foreground = Brushes.White, FontFamily = new FontFamily(UiFont), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        box.Child = t;
        return box;
    }

    static FrameworkElement TargetCard(int index, string name, string body)
    {
        var wrap = new Border { Height = 108, CornerRadius = new CornerRadius(10), Background = C1 };
        var g = new Grid();
        g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(30) });
        g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(78) });

        // header
        var head = new Border { Background = C2, CornerRadius = new CornerRadius(10, 10, 0, 0) };
        var hg = new Grid();
        hg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        hg.ColumnDefinitions.Add(new ColumnDefinition());
        hg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var ico = ServiceIcon(index);
        ico.Margin = new Thickness(12, 0, 0, 0);
        ico.VerticalAlignment = VerticalAlignment.Center;
        hg.Children.Add(ico);
        var nm = Txt(name, 14, Fg);
        nm.Margin = new Thickness(7, 0, 0, 0);
        Grid.SetColumn(nm, 1);
        hg.Children.Add(nm);
        // 折叠用的双箭头
        var chev = PathIcon("M 2.8,2.8 L 7,6.4 L 11.2,2.8 M 2.8,15.2 L 7,11.6 L 11.2,15.2", Fg, 1.4, 14, 18, new Thickness(0, 0, 12, 0));
        chev.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(chev, 2);
        hg.Children.Add(chev);
        head.Child = hg;
        g.Children.Add(head);

        // body
        var bg = new Grid { Margin = new Thickness(12, 0, 12, 4) };
        bg.RowDefinitions.Add(new RowDefinition());
        bg.RowDefinitions.Add(new RowDefinition { Height = new GridLength(26) });
        var txt = Txt(body, 16, Fg);
        txt.VerticalAlignment = VerticalAlignment.Top;
        txt.Margin = new Thickness(0, 14, 0, 0);
        txt.HorizontalAlignment = HorizontalAlignment.Left;
        bg.Children.Add(txt);

        var foot = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Bottom };
        foot.Children.Add(Glyph("\uE767", 16, Fg, 26));
        foot.Children.Add(Glyph("\uE8C8", 16, Fg, 26));
        foot.Children.Add(Cell(Txt("\u2726", 11, Fg, false, SymFont), 26, 26));
        foot.Children.Add(PluginSquare("A", Blue));
        foot.Children.Add(PluginSquare("译", Red));
        foot.Children.Add(PluginSquare("\u2726", B("#2E9E5B")));
        Grid.SetRow(foot, 1);
        bg.Children.Add(foot);

        Grid.SetRow(bg, 1);
        g.Children.Add(bg);
        wrap.Child = g;
        return wrap;
    }

    static FrameworkElement Build()
    {
        var root = new Border { Width = 350, Height = 542, Background = Bg, CornerRadius = new CornerRadius(10) };
        var g = new Grid();
        g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(35) });
        g.RowDefinitions.Add(new RowDefinition());

        var top = new Canvas();
        var pin = PinIcon();
        Canvas.SetLeft(pin, 15); Canvas.SetTop(pin, 8);
        top.Children.Add(pin);
        var close = CloseBtn();
        Canvas.SetLeft(close, 321); Canvas.SetTop(close, 8);
        top.Children.Add(close);
        g.Children.Add(top);

        var body = new StackPanel { Margin = new Thickness(8, 0, 8, 6) };
        body.Children.Add(SourceCard());
        body.Children.Add(LanguageBar());
        body.Children.Add(new Border { Height = 9 });
        body.Children.Add(TargetCard(0, "OpenAI", "你好，世界"));
        body.Children.Add(new Border { Height = 10 });
        body.Children.Add(TargetCard(1, "谷歌翻译", "你好世界"));
        body.Children.Add(new Border { Height = 10 });
        body.Children.Add(TargetCard(2, "火山翻译", "你好世界"));
        Grid.SetRow(body, 1);
        g.Children.Add(body);

        root.Child = g;
        return root;
    }
}
