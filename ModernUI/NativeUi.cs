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
}
