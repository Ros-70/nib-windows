using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using Nib;
using Xunit;

namespace Nib.Tests;

/// <summary>Saving, locking and backups, with the cases of the Android StoreTest and more about Android's files.</summary>
public sealed class StoreTests : IDisposable
{
    private readonly string place = Directory.CreateTempSubdirectory("nib-test").FullName;
    private string At(string name) => Path.Combine(place, name);
    public void Dispose() => Directory.Delete(place, true);
    private static readonly string Android = Path.Combine(AppContext.BaseDirectory, "Data", "android.nibbackup");

    private static PageContent Typed(string text) => new([], [new TypedText(text, 50f, 0, 80f, 90f, 900f, false)], [], text);

    [Fact] public void PasswordProtectsAndCanBeChanged()
    {
        var vault = new Vault(At("vault.json"));
        vault.Create("first one");
        var secret = vault.Encrypt("hello"u8.ToArray());
        Assert.False(vault.ChangePassword("wrong", "second"));
        Assert.True(vault.ChangePassword("first one", "second"));
        var again = new Vault(At("vault.json"));
        Assert.False(again.Open("first one"));
        Assert.True(again.Open("second"));
        Assert.Equal("hello"u8.ToArray(), again.Decrypt(secret));
    }

    [Fact] public async Task LockedPagesAreUnreadableAndBackupsComeBack()
    {
        using var store = new NoteStore(At("nib"));
        await store.CreatePassword("nibtest");
        var id = await store.CreateNotebook("Secret");
        var page = (await store.OpenNotebook(id))[0];
        Assert.True(await store.SavePage(page.Id, Typed("PLAINWORD")));
        var file = At($"nib/ink/{page.Id}.ink");
        bool OnDisk() => Encoding.Latin1.GetString(File.ReadAllBytes(file)).Contains("PLAINWORD");
        Assert.True(OnDisk());
        await store.SetLocked(id, true);
        Assert.False(OnDisk());
        foreach (var f in Directory.GetFiles(At("nib"), "nib.db*"))
        {
            using var s = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var m = new MemoryStream();
            s.CopyTo(m);
            Assert.DoesNotContain("PLAINWORD", Encoding.Latin1.GetString(m.ToArray()));
        }

        var before = await store.Notebooks();
        await store.Backup(At("a.nibbackup"));
        await store.DeleteNotebook(id);
        var extra = await store.CreateNotebook("Made after the backup");
        File.WriteAllText(At("rubbish"), "rubbish");
        await Assert.ThrowsAsync<InvalidDataException>(() => store.Restore(At("rubbish")));
        Assert.NotNull(await store.Find(extra));

        await store.Restore(At("a.nibbackup"));
        Assert.Equal(before, await store.Notebooks());
        await Assert.ThrowsAnyAsync<Exception>(() => store.LoadPage(page)); // locked after a restore
        Assert.False(await store.OpenVault("wrong"));
        Assert.True(await store.OpenVault("nibtest"));
        Assert.Equal("PLAINWORD", (await store.LoadPage(page)).Texts[0].Text);
        await store.SetLocked(id, false);
        Assert.True(OnDisk());

        await store.UndoRestore();
        Assert.NotNull(await store.Find(extra));
        Assert.Null(await store.Find(id));
    }

    [Fact] public async Task ABackupFromTheAndroidAppIsRestored()
    {
        using var store = new NoteStore(At("nib"));
        await store.CreateNotebook("Old");
        await store.Restore(Android);
        var notebook = Assert.Single(await store.Notebooks());
        Assert.Equal("Trial", notebook.Title);
        var pages = await store.OpenNotebook(notebook.Id);
        Assert.Equal([0, 2, 2], pages.Select(p => p.Paper));
        Assert.Equal("HELL\nTEN\n-\nMINT", (await store.LoadPage(pages[0])).ReadText);
        Assert.Equal(["Approved", "Request"], (await store.LoadPage(pages[2])).Texts.Select(t => t.Text).Order());
        Assert.Contains((await store.LoadPage(pages[2])).Strokes, s => s.Kind == Kind.Rectangle);
        // Writing on a PDF came along too, and every page is written back byte for byte.
        using var zip = ZipFile.OpenRead(Android);
        foreach (var e in zip.Entries.Where(e => e.FullName.EndsWith(".ink")))
        {
            using var m = new MemoryStream();
            using (var s = e.Open()) s.CopyTo(m);
            Assert.Equal(m.ToArray(), InkCodec.Write(InkCodec.Read(m.ToArray(), 2f)));
            Assert.True(File.Exists(At("nib/" + e.FullName)));
        }
    }

