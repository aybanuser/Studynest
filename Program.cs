using StudyNest.ModernUI;

namespace StudyNest;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.Run(new ModernStudyNestForm());
    }
}
