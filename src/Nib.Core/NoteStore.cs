using System.Globalization;
using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;

namespace Nib;

public sealed record Notebook(long Id, string Title, long CreatedAt, long LastOpenedAt, int Color, bool Locked = false, long CoverAt = 0,
    long FolderId = 0, int PaperSize = 0, bool Sideways = false, int PageColor = -1)
{
    public PageLook Look => new(PaperSizes.Of(PaperSize), Sideways, PageColor);
}
public sealed record Page(long Id, long NotebookId, int PageIndex, string Text, int Paper);
public sealed record Folder(long Id, string Name, long ParentId);
public sealed record Label(long Id, string Name, int Color);

/// <summary>
/// All saving and loading. Everything runs on one background thread, in order, so a page is always fully saved before it can
/// be read again. Backups are the same files as on Android (format 5; formats 1 to 4 are restored too).
/// </summary>
public sealed partial class NoteStore : IDisposable
{
    public const string BackupEnding = "nibbackup";
    private const string Manifest = "nib.json";
    private static readonly byte[] Encrypted = "NIBX"u8.ToArray();

    [GeneratedRegex(@"^ink/[A-Za-z0-9-]+\.ink$")] private static partial Regex InkName();
    [GeneratedRegex(@"^audio/\d+\.m4a$")] private static partial Regex SoundName();
    [GeneratedRegex(@"^covers/\d+\.jpg$")] private static partial Regex CoverName();

    private static readonly string[] Places = ["ink", "covers", "audio"];
    private readonly string root, ink, covers, audio, audioBefore, vaultFile, beforeRestore, settingsFile;
    private readonly Worker worker = new("notes");
    private readonly SqliteConnection db;
    public Vault Vault { get; }
    public string Root => root;

    public NoteStore(string root)
    {
        this.root = root;
        Directory.CreateDirectory(root);
        ink = Path.Combine(root, "ink");
        covers = Path.Combine(root, "covers");
        audio = Path.Combine(root, "audio");
        // The recordings from before the last restore, so that it can be undone without a second copy of them.
        audioBefore = Path.Combine(root, "audio-before-restore");
        vaultFile = Path.Combine(root, "vault.json");
        beforeRestore = Path.Combine(root, "before-restore." + BackupEnding);
        settingsFile = Path.Combine(root, "page.json");
        db = Database.Open(Path.Combine(root, "nib.db"));
        Vault = new Vault(vaultFile);
        FinishInterruptedRestore();
        foreach (var d in Places) Directory.CreateDirectory(Path.Combine(root, d));
    }

    public void Dispose()
    {
        worker.Dispose(); // waits for saves already asked for
        db.Dispose();
    }

    /// <summary>
    /// The size of one "dp" on Nib's pages. Pages are measured as on the tablet; a restored backup brings its own size along.
    /// </summary>
    public float Unit
    {
        get
        {
            if (unit > 0f) return unit;
            try { unit = (float)(double)JsonNode.Parse(File.ReadAllText(settingsFile))!["unit"]!; } catch (Exception e) when (e is IOException or JsonException or InvalidOperationException or NullReferenceException) { }
            if (unit <= 0f) SetUnit(2f);
            return unit;
        }
    }
    private float unit;
    private void SetUnit(float value)
    {
        SafeFile.Write(settingsFile, JsonSerializer.SerializeToUtf8Bytes(new Dictionary<string, double> { ["unit"] = value }));
        unit = value;
    }

    // ---- Notebooks ----

    private static Notebook ReadNotebook(SqliteDataReader r) => new(r.GetInt64(0), r.GetString(1), r.GetInt64(2), r.GetInt64(3), r.GetInt32(4), r.GetInt64(5) != 0,
        r.GetInt64(6), r.GetInt64(7), r.GetInt32(8), r.GetInt64(9) != 0, r.GetInt32(10));
    private const string NotebookColumns = "id, title, createdAt, lastOpenedAt, color, locked, coverAt, folderId, paperSize, sideways, pageColor";
    private static Page ReadPage(SqliteDataReader r) => new(r.GetInt64(0), r.GetInt64(1), r.GetInt32(2), r.GetString(3), r.GetInt32(4));
    private const string PageColumns = "id, notebookId, pageIndex, recognizedText, paper";

