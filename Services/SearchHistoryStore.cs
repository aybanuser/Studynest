using System.Text.Json;

namespace StudyNest.Services;

public static class SearchHistoryStore
{
    private const int MaxEntries = 8;
    private static readonly string FilePath = Path.Combine(Database.FolderPath, "search-history.json");
    private static List<string>? entries;

    public static IReadOnlyList<string> GetRecent() => Load().ToArray();

    public static void Add(string query)
    {
        var value = query.Trim();
        if (value.Length == 0) return;

        var history = Load();
        history.RemoveAll(item => string.Equals(item, value, StringComparison.OrdinalIgnoreCase));
        history.Insert(0, value);
        if (history.Count > MaxEntries) history.RemoveRange(MaxEntries, history.Count - MaxEntries);
        Save(history);
        entries = history;
    }

    private static List<string> Load()
    {
        if (entries is not null) return entries;
        if (!File.Exists(FilePath)) return entries = [];

        try
        {
            entries = JsonSerializer.Deserialize<List<string>>(File.ReadAllText(FilePath))?
                .Where(item => !string.IsNullOrWhiteSpace(item))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(MaxEntries)
                .ToList() ?? [];
            return entries;
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("Search history could not be read.", ex);
        }
    }

    private static void Save(List<string> history)
    {
        Directory.CreateDirectory(Database.FolderPath);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(history));
    }
}
