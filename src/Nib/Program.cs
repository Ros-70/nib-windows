using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;

namespace Nib;

/// <summary>Which Nib this is. Trial builds have their own name, data folder and label, so they never touch real notes.</summary>
public static class Edition
{
#if TRIAL
    public const bool Trial = true;
    public const string Name = "Nib DEBUG";
#else
    public const bool Trial = false;
    public const string Name = "Nib";
#endif
    public static readonly string Version = typeof(Edition).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().First(a => a.Key == "NibVersion").Value!;
    public static string FullVersion => Trial ? Version + " DEBUG" : Version;
    /// <summary>The notes are kept apart from the program, so that an update or removal of the program never touches them.</summary>
    public static readonly string Data = Environment.GetEnvironmentVariable("NIB_DATA") is { Length: > 0 } own ? own
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Name + " notes");
}

public static class Program
{
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern int SetCurrentProcessExplicitAppUserModelID(string id);

    [STAThread]
    public static void Main(string[] args)
    {
        // Windows' own line for comparison runs by itself, set up in the way that is fastest for it.
        var compare = args.Contains("--compare");
        PageSurface.OnlyTrail = args.Contains("--only-trail");
        if (!compare) AppContext.SetSwitch("Switch.System.Windows.Input.Stylus.EnablePointerSupport", true);
        SetCurrentProcessExplicitAppUserModelID(compare ? "Nib.Compare" : Edition.Name.Replace(' ', '.'));

        using var call = new EventWaitHandle(false, EventResetMode.AutoReset, $"Local\\{Edition.Name}-show");
        using var only = new Mutex(true, $"Local\\{Edition.Name}-open", out var first);
        if (!first && !compare) { call.Set(); return; }

        var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
        app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/Theme.xaml") });
        if (compare) { app.Run(new CompareWindow()); return; }

        app.DispatcherUnhandledException += (_, e) => Keep(e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Keep(e.ExceptionObject as Exception);
        NoteStore store;
        try { store = new NoteStore(Edition.Data); }
        catch (Exception e)
        {
            MessageBox.Show($"Nib could not open its notes: {e.Message}\n\nThey are in {Edition.Data}", Edition.Name);
            return;
        }
        // Work that starts while the window is being made has to come back to this thread too.
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(app.Dispatcher));
        var window = new MainWindow(store, new Tools(Path.Combine(Edition.Data, "settings.json")));
        ThreadPool.RegisterWaitForSingleObject(call, (_, _) => app.Dispatcher.BeginInvoke(window.ComeForward), null, -1, false);
        app.Run(window);
        store.Dispose();
    }

    /// <summary>Where the program stopped. Messages are left out, as they could quote a file's name.</summary>
    private static void Keep(Exception? error)
    {
        try
        {
            var lines = new List<string> { $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  Nib {Edition.FullVersion}" };
            for (var e = error; e != null && lines.Count < 200; e = e.InnerException) { lines.Add(e.GetType().FullName!); lines.AddRange((e.StackTrace ?? "").Split('\n').Take(40).Select(l => l.TrimEnd())); }
            File.WriteAllLines(Path.Combine(Edition.Data, "last-crash.txt"), lines);
        }
        catch (Exception) { /* nothing more can be done */ }
    }
}
