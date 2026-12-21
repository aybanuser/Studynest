using System.Globalization;
using Microsoft.Data.Sqlite;
using StudyNest.Models;

namespace StudyNest.Services;

/// <summary>
/// Moves notebooks between the app's memory and the database file.
///   LoadAll() - reads everything when the app starts
///   SaveAll() - writes everything back
/// It contains no rules and no UI. NotebookService decides WHEN to load and save.
/// </summary>
public sealed class NotebookRepository
{
    private static readonly int DefaultStrokeColor = Color.FromArgb(75, 92, 207).ToArgb();
    private const double DefaultStrokeThickness = 3;

    private sealed record StoredStroke(List<Point> Points, DrawingStrokeStyle Style);

    // =====================================================================
    //  LOADING
    // =====================================================================

    /// <summary>
    /// Reads every notebook with its pages, drawings and lines.
    /// It runs only 4 queries in total, one per table, no matter how many pages there are.
    /// (Asking the database once per page would be much slower with many pages.)
    /// We read from the bottom up: lines first, then drawings, pages, notebooks,
    /// so each level can be attached to the one above it.
    /// </summary>
    public List<Notebook> LoadAll()
    {
        using var connection = Database.Open();
        var strokesByDrawing = LoadStrokes(connection);
        var drawingsByPage = LoadDrawings(connection, strokesByDrawing);
        var marksByPage = LoadMarks(connection);
        var pagesByNotebook = LoadPages(connection, drawingsByPage, marksByPage);
        return LoadNotebooks(connection, pagesByNotebook);
    }

    /// <summary>Every pen line, grouped by the drawing it belongs to.</summary>
    private static Dictionary<long, List<StoredStroke>> LoadStrokes(SqliteConnection connection)
    {
        var result = new Dictionary<long, List<StoredStroke>>();
        using var reader = Query(connection, "SELECT DrawingId, Color, Thickness, ToolType, Points FROM Strokes ORDER BY Id;");
        while (reader.Read())
        {
            var drawingId = reader.GetInt64(0);
            var type = Enum.TryParse<DrawingToolType>(reader.GetString(3), true, out var savedType)
                && savedType != DrawingToolType.Eraser
                    ? savedType
                    : DrawingToolType.Pen;
            var style = new DrawingStrokeStyle(reader.GetInt32(1), reader.GetDouble(2), type);
            GetOrAddList(result, drawingId).Add(new StoredStroke(ParsePoints(reader.GetString(4)), style));
        }
        return result;
    }

    /// <summary>Every drawing, grouped by the page it belongs to.</summary>
    private static Dictionary<long, List<DrawingBlock>> LoadDrawings(SqliteConnection connection, Dictionary<long, List<StoredStroke>> strokesByDrawing)
    {
        var result = new Dictionary<long, List<DrawingBlock>>();
        using var reader = Query(connection, "SELECT Id, PageId, X, Y, Width, Height FROM Drawings ORDER BY Id;");
        while (reader.Read())
        {
            var savedStrokes = strokesByDrawing.GetValueOrDefault(reader.GetInt64(0)) ?? [];
            var drawing = new DrawingBlock
            {
                Id = reader.GetInt64(0),
                Location = new Point(reader.GetInt32(2), reader.GetInt32(3)),
                Size = new Size(reader.GetInt32(4), reader.GetInt32(5)),
                Strokes = savedStrokes.Select(stroke => stroke.Points).ToList(),
                StrokeStyles = savedStrokes.Select(stroke => stroke.Style).ToList(),
            };
            GetOrAddList(result, reader.GetInt64(1)).Add(drawing);
        }
        return result;
    }

    /// <summary>Every piece of formatting (bold, highlight, ...), grouped by the page it belongs to.</summary>
    private static Dictionary<long, List<Mark>> LoadMarks(SqliteConnection connection)
    {
        var result = new Dictionary<long, List<Mark>>();
        using var reader = Query(connection, "SELECT PageId, MarkType, Start, Length, Color FROM Marks ORDER BY Id;");
        while (reader.Read())
        {
            // MarkType is saved as text ("bold", "highlight", ...). Skip anything we don't recognise
            // instead of crashing (e.g. a type added by a newer version of the app).
            if (!Enum.TryParse<MarkType>(reader.GetString(1), ignoreCase: true, out var type)) continue;
            int? colorArgb = reader.IsDBNull(4) ? null : reader.GetInt32(4);
            GetOrAddList(result, reader.GetInt64(0)).Add(new Mark(type, reader.GetInt32(2), reader.GetInt32(3), colorArgb));
        }
        return result;
    }

