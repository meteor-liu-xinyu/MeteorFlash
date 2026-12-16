namespace MeteorFlash.Core;

public enum GestureKind
{
    None,
    DragSelect,
    DoubleClick,
    ShiftClick,
}

/// <summary>鼠标手势判定（纯逻辑，便于单测）：拖选、双击 与 Shift+点击扩展选区。</summary>
public sealed class GestureDetector
{
    public int DragThreshold { get; set; } = 5;
    public int MinDragDurationMs { get; set; } = 40;
    public int DoubleClickTimeMs { get; set; } = 500;
    public int DoubleClickDistance { get; set; } = 4;

    private long _downTime;
    private int _downX, _downY;
    private long _lastDownTime = long.MinValue;
    private int _lastDownX, _lastDownY;
    private bool _lastWasDouble;
    private bool _downShift;

    public void Reset()
    {
        _lastDownTime = long.MinValue;
        _lastWasDouble = false;
        _downShift = false;
    }

    public GestureKind OnLeftDown(int x, int y, long timeMs, bool shift = false)
    {
        // Shift+点击是“扩展/修改已有选区”，不能按普通双击的第二下处理
        bool isDouble = !shift
                        && _lastDownTime != long.MinValue
                        && timeMs - _lastDownTime <= DoubleClickTimeMs
                        && Math.Abs(x - _lastDownX) <= DoubleClickDistance
                        && Math.Abs(y - _lastDownY) <= DoubleClickDistance;
        _downTime = timeMs;
        _downX = x;
        _downY = y;
        _downShift = shift;
        _lastDownTime = timeMs;
        _lastDownX = x;
        _lastDownY = y;
        _lastWasDouble = isDouble;
        return isDouble ? GestureKind.DoubleClick : GestureKind.None;
    }

    public GestureKind OnLeftUp(int x, int y, long timeMs)
    {
        var wasShift = _downShift;
        _downShift = false;
        if (_lastWasDouble)
        {
            _lastWasDouble = false;
            return GestureKind.None;
        }
        var dx = x - _downX;
        var dy = y - _downY;
        if (dx * dx + dy * dy >= DragThreshold * DragThreshold && timeMs - _downTime >= MinDragDurationMs)
            return GestureKind.DragSelect;
        if (wasShift) return GestureKind.ShiftClick;
        return GestureKind.None;
    }
}
