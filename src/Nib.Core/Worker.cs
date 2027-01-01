using System.Collections.Concurrent;

namespace Nib;

/// <summary>One background thread that does its work in the order it was asked.</summary>
public sealed class Worker : IDisposable
{
    private readonly BlockingCollection<Action> queue = [];
    private readonly Thread thread;

    public Worker(string name)
    {
        thread = new Thread(() => { foreach (var work in queue.GetConsumingEnumerable()) work(); }) { Name = name, IsBackground = true };
        thread.SetApartmentState(ApartmentState.MTA);
        thread.Start();
    }

    public Task<T> Run<T>(Func<T> work)
    {
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        queue.Add(() => { try { done.SetResult(work()); } catch (Exception e) { done.SetException(e); } });
        return done.Task;
    }

    public Task Run(Action work) => Run(() => { work(); return true; });

    /// <summary>Finishes what was asked for, then stops.</summary>
    public void Dispose()
    {
        queue.CompleteAdding();
        thread.Join(TimeSpan.FromSeconds(20));
    }
}
