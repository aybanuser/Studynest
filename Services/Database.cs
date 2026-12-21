using Microsoft.Data.Sqlite;

namespace StudyNest.Services;

/// <summary>
/// The app's local database: one SQLite file on this computer.
/// It works fully offline. There is no server and nothing extra to install.
///
/// This class only does three things:
///   1. decides WHERE the database file is saved
///   2. opens a connection to it
///   3. creates the empty tables the first time the app runs
/// Loading and saving notes is done by a separate class (added in the next step).
/// </summary>
public static class Database
{
    /// <summary>
    /// The folder for our save file: C:\Users\(name)\AppData\Roaming\StudyNest
    /// Windows always lets an app write here, and every Windows user gets their own notes.
    /// (Saving next to the .exe can fail, because Program Files is read-only.)
    /// </summary>
    public static readonly string FolderPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "StudyNest");

    /// <summary>The full path of the database file itself.</summary>
    public static readonly string FilePath = Path.Combine(FolderPath, "studynest.db");

    /// <summary>
    /// Opens a connection to the database file. SQLite creates the file if it doesn't exist yet.
    /// Always use it with "using", so the connection closes when you're done:
    ///     using var connection = Database.Open();
    /// </summary>
    public static SqliteConnection Open()
    {
        Directory.CreateDirectory(FolderPath); // does nothing if the folder already exists

        var connection = new SqliteConnection($"Data Source={FilePath}");
        connection.Open();

        // SQLite does NOT check links between tables (foreign keys) unless we turn it on,
        // and it must be turned on again for every new connection.
        // With it on, deleting a notebook also deletes its pages ("ON DELETE CASCADE" below).
        Execute(connection, "PRAGMA foreign_keys = ON;");

        return connection;
    }

    /// <summary>
    /// Creates every table that doesn't exist yet. Call this ONCE when the app starts.
    /// "IF NOT EXISTS" makes it safe to run every time: existing tables and notes are left alone.
    /// </summary>
    public static void CreateTables()
    {
        using var connection = Open();

        // A subject notebook. LockSalt/LockHash stay empty (NULL) until a password is set.
        // The password itself is never stored, only the salt and hash from LockService.
        Execute(connection, """
            CREATE TABLE IF NOT EXISTS Notebooks (
                Id        INTEGER PRIMARY KEY AUTOINCREMENT,
                Name      TEXT    NOT NULL,
                SortOrder INTEGER NOT NULL DEFAULT 0,
                IsDeleted INTEGER NOT NULL DEFAULT 0,
                DeletedAt TEXT,
                LockSalt  BLOB,
                LockHash  BLOB
            );
            """);

        // Database files made before notebook Trash existed don't have the IsDeleted column.
        // "CREATE TABLE IF NOT EXISTS" never changes an existing table, so add the column here.
        AddColumnIfMissing(connection, "Notebooks", "IsDeleted", "INTEGER NOT NULL DEFAULT 0");

        // A page inside a notebook. IsDeleted = 1 means the page is in Trash.
        // ON DELETE CASCADE: if a notebook is deleted, its pages are deleted with it.
        Execute(connection, """
            CREATE TABLE IF NOT EXISTS Pages (
                Id         INTEGER PRIMARY KEY AUTOINCREMENT,
                NotebookId INTEGER NOT NULL REFERENCES Notebooks(Id) ON DELETE CASCADE,
                Title      TEXT    NOT NULL,
                Content    TEXT    NOT NULL DEFAULT '',
                IsDeleted  INTEGER NOT NULL DEFAULT 0,
                DeletedAt  TEXT,
                SortOrder  INTEGER NOT NULL DEFAULT 0,
                UpdatedAt  TEXT    NOT NULL,
                LockSalt   BLOB,
                LockHash   BLOB
            );
            """);

        // DeletedAt = when an item went to Trash (used for "erased after 30 days").
        // Older database files don't have it yet, so add it to both tables if missing.
        AddColumnIfMissing(connection, "Notebooks", "DeletedAt", "TEXT");
        AddColumnIfMissing(connection, "Pages", "DeletedAt", "TEXT");

        // A highlight or underline on a page's text: which characters it covers.
        // MarkType is 'highlight' or 'underline'. Start = position of the first character.
        Execute(connection, """
            CREATE TABLE IF NOT EXISTS Marks (
                Id       INTEGER PRIMARY KEY AUTOINCREMENT,
                PageId   INTEGER NOT NULL REFERENCES Pages(Id) ON DELETE CASCADE,
                MarkType TEXT    NOT NULL,
                Start    INTEGER NOT NULL,
                Length   INTEGER NOT NULL
            );
            """);
        AddColumnIfMissing(connection, "Marks", "Color", "INTEGER");

        // A drawing block placed on a page (where it sits and how big it is).
        Execute(connection, """
            CREATE TABLE IF NOT EXISTS Drawings (
                Id        INTEGER PRIMARY KEY AUTOINCREMENT,
                PageId    INTEGER NOT NULL REFERENCES Pages(Id) ON DELETE CASCADE,
                X         INTEGER NOT NULL,
                Y         INTEGER NOT NULL,
                Width     INTEGER NOT NULL,
                Height    INTEGER NOT NULL,
                SortOrder INTEGER NOT NULL DEFAULT 0
            );
            """);

        // One pen line inside a drawing. Points are saved as text, like "10,20;11,22;13,25".
        // Saving all points of a line in one row is MUCH faster than one row per point.
        Execute(connection, """
            CREATE TABLE IF NOT EXISTS Strokes (
                Id        INTEGER PRIMARY KEY AUTOINCREMENT,
                DrawingId INTEGER NOT NULL REFERENCES Drawings(Id) ON DELETE CASCADE,
                Color     INTEGER NOT NULL,
                Thickness REAL    NOT NULL,
                Points    TEXT    NOT NULL,
                SortOrder INTEGER NOT NULL DEFAULT 0
            );
            """);
        AddColumnIfMissing(connection, "Strokes", "ToolType", "TEXT NOT NULL DEFAULT 'Pen'");

        // Calendar reminders (this replaces reminders.json later).
        // Date is saved as text "yyyy-MM-dd" so it sorts correctly.
        Execute(connection, """
            CREATE TABLE IF NOT EXISTS Reminders (
                Id   INTEGER PRIMARY KEY AUTOINCREMENT,
                Date TEXT NOT NULL,
                Text TEXT NOT NULL
            );
            """);
    }

    /// <summary>
    /// Adds a column to an existing table, but only if the table doesn't have it yet.
    /// This lets old save files keep working after we add new features.
    /// </summary>
    private static void AddColumnIfMissing(SqliteConnection connection, string table, string column, string definition)
    {
        // PRAGMA table_info lists a table's columns. Column 1 of each row is the column name.
        using (var check = connection.CreateCommand())
        {
            check.CommandText = $"PRAGMA table_info({table});";
            using var reader = check.ExecuteReader();
            while (reader.Read())
            {
                if (string.Equals(reader.GetString(1), column, StringComparison.OrdinalIgnoreCase))
                    return; // already there, nothing to do
            }
        }
        Execute(connection, $"ALTER TABLE {table} ADD COLUMN {column} {definition};");
    }

    /// <summary>Runs one SQL command that doesn't return rows (CREATE, INSERT, UPDATE, DELETE).</summary>
    private static void Execute(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }
}