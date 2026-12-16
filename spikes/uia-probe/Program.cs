// 只读探针：列出当前有顶层窗口的进程，检查其 UIA 树是否暴露 TextPattern（选区直读的前提）。
// 用法: dotnet run --project spikes/uia-probe -c Release
using System.Diagnostics;
using System.Windows.Automation;

var anyCond = new OrCondition(
    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Document),
    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit),
    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text));

static bool HasTextPattern(AutomationElement el)
{
    try { return el.TryGetCurrentPattern(TextPattern.Pattern, out _); }
    catch { return false; }
}

var procs = Process.GetProcesses()
    .Where(p => p.MainWindowHandle != 0 && !string.IsNullOrWhiteSpace(p.MainWindowTitle))
    .OrderBy(p => p.ProcessName, StringComparer.OrdinalIgnoreCase)
    .ToList();

Console.WriteLine($"{"process",-24} {"pid",-6} {"rootTP",-6} {"treeTP",-6} {"hit",-26} class");
foreach (var p in procs)
{
    var line = Task.Run(() =>
    {
        try
        {
            var root = AutomationElement.FromHandle(p.MainWindowHandle);
            bool rootTp = HasTextPattern(root);
            string hit = "";
            if (!rootTp)
            {
                var els = root.FindAll(TreeScope.Descendants, anyCond);
                int n = Math.Min(els.Count, 80);
                for (int i = 0; i < n; i++)
                {
                    var e = els[i];
                    if (HasTextPattern(e))
                    {
                        hit = e.Current.ControlType.ProgrammaticName.Replace("ControlType.", "") + ":" + e.Current.ClassName;
                        break;
                    }
                }
                if (hit.Length > 26) hit = hit[..26];
            }
            return $"{p.ProcessName,-24} {p.Id,-6} {rootTp,-6} {(hit.Length > 0),-6} {hit,-26} {root.Current.ClassName}";
        }
        catch (Exception ex)
        {
            return $"{p.ProcessName,-24} {p.Id,-6} ERROR {ex.GetType().Name}: {ex.Message}";
        }
    });

    if (line.Wait(6000)) Console.WriteLine(line.Result);
    else Console.WriteLine($"{p.ProcessName,-24} {p.Id,-6} TIMEOUT(>6s)");
}

Console.WriteLine();
Console.WriteLine("说明: rootTP = 窗口根元素本身支持 TextPattern; treeTP = 子树前 80 个 Document/Edit/Text 元素中找到一个支持 TextPattern 的（仅指示树中存在，不代表该应用选区一定可读）。");
