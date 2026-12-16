using System.Windows.Automation;
using System.Windows.Automation.Text;
using System.Windows.Forms;

namespace MeteorFlash.App.Services;

/// <summary>
/// 通过 UI Automation 的 TextPattern 读取当前选区在各应用里的屏幕包围盒（物理像素、虚拟屏坐标）。
/// 成功时工具条可精准贴在「选中文本右下角」；不支持 TextPattern 的应用返回 null，由调用方回退到鼠标坐标。
/// 查询放到独立 STA 线程并带超时，避免个别目标应用响应慢时拖慢工具条弹出。
/// </summary>
public static class SelectionBounds
{
    public static Task<Rectangle?> TryGetAsync(int timeoutMs = 550)
        => Task.Run(() => TryGet(timeoutMs));

    private static Rectangle? TryGet(int timeoutMs)
    {
        var tcs = new TaskCompletionSource<Rectangle?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try { tcs.TrySetResult(QueryCore()); }
            catch { tcs.TrySetResult(null); }
        })
        {
            IsBackground = true,
            Name = "MeteorFlash-selection-bounds",
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        if (!tcs.Task.Wait(timeoutMs)) return null;
        return tcs.Task.IsCompletedSuccessfully ? tcs.Task.Result : null;
    }

    private static Rectangle? QueryCore()
    {
        var el = AutomationElement.FocusedElement;
        for (int depth = 0; depth < 4 && el != null; depth++, el = TreeWalker.ControlViewWalker.GetParent(el))
        {
            bool hasPattern;
            try { hasPattern = el.TryGetCurrentPattern(TextPattern.Pattern, out _); }
            catch { return null; }
            if (!hasPattern) continue;

            TextPatternRange[]? ranges;
            try
            {
                var pattern = el.GetCurrentPattern(TextPattern.Pattern) as TextPattern;
                if (pattern == null) return null;
                ranges = pattern.GetSelection();
            }
            catch { return null; }
            if (ranges == null || ranges.Length == 0) return null;

            double x1 = double.MaxValue, y1 = double.MaxValue, x2 = double.MinValue, y2 = double.MinValue;
            bool any = false;
            foreach (var range in ranges)
            {
                System.Windows.Rect[] rects;
                try { rects = range.GetBoundingRectangles(); }
                catch { continue; }
                foreach (var rr in rects)
                {
                    if (rr.IsEmpty || rr.Width <= 0.5 || rr.Height <= 0.5) continue;
                    if (double.IsNaN(rr.X) || double.IsNaN(rr.Y) || double.IsInfinity(rr.X) || double.IsInfinity(rr.Y)) continue;
                    x1 = Math.Min(x1, rr.X);
                    y1 = Math.Min(y1, rr.Y);
                    x2 = Math.Max(x2, rr.X + rr.Width);
                    y2 = Math.Max(y2, rr.Y + rr.Height);
                    any = true;
                }
            }
            if (!any) return null;

            var rect = Rectangle.FromLTRB((int)Math.Floor(x1), (int)Math.Floor(y1), (int)Math.Ceiling(x2), (int)Math.Ceiling(y2));
            // 过滤明显异常的包围盒（个别应用把整个文档当成选区）
            if (rect.Width < 2 || rect.Height < 2) return null;
            if (rect.Width > 4000 || rect.Height > 1200) return null;
            var vs = SystemInformation.VirtualScreen;
            if (!vs.IntersectsWith(rect)) return null;
            return rect;
        }
        return null;
    }
}