    private List<Notebook> AllNotebooks() => db.Query($"SELECT {NotebookColumns} FROM notebooks ORDER BY lastOpenedAt DESC", ReadNotebook);
    private List<Page> PagesOf(long id) => db.Query($"SELECT {PageColumns} FROM pages WHERE notebookId = $1 ORDER BY pageIndex", ReadPage, id);

    public Task<List<Notebook>> Notebooks() => worker.Run(AllNotebooks);
    public Task<Notebook?> Find(long id) => worker.Run(() => db.Query($"SELECT {NotebookColumns} FROM notebooks WHERE id = $1", ReadNotebook, id).FirstOrDefault());
    public Task<Dictionary<long, int>> PageCounts() => worker.Run(() =>
        db.Query("SELECT notebookId, COUNT(*) FROM pages GROUP BY notebookId", r => (r.GetInt64(0), r.GetInt32(1))).ToDictionary(p => p.Item1, p => p.Item2));
    public Task<List<Folder>> Folders() => worker.Run(() => db.Query("SELECT id, name, parentId FROM folders ORDER BY name COLLATE NOCASE", r => new Folder(r.GetInt64(0), r.GetString(1), r.GetInt64(2))));
    public Task<List<Label>> Labels() => worker.Run(() => db.Query("SELECT id, name, color FROM labels ORDER BY name COLLATE NOCASE", r => new Label(r.GetInt64(0), r.GetString(1), r.GetInt32(2))));
    /// <summary>The labels of each notebook.</summary>
    public Task<ILookup<long, long>> NotebookLabels() => worker.Run(() =>
        db.Query("SELECT notebookId, labelId FROM notebook_labels", r => (r.GetInt64(0), r.GetInt64(1))).ToLookup(p => p.Item1, p => p.Item2));

    public Task<long> CreateNotebook(string title, long folder = 0, PaperSize size = PaperSize.A4, bool sideways = false, int pageColor = -1) => worker.Run(() =>
    {
        var now = DateTimeOffset.Now.ToUnixTimeMilliseconds();
        var color = AllNotebooks().Count % 6;
        return Insert(new Notebook(0, title, now, now, color, FolderId: folder, PaperSize: (int)size, Sideways: sideways, PageColor: pageColor));
    });

    private long Insert(Notebook n) => db.Insert("notebooks", ("id", n.Id == 0 ? null : n.Id), ("title", n.Title), ("createdAt", n.CreatedAt), ("lastOpenedAt", n.LastOpenedAt),
        ("color", n.Color), ("locked", n.Locked), ("coverAt", n.CoverAt), ("folderId", n.FolderId), ("paperSize", n.PaperSize), ("sideways", n.Sideways), ("pageColor", n.PageColor));

    public Task RenameNotebook(long id, string title) => worker.Run(() => db.Run("UPDATE notebooks SET title = $1 WHERE id = $2", title, id));

    public Task DeleteNotebook(long id) => worker.Run(() =>
    {
        var pages = PagesOf(id);
        var sounds = db.Query("SELECT startedAt FROM recordings WHERE notebookId = $1", r => r.GetInt64(0), id);
        db.Transaction(() =>
        {
            db.Run("DELETE FROM recordings WHERE notebookId = $1", id);
            db.Run("DELETE FROM notebooks WHERE id = $1", id);
            foreach (var p in pages) db.Run("DELETE FROM page_links WHERE fromPage = $1 OR toPage = $1", p.Id);
        });
        foreach (var s in sounds) File.Delete(Path.Combine(audio, $"{s}.m4a"));
        foreach (var p in pages) File.Delete(InkFile(p.Id));
        File.Delete(CoverFile(id));
    });

    /// <summary>The notebook's pages; a new notebook gets its first page here.</summary>
    public Task<List<Page>> OpenNotebook(long id) => worker.Run(() =>
    {
        db.Run("UPDATE notebooks SET lastOpenedAt = $1 WHERE id = $2", DateTimeOffset.Now.ToUnixTimeMilliseconds(), id);
        var pages = PagesOf(id);
        return pages.Count > 0 ? pages : [NewPage(id, 0, 0)];
    });

    /// <summary>The first page, for the card view; null for an empty or locked notebook.</summary>
    public Task<(Page Page, PageContent Content)?> FirstPage(Notebook notebook) => worker.Run<(Page, PageContent)?>(() =>
    {
        if (notebook.Locked || PagesOf(notebook.Id).FirstOrDefault() is not { } page) return null;
        try { return (page, LoadNow(page)); } catch (Exception) { return null; }
    });

