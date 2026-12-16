using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

var bmp = new Bitmap(680, 140);
using var g = Graphics.FromImage(bmp);
g.Clear(Color.Black);
g.ScaleTransform(2, 2);
g.SetClip(new RectangleF(10, 10, 50, 20));
Console.WriteLine("world clip bounds: " + g.Clip.GetBounds(g) + " infinite=" + g.Clip.IsInfinite(g));
var m = g.Transform;
Console.WriteLine("m11=" + m.Elements[0] + " m22=" + m.Elements[3]);
using var dev = g.Clip.Clone();
dev.Transform(m);
Console.WriteLine("device clip bounds: " + dev.GetBounds(g) + " infinite=" + dev.IsInfinite(g));
// reset transform, set device clip, draw rect
g.ResetTransform();
g.SetClip(dev, CombineMode.Replace);
Console.WriteLine("after reset clip bounds: " + g.Clip.GetBounds(g));
using var b = new SolidBrush(Color.Red);
g.FillRectangle(b, 0, 0, 680, 140);
bmp.Save("D:/Programs/pot-meteor/spikes/font-test/clip-test.png");
Console.WriteLine("done");
