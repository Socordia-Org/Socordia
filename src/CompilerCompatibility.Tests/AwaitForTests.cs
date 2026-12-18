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
}
