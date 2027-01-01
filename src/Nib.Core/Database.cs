using Microsoft.Data.Sqlite;

namespace Nib;

/// <summary>The same tables as the Android database, version 7.</summary>
public static class Database
{
    private const int Version = 7;
    private const string Tables = """
        CREATE TABLE notebooks (id INTEGER PRIMARY KEY AUTOINCREMENT NOT NULL, title TEXT NOT NULL, createdAt INTEGER NOT NULL, lastOpenedAt INTEGER NOT NULL,
            color INTEGER NOT NULL DEFAULT 0, locked INTEGER NOT NULL DEFAULT 0, coverAt INTEGER NOT NULL DEFAULT 0, folderId INTEGER NOT NULL DEFAULT 0,
            paperSize INTEGER NOT NULL DEFAULT 0, sideways INTEGER NOT NULL DEFAULT 0, pageColor INTEGER NOT NULL DEFAULT -1);
        CREATE TABLE pages (id INTEGER PRIMARY KEY AUTOINCREMENT NOT NULL, notebookId INTEGER NOT NULL, pageIndex INTEGER NOT NULL, recognizedText TEXT NOT NULL,
            paper INTEGER NOT NULL DEFAULT 0, FOREIGN KEY(notebookId) REFERENCES notebooks(id) ON DELETE CASCADE);
        CREATE INDEX index_pages_notebookId ON pages (notebookId);
        CREATE TABLE folders (id INTEGER PRIMARY KEY AUTOINCREMENT NOT NULL, name TEXT NOT NULL, parentId INTEGER NOT NULL);
        CREATE TABLE labels (id INTEGER PRIMARY KEY AUTOINCREMENT NOT NULL, name TEXT NOT NULL, color INTEGER NOT NULL);
        CREATE TABLE notebook_labels (notebookId INTEGER NOT NULL, labelId INTEGER NOT NULL, PRIMARY KEY(notebookId, labelId),
            FOREIGN KEY(notebookId) REFERENCES notebooks(id) ON DELETE CASCADE, FOREIGN KEY(labelId) REFERENCES labels(id) ON DELETE CASCADE);
        CREATE INDEX index_notebook_labels_labelId ON notebook_labels (labelId);
        CREATE TABLE pdf_docs (pdfKey TEXT NOT NULL, name TEXT NOT NULL, uri TEXT NOT NULL, openedAt INTEGER NOT NULL, PRIMARY KEY(pdfKey));
        CREATE TABLE pdf_text (pdfKey TEXT NOT NULL, page INTEGER NOT NULL, text TEXT NOT NULL, PRIMARY KEY(pdfKey, page));
        CREATE TABLE pdf_outlines (pdfKey TEXT NOT NULL, own INTEGER NOT NULL, topics TEXT NOT NULL, PRIMARY KEY(pdfKey));
        CREATE TABLE templates (id INTEGER PRIMARY KEY AUTOINCREMENT NOT NULL, name TEXT NOT NULL, paper INTEGER NOT NULL, width REAL NOT NULL);
        CREATE TABLE page_links (fromPage INTEGER NOT NULL, toPage INTEGER NOT NULL, PRIMARY KEY(fromPage, toPage));
        CREATE INDEX index_page_links_toPage ON page_links (toPage);
        CREATE TABLE recordings (id INTEGER PRIMARY KEY AUTOINCREMENT NOT NULL, notebookId INTEGER NOT NULL, name TEXT NOT NULL, startedAt INTEGER NOT NULL, length INTEGER NOT NULL);
        CREATE INDEX index_recordings_notebookId ON recordings (notebookId);
        CREATE TABLE decks (id INTEGER PRIMARY KEY AUTOINCREMENT NOT NULL, name TEXT NOT NULL);
        CREATE TABLE cards (id INTEGER PRIMARY KEY AUTOINCREMENT NOT NULL, deckId INTEGER NOT NULL, question TEXT NOT NULL, answer TEXT NOT NULL,
            drawing INTEGER NOT NULL, days INTEGER NOT NULL, ease REAL NOT NULL, dueDay INTEGER NOT NULL);
        CREATE INDEX index_cards_deckId ON cards (deckId);
        CREATE TABLE study_days (day INTEGER NOT NULL, minutes INTEGER NOT NULL, PRIMARY KEY(day));
        CREATE TABLE exams (id INTEGER PRIMARY KEY AUTOINCREMENT NOT NULL, name TEXT NOT NULL, day INTEGER NOT NULL);
        """;

    public static SqliteConnection Open(string file)
    {
        var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = file, Pooling = false, ForeignKeys = true }.ToString());
        db.Open();
        db.Query("PRAGMA journal_mode = WAL", _ => 0);
        // Text that is removed when a notebook is locked must not linger in the file.
        db.Query("PRAGMA secure_delete = ON", _ => 0);
        var version = db.Query("PRAGMA user_version", r => r.GetInt32(0))[0];
        if (version > Version) throw new InvalidDataException("These notes were saved by a newer Nib. Install the newest version to open them.");
        if (version == 0) db.Transaction(() =>
        {
            db.Run(Tables);
            db.Run($"PRAGMA user_version = {Version}");
        });
        return db;
    }

    private static SqliteCommand Command(SqliteConnection db, string sql, object?[] values)
    {
        var c = db.CreateCommand();
        c.CommandText = sql;
        c.Transaction = Current.Value;
        for (var i = 0; i < values.Length; i++) c.Parameters.AddWithValue("$" + (i + 1), values[i] ?? DBNull.Value);
        return c;
    }
    private static readonly ThreadLocal<SqliteTransaction?> Current = new();

    public static List<T> Query<T>(this SqliteConnection db, string sql, Func<SqliteDataReader, T> read, params object?[] values)
    {
        using var c = Command(db, sql, values);
        using var r = c.ExecuteReader();
        var list = new List<T>();
        while (r.Read()) list.Add(read(r));
        return list;
    }

    public static void Run(this SqliteConnection db, string sql, params object?[] values)
    {
        using var c = Command(db, sql, values);
        c.ExecuteNonQuery();
    }

    public static long Insert(this SqliteConnection db, string table, params (string Column, object? Value)[] values)
    {
        db.Run($"INSERT INTO {table} ({string.Join(", ", values.Select(v => v.Column))}) VALUES ({string.Join(", ", values.Select((_, i) => "$" + (i + 1)))})", [.. values.Select(v => v.Value)]);
        return db.Query("SELECT last_insert_rowid()", r => r.GetInt64(0))[0];
    }

    /// <summary>Everything in it happens, or nothing does.</summary>
    public static void Transaction(this SqliteConnection db, Action action)
    {
        using var t = db.BeginTransaction();
        Current.Value = t;
        try { action(); t.Commit(); } finally { Current.Value = null; }
    }
}