    public string CoverFile(long id) => Path.Combine(covers, $"{id}.jpg");

    // ---- Pages ----

    private string InkFile(long page) => Path.Combine(ink, $"{page}.ink");

    public Task<Page> AddPage(long notebook, int index, int paper) => worker.Run(() => NewPage(notebook, index, paper));

    private Page NewPage(long notebook, int index, int paper)
    {
        var id = db.Insert("pages", ("id", null), ("notebookId", notebook), ("pageIndex", index), ("recognizedText", ""), ("paper", paper));
        return new Page(id, notebook, index, "", paper);
    }

    public Task SetPaper(long page, int paper) => worker.Run(() => db.Run("UPDATE pages SET paper = $1 WHERE id = $2", paper, page));

    public Task<PageContent> LoadPage(Page page) => worker.Run(() => LoadNow(page));

    private PageContent LoadNow(Page page)
    {
        var content = Read(InkFile(page.Id));
        return content.ReadText == null ? content.WithText(page.Text) : content;
    }

    /// <summary>False when the page could not be saved.</summary>
    public Task<bool> SavePage(long page, PageContent content) => worker.Run(() =>
    {
        var locked = db.Query("SELECT n.locked FROM pages p JOIN notebooks n ON n.id = p.notebookId WHERE p.id = $1", r => r.GetInt64(0) != 0, page);
        if (locked.Count == 0) return true; // deleted meanwhile
        if (!Write(InkFile(page), content, locked[0])) return false;
        db.Transaction(() =>
        {
            db.Run("UPDATE pages SET recognizedText = $1 WHERE id = $2", locked[0] ? "" : content.ReadText ?? "", page);
            db.Run("DELETE FROM page_links WHERE fromPage = $1", page);
            foreach (var m in content.Marks) if (m.IsLink) db.Run("INSERT OR IGNORE INTO page_links(fromPage, toPage) VALUES ($1, $2)", page, m.PageId);
        });
        return true;
    });

    private PageContent Read(string file)
    {
        if (!File.Exists(file)) return PageContent.Empty;
        var bytes = File.ReadAllBytes(file);
        if (IsEncrypted(bytes)) bytes = Vault.Decrypt(bytes.AsSpan(Encrypted.Length));
        return InkCodec.Read(bytes, Unit);
    }

    private static bool IsEncrypted(byte[] bytes) => bytes.Length > Encrypted.Length && bytes.AsSpan(0, Encrypted.Length).SequenceEqual(Encrypted);

    private bool Write(string file, PageContent page, bool encrypt)
    {
        try
        {
            var plain = InkCodec.Write(page);
            SafeFile.Write(file, encrypt ? [.. Encrypted, .. Vault.Encrypt(plain)] : plain);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException) { return false; }
    }

    // ---- Locking ----

    public Task CreatePassword(string password) => worker.Run(() => Vault.Create(password));
    public Task<bool> OpenVault(string password) => worker.Run(() => Vault.Open(password));
    public Task<bool> ChangePassword(string current, string next) => worker.Run(() => Vault.ChangePassword(current, next));
    /// <summary>Waits for saves already asked for, which still need the key.</summary>
    public Task CloseVault() => worker.Run(Vault.Close);

    /// <summary>The vault must be open.</summary>
    public Task SetLocked(long id, bool locked) => worker.Run(() =>
    {
        if (!Vault.IsOpen) throw new InvalidOperationException("Locked");
        // The mark is set before and removed after the pages change, so an interruption leaves pages that Nib still asks the password for.
        if (locked) db.Run("UPDATE notebooks SET locked = 1 WHERE id = $1", id);
        foreach (var page in PagesOf(id))
        {
            var content = LoadNow(page);
            if (!Write(InkFile(page.Id), content, locked)) throw new IOException("A page could not be saved");
            db.Run("UPDATE pages SET recognizedText = $1 WHERE id = $2", locked ? "" : content.ReadText ?? "", page.Id);
        }
        foreach (var s in db.Query("SELECT startedAt FROM recordings WHERE notebookId = $1", r => r.GetInt64(0), id)) SealedAudio.Change(Path.Combine(audio, $"{s}.m4a"), locked, Vault);
        if (!locked) db.Run("UPDATE notebooks SET locked = 0 WHERE id = $1", id);
        // Move the changes out of the database's side file, where old text could remain.
        db.Query("PRAGMA wal_checkpoint(TRUNCATE)", _ => 0);
    });