    /// <summary>A backup as Nib 2 to 4.5 made them, with everything that format had.</summary>
    private string Made(int format)
    {
        var json = new JsonObject
        {
            ["format"] = format, ["created"] = 1, ["unit"] = 2.5,
            ["notebooks"] = new JsonArray(Extend(new JsonObject { ["id"] = 7, ["title"] = "Biology", ["createdAt"] = 1, ["lastOpenedAt"] = 2, ["color"] = 3, ["locked"] = false, ["coverAt"] = 5 },
                format >= 2, ("folderId", 4), ("paperSize", 2), ("sideways", true), ("pageColor", -1800))),
            ["pages"] = new JsonArray(new JsonObject { ["id"] = 9, ["notebookId"] = 7, ["pageIndex"] = 0, ["text"] = "cells", ["paper"] = 1 })
        };
        if (format >= 2)
        {
            json["folders"] = new JsonArray(new JsonObject { ["id"] = 4, ["name"] = "Exams", ["parentId"] = 0 });
            json["labels"] = new JsonArray(new JsonObject { ["id"] = 6, ["name"] = "Urgent", ["color"] = -5 });
            json["notebookLabels"] = new JsonArray(new JsonObject { ["notebookId"] = 7, ["labelId"] = 6 });
        }
        if (format >= 3)
        {
            json["templates"] = new JsonArray(new JsonObject { ["id"] = 2, ["name"] = "Mine", ["paper"] = 0, ["width"] = 2500.5 });
            json["links"] = new JsonArray(new JsonObject { ["from"] = 9, ["to"] = 9 });
        }
        if (format >= 4)
        {
            json["recordings"] = new JsonArray(new JsonObject { ["id"] = 1, ["notebookId"] = 7, ["name"] = "Lecture", ["startedAt"] = 1798794000000, ["length"] = 3000 },
                new JsonObject { ["id"] = 2, ["notebookId"] = 7, ["name"] = "Cut off", ["startedAt"] = 1798795000000, ["length"] = 0 });
            json["decks"] = new JsonArray(new JsonObject { ["id"] = 3, ["name"] = "Cells" });
            json["cards"] = new JsonArray(new JsonObject { ["id"] = 5, ["deckId"] = 3, ["question"] = "Q “1”", ["answer"] = "A\n2", ["drawing"] = 2, ["days"] = 4, ["ease"] = 2.299999952316284, ["dueDay"] = 20820 });
            json["studyDays"] = new JsonArray(new JsonObject { ["day"] = 20819, ["minutes"] = 50 });
            json["exams"] = new JsonArray(new JsonObject { ["id"] = 1, ["name"] = "Physics", ["day"] = 20900 });
        }
        if (format >= 5) json["outlines"] = new JsonArray(new JsonObject { ["pdf"] = "abc", ["own"] = true, ["topics"] = "[]" });
        var file = At($"format{format}.nibbackup");
        using var zip = ZipFile.Open(file, ZipArchiveMode.Create);
        void Add(string name, byte[] data) { using var s = zip.CreateEntry(name).Open(); s.Write(data); }
        Add("nib.json", Encoding.UTF8.GetBytes(json.ToJsonString()));
        Add("ink/9.ink", InkCodec.Write(Typed("cells")));
        Add("covers/7.jpg", [1, 2, 3]);
        Add("../outside.txt", [1]);
        if (format >= 4) Add("audio/1798794000000.m4a", [.. Enumerable.Range(0, 5000).Select(i => (byte)(i * 7))]);
        return file;
    }
    private static JsonObject Extend(JsonObject o, bool when, params (string, JsonNode)[] more) { if (when) foreach (var (k, v) in more) o[k] = v; return o; }

