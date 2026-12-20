using System.Collections.Generic;

namespace AsyncFeed;

// A real IAsyncEnumerable from the framework only: three values, each produced after an await.
public static class Feed
{
    // Counts how many enumerators were disposed, so a test can check the loop disposes on every exit path.
    public static int Disposed;

    public static async IAsyncEnumerable<int> Numbers()
    {
        yield return 1;
        await System.Threading.Tasks.Task.Yield();
        yield return 2;
        await System.Threading.Tasks.Task.Yield();
        yield return 3;
    }

    public static IAsyncEnumerable<int> Tracked() => new TrackedSequence(Numbers());

    // Yields one value, then throws, so a test can check the loop disposes when an exception escapes it.
    public static IAsyncEnumerable<int> Faulting() => new TrackedSequence(FaultAfterOne());

    // Yields one value, then observes cancellation, so a test can check the token reaches the producer and the loop
    // disposes when enumeration is canceled.
    public static IAsyncEnumerable<int> Cancellable() => new TrackedSequence(CancelAfterOne());

    private static async IAsyncEnumerable<int> FaultAfterOne()
    {
        yield return 1;
        await System.Threading.Tasks.Task.Yield();
        throw new System.InvalidOperationException("boom");
    }

    private static async IAsyncEnumerable<int> CancelAfterOne(
        [System.Runtime.CompilerServices.EnumeratorCancellation] System.Threading.CancellationToken token = default)
    {
        yield return 1;
        await System.Threading.Tasks.Task.Yield();
        token.ThrowIfCancellationRequested();
        yield return 2;
    }

    private sealed class TrackedSequence(IAsyncEnumerable<int> inner) : IAsyncEnumerable<int>
    {
        public async IAsyncEnumerator<int> GetAsyncEnumerator(System.Threading.CancellationToken cancellationToken = default)
        {
            await using var e = inner.GetAsyncEnumerator(cancellationToken);
            try
            {
                while (await e.MoveNextAsync())
                    yield return e.Current;
            }
            finally
            {
                System.Threading.Interlocked.Increment(ref Disposed);
            }
        }
    }
}
