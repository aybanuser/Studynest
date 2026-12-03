using System.Globalization;
using System.Text.Json;

namespace StudyNest.ModernUI;

/// <summary>
/// Calendar reminders, grouped by date. They are saved to
/// %AppData%\StudyNest\reminders.json so they are still there the next time the app opens.
/// (This is separate from your notebooks, so NotebookService is not touched.)
/// </summary>
internal static class ReminderStore
{
    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "StudyNest", "reminders.json");

    private static readonly Dictionary<string, List<string>> Data = Load();

    private static string Key(DateTime date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>All reminders on one date, in the order they were added.</summary>
    public static IReadOnlyList<string> Get(DateTime date) =>
        Data.TryGetValue(Key(date), out var list) ? list : Array.Empty<string>();

    public static bool Has(DateTime date) => Data.TryGetValue(Key(date), out var list) && list.Count > 0;

    public static void Add(DateTime date, string text)
    {
        var key = Key(date);
        if (!Data.TryGetValue(key, out var list)) Data[key] = list = new List<string>();
        list.Add(text);
        Save();
    }

    public static void Remove(DateTime date, int index)
    {
        var key = Key(date);
        if (!Data.TryGetValue(key, out var list) || index < 0 || index >= list.Count) return;
        list.RemoveAt(index);
        if (list.Count == 0) Data.Remove(key);
        Save();
    }

    private static Dictionary<string, List<string>> Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<Dictionary<string, List<string>>>(File.ReadAllText(FilePath)) ?? new();
        }
        catch
        {
            // A missing or damaged file just means "no reminders yet".
        }
        return new Dictionary<string, List<string>>();
    }

    private static void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(Data));
        }
        catch
        {
            // If the disk is read-only the reminders still work until the app closes.
        }
    }
}
