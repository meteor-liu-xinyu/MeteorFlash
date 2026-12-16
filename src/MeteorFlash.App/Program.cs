using System.Drawing;
using System.Windows.Forms;
using MeteorFlash.Core;

namespace MeteorFlash.App;

internal static class Program
{
    private const string MutexName = "MeteorFlash.SingleInstance";

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "--selftest")
            return SelfTest.RunAsync(args).GetAwaiter().GetResult();

        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.SetDefaultFont(new Font("Microsoft YaHei UI", 9f));
        InstallExceptionGuards();

        using var mutex = new Mutex(true, MutexName, out bool createdNew);
        if (!createdNew)
        {
            AppController.SignalExistingInstance();
            return 0;
        }

        using var controller = new AppController();
        Application.Run(controller);
        return 0;
    }

    /// <summary>兜住界面线程/后台未处理异常：写日志并弹可读提示，而不是让 .NET 崩溃对话框杀掉进程。</summary>
    private static void InstallExceptionGuards()
    {
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => ReportAndContinue(e.Exception, "界面线程未处理异常");
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception ex) Log.Error("未处理异常", ex);
        };
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            Log.Error("后台任务异常", e.Exception);
            e.SetObserved();
        };
    }

    private static void ReportAndContinue(Exception ex, string title)
    {
        Log.Error(title, ex);
        try
        {
            MessageBox.Show(
                $"操作出了点问题：{ex.Message}\n\n该错误已写入日志：{Log.LogDirectory}\n程序会继续运行。",
                "MeteorFlash", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        catch { }
    }
}