    [Theory] [InlineData(1)] [InlineData(2)] [InlineData(3)] [InlineData(4)] [InlineData(5)]
    public async Task EveryFormatIsRestoredAndBackedUpCompletely(int format)
    {
        using var store = new NoteStore(At("nib"));
        await store.Restore(Made(format));
        Assert.Equal(2.5f, store.Unit);
        Assert.False(File.Exists(At("outside.txt")) || File.Exists(At("nib/outside.txt")));
        var notebook = Assert.Single(await store.Notebooks());
        Assert.Equal(format >= 2 ? (4L, 2, true, -1800) : (0L, 0, false, -1), (notebook.FolderId, notebook.PaperSize, notebook.Sideways, notebook.PageColor));

        await store.Backup(At("back.nibbackup"));
        static (JsonObject, Dictionary<string, byte[]>) Open(string file)
        {
            using var zip = ZipFile.OpenRead(file);
            var all = zip.Entries.ToDictionary(e => e.FullName, e => { using var s = e.Open(); using var m = new MemoryStream(); s.CopyTo(m); return m.ToArray(); });
            return ((JsonObject)JsonNode.Parse(all["nib.json"])!, all);
        }
        var (was, files) = Open(Made5(format));
        var (now, filesNow) = Open(At("back.nibbackup"));
        Assert.Equal(5, (int)now["format"]!);
        foreach (var (key, value) in was)
        {
            if (key is "format" or "created") continue;
            var expected = value!.DeepClone();
            if (key == "recordings") ((JsonArray)expected).RemoveAt(1); // it had no sound
            if (key == "notebooks" && format == 1) Extend((JsonObject)expected[0]!, true, ("folderId", 0), ("paperSize", 0), ("sideways", false), ("pageColor", -1));
            Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected.ToJsonString()), JsonNode.Parse(now[key]!.ToJsonString())), $"{key}: {expected} became {now[key]}");
        }
        // Android needs every list to be there.
        foreach (var key in new[] { "folders", "labels", "notebookLabels", "templates", "links", "recordings", "decks", "cards", "outlines", "studyDays", "exams" }) Assert.IsType<JsonArray>(now[key]);
        foreach (var (name, data) in files) if (name != "nib.json" && !name.StartsWith("..")) Assert.Equal(data, filesNow[name]);
        CanBeReadFromStartToEnd(At("back.nibbackup"));
    }
    private string Made5(int format) { var f = At($"format{format}.nibbackup"); return f; }

    /// <summary>Android reads a backup as a stream: a part without its size in front is allowed only when it is packed.</summary>
    private static void CanBeReadFromStartToEnd(string file)
    {
        var b = File.ReadAllBytes(file);
        for (var at = 0; at + 30 < b.Length && BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(at)) == 0x04034B50;)
        {
            var flags = BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(at + 6));
            var method = BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(at + 8));
            Assert.True((flags & 8) == 0 || method == 8, "an entry that Android cannot read");
            Assert.Equal(0, flags & 8);
            at += 30 + BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(at + 26)) + BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(at + 28)) + (int)BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(at + 18));
        }
    }

    [Fact] public async Task ANewerOrDamagedBackupChangesNothing()
    {
        using var store = new NoteStore(At("nib"));
        var id = await store.CreateNotebook("Mine");
        var good = Made(5);
        foreach (var (name, change) in new (string, Action<ZipArchive>)[]
        {
            ("newer", z => { z.GetEntry("nib.json")!.Delete(); using var s = z.CreateEntry("nib.json").Open(); s.Write("{\"format\":6,\"unit\":2}"u8); }),
            ("broken page", z => { z.GetEntry("ink/9.ink")!.Delete(); using var s = z.CreateEntry("ink/9.ink").Open(); s.Write([0, 0, 0, 5, 0, 0]); }),
            ("no list", z => z.GetEntry("nib.json")!.Delete())
        })
        {
            File.Copy(good, At(name), true);
            using (var z = ZipFile.Open(At(name), ZipArchiveMode.Update)) change(z);
            await Assert.ThrowsAsync<InvalidDataException>(() => store.Restore(At(name)));
            Assert.Equal("Mine", (await store.Find(id))!.Title);
            Assert.False(Directory.Exists(At("nib/restoring")));
        }
    }

    [Fact] public async Task ARestoreThatIsBlockedOrCutOffLosesNothing()
    {
        long id, page;
        var good = Made(5);
        using (var store = new NoteStore(At("nib")))
        {
            id = await store.CreateNotebook("Mine");
            page = (await store.OpenNotebook(id))[0].Id;
            await store.SavePage(page, Typed("keep me"));
            // Another program has a file open, so the folder cannot be moved.
            File.WriteAllBytes(At("nib/covers/1.jpg"), [1]);
            using (new FileStream(At("nib/covers/1.jpg"), FileMode.Open, FileAccess.Read, FileShare.None)) await Assert.ThrowsAnyAsync<IOException>(() => store.Restore(good));
            Assert.Equal("keep me", (await store.LoadPage(new Page(page, id, 0, "", 0))).ReadText);
        }
        // The laptop switched off after the notes had been moved away, before the new ones were in the database.
        Directory.CreateDirectory(At("nib/restoring"));
        Directory.Move(At("nib/ink"), At("nib/restoring/old-ink"));
        Directory.CreateDirectory(At("nib/ink"));
        File.WriteAllText(At("nib/ink/99.ink"), "half");
        File.WriteAllText(At("nib/restoring/number"), "12345 2");
        using (var store = new NoteStore(At("nib")))
        {
            Assert.Equal("keep me", (await store.LoadPage(new Page(page, id, 0, "", 0))).ReadText);
            Assert.False(Directory.Exists(At("nib/restoring")) || File.Exists(At("nib/ink/99.ink")));
        }
    }

    [Fact] public async Task LockedSoundCanBeOpenedAgain()
    {
        using var store = new NoteStore(At("nib"));
        await store.Restore(Made(4));
        await store.CreatePassword("nibtest");
        var file = At("nib/audio/1798794000000.m4a");
        var sound = File.ReadAllBytes(file);
        await store.SetLocked(7, true);
        Assert.True(SealedAudio.IsSealed(file));
        await store.SetLocked(7, false);
        Assert.Equal(sound, File.ReadAllBytes(file));
    }

    [Fact] public async Task NotesAreStillThereAfterStartingAgain()
    {
        using (var store = new NoteStore(At("nib")))
        {
            var id = await store.CreateNotebook("Kept", 0, PaperSize.A5, true, -5);
            _ = store.SavePage((await store.OpenNotebook(id))[0].Id, Typed("saved while closing"));
        }
        using var again = new NoteStore(At("nib"));
        var n = Assert.Single(await again.Notebooks());
        Assert.Equal(("Kept", PaperSize.A5, true, -5), (n.Title, n.Look.Size, n.Look.Sideways, n.Look.Color));
        Assert.Equal("saved while closing", (await again.LoadPage((await again.OpenNotebook(n.Id))[0])).ReadText);
    }
}
