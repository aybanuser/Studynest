using StudyNest.ModernUI;

namespace StudyNest;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
                // Sharp text on laptop screens with display scaling (e.g. 125% / 150%).
        Application.SetHighDpiMode(HighDpiMode.SystemAware);
        // Modern Windows look for buttons, scrollbars, text boxes, etc.
        Application.EnableVisualStyles();
        // Use the newer, better-looking text drawing.
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new ModernStudyNestForm());
    }
}