using System.Reflection;
using System.Threading.Tasks;
using Xunit;

namespace CompilerCompatibility.Tests;

// `await for` consumes an asynchronous sequence through the enumerator protocol.
public class AwaitForTests
{
    private static readonly Lazy<Assembly> Compiled = new(() => Assembly.LoadFrom(CompilerRunner.CompileWith(
        [Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "await-for.scs")],
        "--root-namespace", "AwaitForOut")));

    [Fact]
    public void AwaitFor_Compiles()
    {
        Assert.NotNull(CompilerRunner.ProgramGlobals(Compiled.Value));
    }

    // The loop must run the body once per element, in order, and produce the sum of the sequence.
    [Fact]
    public async Task AwaitFor_SumsEveryElement()
    {
        var feed = Assembly.LoadFrom(Path.Combine(AppContext.BaseDirectory, "AsyncFeed.dll"));
        var numbers = feed.GetType("AsyncFeed.Feed")!.GetMethod("Numbers")!.Invoke(null, null);

        var total = CompilerRunner.ProgramGlobals(Compiled.Value)!.GetMethod("total")!;
        var task = (Task<int>)total.Invoke(null, [numbers])!;

        Assert.Equal(6, await task);
    }

    // `break` stops the loop at the first element that matches, so later elements are never added.
    [Fact]
    public async Task AwaitFor_BreakStopsTheLoop()
    {
        var feed = Assembly.LoadFrom(Path.Combine(AppContext.BaseDirectory, "AsyncFeed.dll"));
        var numbers = feed.GetType("AsyncFeed.Feed")!.GetMethod("Numbers")!.Invoke(null, null);

        var firstTwo = CompilerRunner.ProgramGlobals(Compiled.Value)!.GetMethod("firstTwo")!;
        var task = (Task<int>)firstTwo.Invoke(null, [numbers])!;

        Assert.Equal(3, await task);
    }

    // `for await` is accepted as the same loop as `await for`.
    [Fact]
    public async Task AwaitFor_ForAwaitAliasSumsEveryElement()
    {
        var feed = Assembly.LoadFrom(Path.Combine(AppContext.BaseDirectory, "AsyncFeed.dll"));
        var numbers = feed.GetType("AsyncFeed.Feed")!.GetMethod("Numbers")!.Invoke(null, null);

        var total = CompilerRunner.ProgramGlobals(Compiled.Value)!.GetMethod("aliasTotal")!;
        var task = (Task<int>)total.Invoke(null, [numbers])!;

        Assert.Equal(6, await task);
    }

    // A loop that reaches the end of the sequence disposes the enumerator exactly once.
    [Fact]
    public async Task AwaitFor_DisposesEnumeratorOnNormalEnd()
    {
        var feed = Assembly.LoadFrom(Path.Combine(AppContext.BaseDirectory, "AsyncFeed.dll"));
        var feedType = feed.GetType("AsyncFeed.Feed")!;
        var tracked = feedType.GetMethod("Tracked")!.Invoke(null, null);
        var disposedField = feedType.GetField("Disposed")!;
        var before = (int)disposedField.GetValue(null)!;

        var total = CompilerRunner.ProgramGlobals(Compiled.Value)!.GetMethod("total")!;
        var result = await (Task<int>)total.Invoke(null, [tracked])!;

        Assert.Equal(6, result);
        Assert.Equal(before + 1, (int)disposedField.GetValue(null)!);
    }

    // The enumerator is disposed when the loop leaves early through `break`, not only at a normal end.
    [Fact]
    public async Task AwaitFor_DisposesEnumeratorOnBreak()
    {
        var feed = Assembly.LoadFrom(Path.Combine(AppContext.BaseDirectory, "AsyncFeed.dll"));
        var feedType = feed.GetType("AsyncFeed.Feed")!;
        var tracked = feedType.GetMethod("Tracked")!.Invoke(null, null);
        var disposedField = feedType.GetField("Disposed")!;
        var before = (int)disposedField.GetValue(null)!;

        var firstTwo = CompilerRunner.ProgramGlobals(Compiled.Value)!.GetMethod("firstTwo")!;
        await (Task<int>)firstTwo.Invoke(null, [tracked])!;

        Assert.Equal(before + 1, (int)disposedField.GetValue(null)!);
    }

    // A `return` inside the loop also leaves through the try, so the enumerator is disposed there too.
    [Fact]
    public async Task AwaitFor_DisposesEnumeratorOnReturn()
    {
        var feed = Assembly.LoadFrom(Path.Combine(AppContext.BaseDirectory, "AsyncFeed.dll"));
        var feedType = feed.GetType("AsyncFeed.Feed")!;
        var tracked = feedType.GetMethod("Tracked")!.Invoke(null, null);
        var disposedField = feedType.GetField("Disposed")!;
        var before = (int)disposedField.GetValue(null)!;

        var returnEarly = CompilerRunner.ProgramGlobals(Compiled.Value)!.GetMethod("returnEarly")!;
        var result = await (Task<int>)returnEarly.Invoke(null, [tracked])!;

        Assert.Equal(2, result);
        Assert.Equal(before + 1, (int)disposedField.GetValue(null)!);
    }

    // An exception raised by the sequence propagates out of the loop, and the enumerator is still disposed.
    [Fact]
    public async Task AwaitFor_DisposesEnumeratorOnException()
    {
        var feed = Assembly.LoadFrom(Path.Combine(AppContext.BaseDirectory, "AsyncFeed.dll"));
        var feedType = feed.GetType("AsyncFeed.Feed")!;
        var faulting = feedType.GetMethod("Faulting")!.Invoke(null, null);
        var disposedField = feedType.GetField("Disposed")!;
        var before = (int)disposedField.GetValue(null)!;

        var sumUntilFault = CompilerRunner.ProgramGlobals(Compiled.Value)!.GetMethod("sumUntilFault")!;
        var task = (Task<int>)sumUntilFault.Invoke(null, [faulting])!;

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => task);
        Assert.Equal("boom", ex.Message);
        Assert.Equal(before + 1, (int)disposedField.GetValue(null)!);
    }

    // A token passed through WithCancellation reaches the producer, and cancellation still disposes exactly once.
    [Fact]
    public async Task AwaitFor_WithCancellation_CancelsAndDisposesOnce()
    {
        var feed = Assembly.LoadFrom(Path.Combine(AppContext.BaseDirectory, "AsyncFeed.dll"));
        var feedType = feed.GetType("AsyncFeed.Feed")!;
        var cancellable = feedType.GetMethod("Cancellable")!.Invoke(null, null);
        var disposedField = feedType.GetField("Disposed")!;
        var before = (int)disposedField.GetValue(null)!;
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var sumCancelable = CompilerRunner.ProgramGlobals(Compiled.Value)!.GetMethod("sumCancelable")!;
        var task = (Task<int>)sumCancelable.Invoke(null, [cancellable, cts.Token])!;

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
        Assert.True(task.IsCanceled);
        Assert.Equal(before + 1, (int)disposedField.GetValue(null)!);
    }

    [Fact]
    public void AwaitFor_OutsideAsync_IsRejected()
    {
        var message = CompileError("await-for-outside-async.scs");

        Assert.Contains("'await' can only be used inside an async function", message);
    }

    [Fact]
    public void AwaitFor_NonAsyncSource_IsRejected()
    {
        var message = CompileError("await-for-non-async-source.scs");

        Assert.Contains("'Int32' cannot be asynchronously iterated: it has no GetAsyncEnumerator method", message);
    }

    [Fact]
    public void AwaitFor_SyncEnumerableSource_IsRejected()
    {
        var message = CompileError("await-for-sync-source.scs");

        Assert.Contains(
            "'IEnumerable`1' cannot be asynchronously iterated: it has no GetAsyncEnumerator method", message);
    }

    private static string CompileError(string fixture)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => CompilerRunner.CompileWith(
            [Path.Combine(AppContext.BaseDirectory, "Fixtures", "Errors", fixture)]));
        return ex.Message;
    }
}