    /// <summary>Every page, grouped by the notebook it belongs to.</summary>
    private static Dictionary<long, List<PageNote>> LoadPages(SqliteConnection connection,
        Dictionary<long, List<DrawingBlock>> drawingsByPage, Dictionary<long, List<Mark>> marksByPage)
    {
        var result = new Dictionary<long, List<PageNote>>();
        using var reader = Query(connection,
            "SELECT Id, NotebookId, Title, Content, IsDeleted, UpdatedAt, LockSalt, LockHash, DeletedAt FROM Pages ORDER BY Id;");
        while (reader.Read())
        {
            var page = new PageNote(reader.GetString(2), reader.GetString(3))
            {
                Id = reader.GetInt64(0),
                DeletedAt = ReadDeletedAt(reader, 4, 8),
                UpdatedAt = DateTime.Parse(reader.GetString(5), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
            };
            ReadLock(reader, 6, page.Lock);
            if (drawingsByPage.TryGetValue(page.Id, out var drawings))
                page.Drawings.AddRange(drawings);
            if (marksByPage.TryGetValue(page.Id, out var marks))
                page.Marks.AddRange(marks);
            GetOrAddList(result, reader.GetInt64(1)).Add(page);
        }
        return result;
    }

    private static List<Notebook> LoadNotebooks(SqliteConnection connection, Dictionary<long, List<PageNote>> pagesByNotebook)
    {
        var result = new List<Notebook>();
        using var reader = Query(connection, "SELECT Id, Name, LockSalt, LockHash, IsDeleted, DeletedAt FROM Notebooks ORDER BY Id;");
        while (reader.Read())
        {
            var id = reader.GetInt64(0);
            var name = reader.GetString(1);

            // A Notebook must be created with a first page, so take the first saved one
            // (or a fresh page in the unlikely case that it has none).
            var pages = pagesByNotebook.GetValueOrDefault(id) ?? [];
            var firstPage = pages.Count > 0 ? pages[0] : new PageNote("First page", "");
            var notebook = new Notebook(name, NotebookService.MakeInitials(name), firstPage) { Id = id };
            for (int i = 1; i < pages.Count; i++)
                notebook.Pages.Add(pages[i]);

            ReadLock(reader, 2, notebook.Lock);
            notebook.DeletedAt = ReadDeletedAt(reader, 4, 5);
            result.Add(notebook);
        }
        return result;
    }

    // =====================================================================
    //  SAVING
    // =====================================================================

    /// <summary>
    /// Writes every notebook to the database, replacing what was saved before.
    ///
    /// Why replace everything instead of only the changed parts? It is far simpler, and
    /// simple code has fewer bugs. A student's notes are small, so this still takes only
    /// milliseconds. Items keep their Id, so nothing gets renumbered.
    ///
    /// Everything happens inside a TRANSACTION: either ALL changes are saved, or (if
    /// something fails halfway, e.g. the PC loses power) NONE are, and the old save stays.
    /// So the file is never left half-written.
    /// </summary>
    public void SaveAll(IEnumerable<Notebook> notebooks)
    {
        using var connection = Database.Open();
        using var transaction = connection.BeginTransaction();

        // Deleting the notebooks also deletes their pages, drawings and lines,
        // because the tables were created with ON DELETE CASCADE.
        Execute(connection, transaction, "DELETE FROM Notebooks;");

        foreach (var notebook in notebooks)
        {
            notebook.Id = Insert(connection, transaction,
                "INSERT INTO Notebooks (Id, Name, IsDeleted, DeletedAt, LockSalt, LockHash) VALUES ($id, $name, $deleted, $deletedAt, $salt, $hash) RETURNING Id;",
                ("$id", IdOrNull(notebook.Id)), ("$name", notebook.Name),
                ("$deleted", notebook.Deleted ? 1 : 0),
                ("$deletedAt", FormatDate(notebook.DeletedAt)),
                ("$salt", notebook.Lock.Salt), ("$hash", notebook.Lock.Hash));

            foreach (var page in notebook.Pages)
                SavePage(connection, transaction, notebook.Id, page);
        }

        transaction.Commit(); // nothing is really saved until this line runs
    }

    private static void SavePage(SqliteConnection connection, SqliteTransaction transaction, long notebookId, PageNote page)
    {
        page.Id = Insert(connection, transaction,
            """
            INSERT INTO Pages (Id, NotebookId, Title, Content, IsDeleted, DeletedAt, UpdatedAt, LockSalt, LockHash)
            VALUES ($id, $notebookId, $title, $content, $deleted, $deletedAt, $updated, $salt, $hash) RETURNING Id;
            """,
            ("$id", IdOrNull(page.Id)), ("$notebookId", notebookId),
            ("$title", page.Title), ("$content", page.Content),
            ("$deleted", page.Deleted ? 1 : 0),
            ("$deletedAt", FormatDate(page.DeletedAt)),
            ("$updated", page.UpdatedAt.ToString("o", CultureInfo.InvariantCulture)), // "o" = a standard date format that reads back exactly
            ("$salt", page.Lock.Salt), ("$hash", page.Lock.Hash));

        // The page's formatting. Deleting the page (or its notebook) deletes these too (ON DELETE CASCADE).
        foreach (var mark in page.Marks)
        {
            if (mark.Length <= 0) continue; // nothing to save
            Insert(connection, transaction,
                "INSERT INTO Marks (PageId, MarkType, Start, Length, Color) VALUES ($pageId, $type, $start, $length, $color) RETURNING Id;",
                ("$pageId", page.Id), ("$type", mark.Type.ToString().ToLowerInvariant()),
                ("$start", mark.Start), ("$length", mark.Length), ("$color", mark.ColorArgb));
        }

        foreach (var drawing in page.Drawings)
        {
            drawing.Id = Insert(connection, transaction,
                "INSERT INTO Drawings (Id, PageId, X, Y, Width, Height) VALUES ($id, $pageId, $x, $y, $w, $h) RETURNING Id;",
                ("$id", IdOrNull(drawing.Id)), ("$pageId", page.Id),
                ("$x", drawing.Location.X), ("$y", drawing.Location.Y),
                ("$w", drawing.Size.Width), ("$h", drawing.Size.Height));

            for (var index = 0; index < drawing.Strokes.Count; index++)
            {
                var style = index < drawing.StrokeStyles.Count
                    ? drawing.StrokeStyles[index]
                    : new DrawingStrokeStyle(DefaultStrokeColor, DefaultStrokeThickness);
                Insert(connection, transaction,
                    "INSERT INTO Strokes (DrawingId, Color, Thickness, ToolType, Points) VALUES ($drawingId, $color, $thickness, $toolType, $points) RETURNING Id;",
                    ("$drawingId", drawing.Id), ("$color", style.ColorArgb),
                    ("$thickness", style.Thickness), ("$toolType", style.Type.ToString()),
                    ("$points", FormatPoints(drawing.Strokes[index])));
            }
        }
    }

    // =====================================================================
    //  SMALL HELPERS
    // =====================================================================

    /// <summary>Runs a SELECT and returns a reader to go through the rows one by one.</summary>
    private static SqliteDataReader Query(SqliteConnection connection, string sql)
    {
        var command = connection.CreateCommand();
        command.CommandText = sql;
        // The caller disposes the reader ("using"). The command is cleaned up when
        // LoadAll's connection closes, which frees every command made on it.
        return command.ExecuteReader();
    }

    /// <summary>Runs a command that changes data and returns nothing.</summary>
    private static void Execute(SqliteConnection connection, SqliteTransaction transaction, string sql)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction; // commands must join the open transaction
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    /// <summary>
    /// Runs an INSERT ... RETURNING Id and gives back the new row's Id.
    /// Values are passed as PARAMETERS ($name), never glued into the SQL text.
    /// That way a page titled  Bob's "notes"  can't break the SQL (and can't be used for SQL injection).
    /// </summary>
    private static long Insert(SqliteConnection connection, SqliteTransaction transaction, string sql, params (string Name, object? Value)[] values)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        foreach (var (name, value) in values)
            command.Parameters.AddWithValue(name, value ?? DBNull.Value); // C# null must become database NULL
        return (long)command.ExecuteScalar()!;
    }