    // ---- Backup ----

    public bool CanUndoRestore => File.Exists(beforeRestore);

    /// <summary>The list of recordings is always in a backup; sound says if the sound is too.</summary>
    public Task Backup(string file, bool sound = true) => worker.Run(() => BackupNow(file, sound));

    private static readonly (string Name, string Table, string[] Columns)[] Lists =
    [
        ("notebooks", "notebooks", ["id", "title", "createdAt", "lastOpenedAt", "color", "locked?", "coverAt", "folderId", "paperSize", "sideways?", "pageColor"]),
        ("folders", "folders", ["id", "name", "parentId"]),
        ("labels", "labels", ["id", "name", "color"]),
        ("notebookLabels", "notebook_labels", ["notebookId", "labelId"]),
        ("templates", "templates", ["id", "name", "paper", "width"]),
        ("links", "page_links", ["from=fromPage", "to=toPage"]),
        ("recordings", "recordings", ["id", "notebookId", "name", "startedAt", "length"]),
        ("decks", "decks", ["id", "name"]),
        ("cards", "cards", ["id", "deckId", "question", "answer", "drawing", "days", "ease", "dueDay"]),
        ("outlines", "pdf_outlines", ["pdf=pdfKey", "own?", "topics"]),
        ("studyDays", "study_days", ["day", "minutes"]),
        ("exams", "exams", ["id", "name", "day"]),
        ("pages", "pages", ["id", "notebookId", "pageIndex", "text=recognizedText", "paper"])
    ];

    /// <summary>Values that older formats do not have yet.</summary>
    private static readonly Dictionary<string, long> Missing = new() { ["folderId"] = 0, ["paperSize"] = 0, ["sideways"] = 0, ["pageColor"] = -1 };

    private static (string Key, string Column, bool Flag) Name(string c)
    {
        var flag = c.EndsWith('?');
        var parts = c.TrimEnd('?').Split('=');
        return (parts[0], parts[^1], flag);
    }

