using System.Runtime.InteropServices;

namespace StudyNest.ModernUI;

/// <summary>
/// Freezes a control's painting while we rebuild what is inside it, then repaints it once.
/// Without this, the user sees every half-built step (controls appearing at the top-left, then jumping),
/// which looks like glitching.
/// </summary>
internal static class NativeUi
{
    private const int WM_SETREDRAW = 0x000B;
    private const int GWL_EXSTYLE = -20;               // "extended style" settings of a window
    private const int WS_EX_COMPOSITED = 0x02000000;   // paint the whole window off-screen first

    [DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll")]
    private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    /// <summary>Stop the control from painting until Thaw is called.</summary>
    public static void Freeze(Control control)
    {
        if (control.IsHandleCreated) SendMessage(control.Handle, WM_SETREDRAW, IntPtr.Zero, IntPtr.Zero);
    }

    /// <summary>Allow painting again and repaint the control (and its children) once.</summary>
    public static void Thaw(Control control)
    {
        if (!control.IsHandleCreated) return;
        SendMessage(control.Handle, WM_SETREDRAW, (IntPtr)1, IntPtr.Zero);
        control.Invalidate(true);
    }

    /// <summary>
    /// Turns "composited" painting on or off for a window. When on, Windows paints the whole window
    /// into a hidden image first and shows it in one go, which stops flicker while resizing.
    /// We only switch it on WHILE the user drags the window edge (see ModernStudyNestForm):
    /// left on all the time, every blink of the text cursor made Windows repaint the whole window,
    /// which made text flicker.
    /// </summary>
    /// <param name="repaint">
    /// Repaint the window after switching off. Not needed after a screen switch, which has just painted.
    /// </param>
    public static void SetComposited(Control control, bool on, bool repaint = true)
    {
        if (!control.IsHandleCreated) return;
        var style = GetWindowLong(control.Handle, GWL_EXSTYLE);
        style = on ? style | WS_EX_COMPOSITED : style & ~WS_EX_COMPOSITED;
        SetWindowLong(control.Handle, GWL_EXSTYLE, style);
        if (!on && repaint) control.Invalidate(true); // one clean repaint after resizing ends
    }
}