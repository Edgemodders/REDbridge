// Every request runs on a thread of its own with a large stack (issue #28).
//
// WolvenKit's JSON converters recurse once per nested handle (RedClassConverter and
// HandleConverter call each other), so a deep file such as woman_base_deformations.animgraph
// nests about 800 frames. A thread-pool thread's 1.5 MB stack held that only sometimes, and a
// stack overflow ends a .NET process with no way to catch it. The stack is only reserved, not
// committed: memory is used as deep as a call actually goes.

namespace REDbridge;

public sealed class BigStackContext : SynchronizationContext
{
    /// <summary>The stack each request's thread gets: 256 MB of address space, committed on use.</summary>
    public const int StackBytes = 256 * 1024 * 1024;

    public override void Post(SendOrPostCallback d, object? state)
    {
        var thread = new Thread(() =>
        {
            SetSynchronizationContext(this);
            d(state);
        }, StackBytes)
        {
            IsBackground = true,
            Name = "request",
        };
        thread.Start();
    }

    public override void Send(SendOrPostCallback d, object? state) => d(state);

    public override SynchronizationContext CreateCopy() => this;
}
