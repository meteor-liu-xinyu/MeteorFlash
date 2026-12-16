using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

static (int w, int h, int x, int top, int bottom) Ink(Bitmap bmp)
{
    int minX=9999,maxX=-1,minY=9999,maxY=-1;
    for (int y=0;y<bmp.Height;y++) for (int x=0;x<bmp.Width;x++)
        if (bmp.GetPixel(x,y).R > 110) { if(x<minX)minX=x; if(x>maxX)maxX=x; if(y<minY)minY=y; if(y>maxY)maxY=y; }
    return (maxX-minX+1, maxY-minY+1, minX, minY, maxY);
}

const string s = "自动检测 ABC gjpq";
float px = 31;
float ox = 50, oy = 50;

using var f = new Font("Microsoft YaHei UI", px, FontStyle.Regular, GraphicsUnit.Pixel);
var fmt = new StringFormat(StringFormat.GenericTypographic) { FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.NoClip | StringFormatFlags.MeasureTrailingSpaces };

// default DrawString (GenericDefault)
using (var bmp = new Bitmap(500, 160, PixelFormat.Format32bppArgb))
using (var g = Graphics.FromImage(bmp))
{
    g.Clear(Color.FromArgb(30,30,30));
    using var b = new SolidBrush(Color.White);
    g.DrawString(s, f, b, ox, oy);
    Console.WriteLine("DrawString default       ink " + Ink(bmp));
}
// DrawString with typographic fmt
using (var bmp = new Bitmap(500, 160, PixelFormat.Format32bppArgb))
using (var g = Graphics.FromImage(bmp))
{
    g.Clear(Color.FromArgb(30,30,30));
    using var b = new SolidBrush(Color.White);
    g.DrawString(s, f, b, ox, oy, fmt);
    Console.WriteLine("DrawString typographic   ink " + Ink(bmp) + " measure=" + g.MeasureString(s, f, 4000, fmt));
}
// path fill typographic
using (var bmp = new Bitmap(500, 160, PixelFormat.Format32bppArgb))
using (var g = Graphics.FromImage(bmp))
{
    g.Clear(Color.FromArgb(30,30,30)); g.SmoothingMode = SmoothingMode.AntiAlias;
    using var ff = new FontFamily("Microsoft YaHei UI");
    using var path = new GraphicsPath();
    path.AddString(s, ff, 0, px, new PointF(ox, oy), StringFormat.GenericTypographic);
    using var b = new SolidBrush(Color.White);
    g.FillPath(b, path);
    Console.WriteLine("PathFill typographic     ink " + Ink(bmp) + " bounds=" + path.GetBounds());
}
// DrawString typographic AA no hint
using (var bmp = new Bitmap(500, 160, PixelFormat.Format32bppArgb))
using (var g = Graphics.FromImage(bmp))
{
    g.Clear(Color.FromArgb(30,30,30)); g.TextRenderingHint = TextRenderingHint.AntiAlias;
    using var b = new SolidBrush(Color.White);
    g.DrawString(s, f, b, ox, oy, fmt);
    Console.WriteLine("DrawString typographicAA ink " + Ink(bmp));
}