    private void BackupNow(string file, bool sound)
    {
        // Written beside its final place first: a backup that was cut off never looks like a good one.
        var fresh = file + ".part";
        try
        {
            using (var stream = new FileStream(fresh, FileMode.Create, FileAccess.ReadWrite))
            {
                using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, true))
                {
                    using (var entry = zip.CreateEntry(Manifest).Open())
                    using (var json = new Utf8JsonWriter(entry))
                    {
                        json.WriteStartObject();
                        json.WriteNumber("format", 5);
                        json.WriteNumber("created", DateTimeOffset.Now.ToUnixTimeMilliseconds());
                        json.WriteNumber("unit", (double)Unit);
                        foreach (var (name, table, columns) in Lists)
                        {
                            var names = columns.Select(Name).ToArray();
                            json.WriteStartArray(name);
                            db.Query($"SELECT {string.Join(", ", names.Select(n => n.Column))} FROM {table}", r =>
                            {
                                json.WriteStartObject();
                                for (var i = 0; i < names.Length; i++)
                                {
                                    if (names[i].Flag) json.WriteBoolean(names[i].Key, r.GetInt64(i) != 0);
                                    else if (r.GetFieldType(i) == typeof(string)) json.WriteString(names[i].Key, r.GetString(i));
                                    else if (r.GetFieldType(i) == typeof(double)) json.WriteNumber(names[i].Key, r.GetDouble(i));
                                    else json.WriteNumber(names[i].Key, r.GetInt64(i));
                                }
                                json.WriteEndObject();
                                return 0;
                            });
                            json.WriteEndArray();
                        }
                        json.WriteEndObject();
                    }
                    // Android reads the file from start to end, which does not allow "stored" entries; quick packing is used for sound.
                    void Add(string folder, string pattern, CompressionLevel level)
                    {
                        foreach (var f in Directory.EnumerateFiles(Path.Combine(root, folder), pattern).Where(f => f.EndsWith(pattern[1..])))
                            zip.CreateEntryFromFile(f, $"{folder}/{Path.GetFileName(f)}", level);
                    }
                    Add("ink", "*.ink", CompressionLevel.Optimal);
                    Add("covers", "*.jpg", CompressionLevel.Fastest);
                    if (File.Exists(vaultFile)) zip.CreateEntryFromFile(vaultFile, "vault.json");
                    if (sound) Add("audio", "*.m4a", CompressionLevel.Fastest);
                }
                stream.Flush(true);
            }
            File.Move(fresh, file, true);
        }
        finally { File.Delete(fresh); }
    }

    /// <summary>
    /// Replaces everything in Nib with a backup. The backup is read and checked completely before anything is touched, and
    /// what is here now is kept so it can be undone. soundFolder is where sound may be that is not in the backup itself.
    /// </summary>
    public Task Restore(string file, string? soundFolder = null) =>
        worker.Run(() => RestoreNow(file, [audio, .. SoundFolders(file, soundFolder)]));

    /// <summary>Daily backups keep their recordings in a folder beside them.</summary>
    private static IEnumerable<string> SoundFolders(string file, string? folder) =>
        new[] { folder, Path.GetDirectoryName(Path.GetFullPath(file)) }.OfType<string>().Select(f => Path.Combine(f, "Nib recordings"));

    public Task UndoRestore() => worker.Run(() =>
    {
        var copy = Path.Combine(root, "undo." + BackupEnding);
        File.Copy(beforeRestore, copy, true);
        try { RestoreNow(copy, [audioBefore, audio]); } finally { File.Delete(copy); }
    });

    private void RestoreNow(string file, IReadOnlyList<string> soundIn)
    {
        FinishInterruptedRestore();
        var work = Path.Combine(root, "restoring");
        try
        {
            foreach (var d in Places) Directory.CreateDirectory(Path.Combine(work, d));
            JsonDocument? found = null;
            byte[]? newVault = null;
            try
            {
                using var zip = ZipFile.OpenRead(file);
                foreach (var e in zip.Entries)
                {
                    byte[] All() { using var s = e.Open(); using var m = new MemoryStream(); s.CopyTo(m); return m.ToArray(); }
                    if (e.FullName == Manifest) found = JsonDocument.Parse(All());
                    else if (e.FullName == "vault.json") newVault = All();
                    else if (InkName().IsMatch(e.FullName) || CoverName().IsMatch(e.FullName) || SoundName().IsMatch(e.FullName))
                        e.ExtractToFile(Path.Combine(work, e.FullName.Replace('/', Path.DirectorySeparatorChar)), true);
                }
            }
            catch (Exception e) when (e is InvalidDataException or JsonException) { throw new InvalidDataException("this is not a Nib backup, or the file is damaged"); }
            using var manifest = found ?? throw new InvalidDataException("this is not a Nib backup");
            var top = manifest.RootElement;
            if (top.GetProperty("format").GetInt32() is < 1 or > 5) throw new InvalidDataException("it was made by a newer Nib");
            var newUnit = (float)top.GetProperty("unit").GetDouble();

            // Everything is read and checked first.
            var rows = new List<(string Table, string[] Columns, List<object?[]> Rows)>();
            foreach (var (name, table, columns) in Lists)
            {
                var names = columns.Select(Name).ToArray();
                var list = new List<object?[]>();
                if (top.TryGetProperty(name, out var array)) foreach (var item in array.EnumerateArray())
                {
                    list.Add([.. names.Select(n =>
                    {
                        if (!item.TryGetProperty(n.Key, out var v)) return Missing.TryGetValue(n.Key, out var m) ? (object?)m : throw new InvalidDataException("the file is incomplete");
                        return v.ValueKind switch
                        {
                            JsonValueKind.String => v.GetString(), JsonValueKind.True => 1L, JsonValueKind.False => 0L,
                            _ => n.Column is "width" or "ease" ? v.GetDouble() : v.TryGetInt64(out var l) ? l : (object?)(long)v.GetDouble()
                        };
                    })]);
                }
                // A recording that was never finished has no sound that can be used.
                if (name == "recordings") list.RemoveAll(r => (long)r[4]! <= 0);
                rows.Add((table, [.. names.Select(n => n.Column)], list));
            }
            if (rows[0].Rows.Any(r => (long)r[5]! != 0) && newVault == null) throw new InvalidDataException("the file is incomplete");
            foreach (var f in Directory.EnumerateFiles(Path.Combine(work, "ink")))
            {
                var bytes = File.ReadAllBytes(f);
                if (!IsEncrypted(bytes)) InkCodec.Read(bytes, newUnit);
            }
            foreach (var r in rows.First(x => x.Table == "recordings").Rows)
            {
                var place = Path.Combine(work, "audio", $"{r[3]}.m4a");
                if (!File.Exists(place) && soundIn.Select(d => Path.Combine(d, $"{r[3]}.m4a")).FirstOrDefault(File.Exists) is { } here) File.Copy(here, place);
            }

            BackupNow(Path.Combine(work, "safety"), false);
            if (newVault != null) File.WriteAllBytes(Path.Combine(work, "vault.json"), newVault);
            // The same number is put into the database together with the new notes: it tells whether a restore that was cut off had got that far.
            var number = Random.Shared.Next(1, int.MaxValue);
            File.WriteAllText(Path.Combine(work, "number"), string.Create(CultureInfo.InvariantCulture, $"{number} {newUnit:R}"));

            try
            {
                foreach (var d in Places) Directory.Move(Path.Combine(root, d), Path.Combine(work, "old-" + d));
                foreach (var d in Places) Directory.Move(Path.Combine(work, d), Path.Combine(root, d));
                db.Transaction(() =>
                {
                    db.Run($"PRAGMA application_id = {number}");
                    db.Run("DELETE FROM notebook_labels");
                    db.Run("DELETE FROM pages");
                    foreach (var (_, table, _) in Lists) if (table != "pdf_outlines" || top.TryGetProperty("outlines", out _)) db.Run($"DELETE FROM {table}");
                    // Notebooks and labels come before what belongs to them.
                    foreach (var (table, columns, list) in rows.OrderBy(r => r.Table is "notebook_labels" or "pages"))
                        foreach (var row in list) db.Insert(table, [.. columns.Zip(row)]);
                });
            }
            catch
            {
                PutBack(work);
                throw;
            }
            CompleteRestore(work);
        }
        finally { Discard(work); }
    }

    /// <summary>The notes from before a restore go back to their places.</summary>
    private void PutBack(string work)
    {
        foreach (var d in Places)
        {
            var old = Path.Combine(work, "old-" + d);
            var place = Path.Combine(root, d);
            if (!Directory.Exists(old)) continue;
            if (Directory.Exists(place)) Directory.Move(place, Path.Combine(work, $"half-{d}-{Guid.NewGuid():N}"));
            Directory.Move(old, place);
        }
    }

    /// <summary>Removes the working folder, but never while it still holds the only copy of someone's notes.</summary>
    private static void Discard(string work)
    {
        if (Directory.Exists(work) && !Directory.EnumerateDirectories(work, "old-*").Any()) Directory.Delete(work, true);
    }

    /// <summary>What is left to do once the new notes are in the database. Can be done twice without harm.</summary>
    private void CompleteRestore(string work)
    {
        Vault.Close();
        var fresh = Path.Combine(work, "vault.json");
        if (File.Exists(fresh)) SafeFile.Write(vaultFile, File.ReadAllBytes(fresh)); else File.Delete(vaultFile);
        SetUnit(float.Parse(File.ReadAllText(Path.Combine(work, "number")).Split(' ')[1], CultureInfo.InvariantCulture));
        var safety = Path.Combine(work, "safety");
        if (File.Exists(safety)) File.Move(safety, beforeRestore, true);
        var old = Path.Combine(work, "old-audio");
        if (Directory.Exists(old))
        {
            if (Directory.Exists(audioBefore)) Directory.Delete(audioBefore, true);
            Directory.Move(old, audioBefore);
        }
        // What was in these is in the safety copy.
        foreach (var d in new[] { "old-ink", "old-covers" }) if (Directory.Exists(Path.Combine(work, d))) Directory.Delete(Path.Combine(work, d), true);
    }

    /// <summary>If the laptop switched off in the middle of a restore, it is completed, or the notes from before it are put back.</summary>
    private void FinishInterruptedRestore()
    {
        var work = Path.Combine(root, "restoring");
        if (!Directory.Exists(work)) return;
        var number = Path.Combine(work, "number");
        var reached = db.Query("PRAGMA application_id", r => r.GetInt64(0))[0];
        if (File.Exists(number) && File.ReadAllText(number).Split(' ')[0] == reached.ToString(CultureInfo.InvariantCulture)) CompleteRestore(work);
        else PutBack(work);
        Discard(work);
    }
}