    /// <summary>Id 0 means "new", so we send NULL and SQLite picks the next free number.</summary>
    private static object? IdOrNull(long id) => id == 0 ? null : id;

    /// <summary>
    /// Reads when an item went to Trash. Items trashed before the DeletedAt column existed only have
    /// IsDeleted = 1; they count as trashed "now", so they still get the full 30 days.
    /// </summary>
    private static DateTime? ReadDeletedAt(SqliteDataReader reader, int isDeletedColumn, int deletedAtColumn)
    {
        if (!reader.IsDBNull(deletedAtColumn))
            return DateTime.Parse(reader.GetString(deletedAtColumn), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
        return reader.GetInt64(isDeletedColumn) == 1 ? DateTime.Now : null;
    }

    /// <summary>A date as text that reads back exactly ("o" format), or NULL when there is no date.</summary>
    private static string? FormatDate(DateTime? date) => date?.ToString("o", CultureInfo.InvariantCulture);

    /// <summary>Reads the two password columns (salt, hash) into a LockInfo.</summary>
    private static void ReadLock(SqliteDataReader reader, int saltColumn, LockInfo lockInfo)
    {
        lockInfo.Salt = reader.IsDBNull(saltColumn) ? null : reader.GetFieldValue<byte[]>(saltColumn);
        lockInfo.Hash = reader.IsDBNull(saltColumn + 1) ? null : reader.GetFieldValue<byte[]>(saltColumn + 1);
    }

    /// <summary>Turns a line's points into text like "10,20;11,22;13,25".</summary>
    private static string FormatPoints(List<Point> points)
    {
        return string.Join(";", points.Select(p => p.X.ToString(CultureInfo.InvariantCulture) + "," + p.Y.ToString(CultureInfo.InvariantCulture)));
    }

    /// <summary>Turns text like "10,20;11,22" back into points.</summary>
    private static List<Point> ParsePoints(string text)
    {
        var points = new List<Point>();
        foreach (var pair in text.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = pair.Split(',');
            points.Add(new Point(int.Parse(parts[0], CultureInfo.InvariantCulture), int.Parse(parts[1], CultureInfo.InvariantCulture)));
        }
        return points;
    }

    /// <summary>Returns the list stored under this key, creating an empty one the first time.</summary>
    private static List<T> GetOrAddList<T>(Dictionary<long, List<T>> dictionary, long key)
    {
        if (!dictionary.TryGetValue(key, out var list))
        {
            list = [];
            dictionary[key] = list;
        }
        return list;
    }
}