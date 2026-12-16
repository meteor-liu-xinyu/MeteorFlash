using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

var w = 680; var h = 160;
var dv = new DrawingVisual();
using (var dc = dv.RenderOpen())
{
    dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(32, 32, 32)), null, new Rect(0, 0, w, h));
    foreach (var (text, px, y) in new[] { ("简体中文", 31.0, 20.0), ("简体中文", 21.0, 90.0) })
    {
        var tf = new Typeface("Microsoft YaHei UI");
        var ft = new FormattedText(text, System.Globalization.CultureInfo.GetCultureInfo("zh-CN"),
            FlowDirection.LeftToRight, tf, px, Brushes.White, 1.0);
        dc.DrawText(ft, new Point(20, y));
    }
}
var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
rtb.Render(dv);
var enc = new PngBitmapEncoder();
enc.Frames.Add(BitmapFrame.Create(rtb));
using var fs = File.Create(@"D:/Programs/pot-meteor/spikes/glyph-probe/dwrite.png");
enc.Save(fs);
Console.WriteLine("saved");
