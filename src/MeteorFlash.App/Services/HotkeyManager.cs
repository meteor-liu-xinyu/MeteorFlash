using System.Runtime.InteropServices;
using System.Windows.Forms;
using MeteorFlash.App.Interop;

namespace MeteorFlash.App.Services;

public readonly record struct HotkeySpec(uint Modifiers, uint Vk)
{
    private static readonly Dictionary<string, Keys> KeyNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Space"] = Keys.Space, ["Enter"] = Keys.Enter, ["Return"] = Keys.Enter, ["Tab"] = Keys.Tab,
        ["Esc"] = Keys.Escape, ["Escape"] = Keys.Escape, ["Backspace"] = Keys.Back, ["Delete"] = Keys.Delete,
        ["Insert"] = Keys.Insert, ["Home"] = Keys.Home, ["End"] = Keys.End, ["PageUp"] = Keys.PageUp,
        ["PageDown"] = Keys.PageDown, ["Up"] = Keys.Up, ["Down"] = Keys.Down, ["Left"] = Keys.Left, ["Right"] = Keys.Right,
        ["`"] = Keys.Oemtilde, ["-"] = Keys.OemMinus, ["="] = Keys.Oemplus, ["["] = Keys.OemOpenBrackets,
        ["]"] = Keys.OemCloseBrackets, ["\\"] = Keys.OemPipe, [";"] = Keys.OemSemicolon, ["'"] = Keys.OemQuotes,
        [","] = Keys.Oemcomma, ["."] = Keys.OemPeriod, ["/"] = Keys.OemQuestion,
    };

    public static bool TryParse(string? text, out HotkeySpec spec, out string error)
    {
        spec = default;
        error = "";
        if (string.IsNullOrWhiteSpace(text))
        {
            error = "快捷键为空";
            return false;
        }
        uint mods = 0;
        uint vk = 0;
        foreach (var raw in text.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var part = raw.Trim();
            switch (part.ToLowerInvariant())
            {
                case "ctrl":
                case "control":
                    mods |= NativeMethods.MOD_CONTROL;
                    continue;
                case "alt":
                    mods |= NativeMethods.MOD_ALT;
                    continue;
                case "shift":
                    mods |= NativeMethods.MOD_SHIFT;
                    continue;
                case "win":
                case "meta":
                case "super":
                    mods |= NativeMethods.MOD_WIN;
                    continue;
            }

            if (vk != 0) { error = "只能包含一个主键"; return false; }

            if (part.Length == 1 && char.IsLetterOrDigit(part[0]))
            {
                vk = (uint)char.ToUpperInvariant(part[0]);
            }
            else if (part.StartsWith("F", StringComparison.OrdinalIgnoreCase) &&
                     int.TryParse(part[1..], out var fn) && fn >= 1 && fn <= 24)
            {
                vk = (uint)(0x70 + fn - 1);
            }
            else if (KeyNames.TryGetValue(part, out var k))
            {
                vk = (uint)k;
            }
            else if (Enum.TryParse<Keys>(part, true, out var parsed) && parsed != Keys.None)
            {
                vk = (uint)parsed;
            }
            else
            {
                error = $"无法识别的按键：{part}";
                return false;
            }
        }

        if (vk == 0) { error = "缺少主键（例如 D）"; return false; }
        if (mods == 0 && vk < 0x70 && !(vk >= 0x21 && vk <= 0x2F))
        {
            error = "请至少包含 Ctrl / Alt / Shift / Win 之一";
            return false;
        }
        spec = new HotkeySpec(mods, vk);
        return true;
    }

    public static string Format(uint mods, uint vk)
    {
        var parts = new List<string>();
        if ((mods & NativeMethods.MOD_CONTROL) != 0) parts.Add("Ctrl");
        if ((mods & NativeMethods.MOD_ALT) != 0) parts.Add("Alt");
        if ((mods & NativeMethods.MOD_SHIFT) != 0) parts.Add("Shift");
        if ((mods & NativeMethods.MOD_WIN) != 0) parts.Add("Win");
        parts.Add(KeyName(vk));
        return string.Join("+", parts);
    }

    private static string KeyName(uint vk)
    {
        if (vk >= 'A' && vk <= 'Z') return ((char)vk).ToString();
        if (vk >= '0' && vk <= '9') return ((char)vk).ToString();
        if (vk >= 0x70 && vk <= 0x87) return "F" + (vk - 0x70 + 1);
        foreach (var kv in KeyNames)
            if ((uint)kv.Value == vk) return kv.Key;
        return ((Keys)vk).ToString();
    }
}

/// <summary>全局热键：隐藏消息窗口接收 WM_HOTKEY。</summary>
public sealed class HotkeyManager : NativeWindow, IDisposable
{
    private bool _disposed;

    public HotkeyManager()
    {
        CreateHandle(new CreateParams());
    }

    public event Action<int>? Pressed;

    public bool Register(int id, string hotkey, out string error)
    {
        error = "";
        if (!HotkeySpec.TryParse(hotkey, out var spec, out error)) return false;
        Unregister(id);
        if (!NativeMethods.RegisterHotKey(Handle, id, spec.Modifiers | NativeMethods.MOD_NOREPEAT, spec.Vk))
        {
            var code = Marshal.GetLastWin32Error();
            error = code == 1409 ? "快捷键已被其它程序占用" : $"注册快捷键失败（错误码 {code}）";
            return false;
        }
        return true;
    }

    public void Unregister(int id)
    {
        if (Handle != IntPtr.Zero) NativeMethods.UnregisterHotKey(Handle, id);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == NativeMethods.WM_HOTKEY)
        {
            Pressed?.Invoke(m.WParam.ToInt32());
            return;
        }
        base.WndProc(ref m);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (Handle != IntPtr.Zero)
        {
            NativeMethods.UnregisterHotKey(Handle, 1);
            NativeMethods.UnregisterHotKey(Handle, 2);
            DestroyHandle();
        }
    }
}
