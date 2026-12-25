// Requests run one at a time, on one long-lived thread with a large stack (issues #28 and #32).
//
// WolvenKit's JSON converters recurse once per nested handle (RedClassConverter and
// HandleConverter call each other), so a deep file such as woman_base_deformations.animgraph
// nests about 800 frames. A thread-pool thread's 1.5 MB stack held that only sometimes, and a
// stack overflow ends a .NET process with no way to catch it. The stack is only reserved, not
// committed: memory is used as deep as a call actually goes.
//
// One thread, in the order the requests came (#32): with a thread per request, several clients
// sharing a bridge (REDcode's, used by EDGEfab and others) called it at the same moment as a VS Code
// window loaded, and two requests wrote one collection at once ("Operations that change
// non-concurrent collections must have exclusive access"). WolvenKit's archive manager and hash
// lookups and REDbridge's own caches are not made for writers on several threads. An async method's
// continuation comes back to this queue, so another request may run while one awaits.

using System.Collections.Concurrent;

namespace REDbridge;

public sealed class BigStackContext : SynchronizationContext
{
    /// <summary>The stack of the request thread: 256 MB of address space, committed on use.</summary>
    public const int StackBytes = 256 * 1024 * 1024;

    private readonly BlockingCollection<(SendOrPostCallback Callback, object? State)> _queue = new();

    public BigStackContext()
    {
        new Thread(Run, StackBytes) { IsBackground = true, Name = "request" }.Start();
    }

    private void Run()
    {
        SetSynchronizationContext(this);
        foreach (var (callback, state) in _queue.GetConsumingEnumerable())
        {
            try
            {
                callback(state);
            }
            catch (Exception e)
            {
                // StreamJsonRpc answers a failed request itself; this only keeps the queue alive.
                Console.Error.WriteLine($"request thread: {e}");
            }
        }
    }

    public override void Post(SendOrPostCallback d, object? state) => _queue.Add((d, state));

    public override void Send(SendOrPostCallback d, object? state) => d(state);

    public override SynchronizationContext CreateCopy() => this;
}
