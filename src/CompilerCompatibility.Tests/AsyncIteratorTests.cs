using System.Reflection;
using System.Runtime.CompilerServices;
using Xunit;

namespace CompilerCompatibility.Tests;

// Async iterators: `async func` with `yield return` produces IAsyncEnumerable<T>/IAsyncEnumerator<T>.
public class AsyncIteratorTests
{
    private static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", name);
    private static string ErrorFixture(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", "Errors", name);

    private static readonly Lazy<(Type Globals, Assembly Assembly)> Compiled = new(() =>
    {
        var ns = $"AsyncIteratorOut{Guid.NewGuid():N}";
        var dll = CompilerRunner.CompileWith([Fixture("async-iterator.scs")], "--root-namespace", ns);
        var assembly = Assembly.LoadFrom(dll);
        return (assembly.GetType($"{ns}.Globals")!, assembly);
    });

    private static async Task<List<T>> ToListAsync<T>(IAsyncEnumerable<T> source)
    {
        var values = new List<T>();
        await foreach (var value in source) {
            values.Add(value);
        }

        return values;
    }

    [Fact]
    public async Task AsyncIterator_YieldsValuesInOrder()
    {
        var (globals, _) = Compiled.Value;

        var values = await ToListAsync((IAsyncEnumerable<int>)globals.GetMethod("numbers")!.Invoke(null, null)!);

        Assert.Equal([1, 2, 3], values);
    }

    [Fact]
    public async Task AsyncIterator_WithEnumeratorReturnType_SupportsManualMoveNextAsync()
    {
        var (globals, _) = Compiled.Value;

        var enumerator = (IAsyncEnumerator<int>)globals.GetMethod("fromTo")!.Invoke(null, [5, 3])!;
        try {
            Assert.True(await enumerator.MoveNextAsync());
            Assert.Equal(5, enumerator.Current);
            Assert.True(await enumerator.MoveNextAsync());
            Assert.Equal(6, enumerator.Current);
            Assert.True(await enumerator.MoveNextAsync());
            Assert.Equal(7, enumerator.Current);
            Assert.False(await enumerator.MoveNextAsync());
        }
        finally {
            await enumerator.DisposeAsync();
        }
    }

    [Fact]
    public async Task AsyncIterator_WithAwaitBetweenYields_ResumesCorrectly()
    {
        var (globals, _) = Compiled.Value;

        var values = await ToListAsync((IAsyncEnumerable<int>)globals.GetMethod("delayed")!.Invoke(null, null)!);

        Assert.Equal([10, 20], values);
    }

    [Fact]
    public async Task AsyncIterator_YieldBreakStopsEnumeration()
    {
        var (globals, _) = Compiled.Value;

        var values = await ToListAsync((IAsyncEnumerable<int>)globals.GetMethod("withBreak")!.Invoke(null, null)!);

        Assert.Equal([10, 20], values);
    }

    [Fact]
    public async Task AsyncIterator_StringElements()
    {
        var (globals, _) = Compiled.Value;

        var values = await ToListAsync((IAsyncEnumerable<string>)globals.GetMethod("words")!.Invoke(null, null)!);

        Assert.Equal(["a", "b"], values);
    }

    [Fact]
    public async Task AsyncIterator_BodyDoesNotRunUntilEnumerated()
    {
        var (globals, _) = Compiled.Value;
        var startedCount = globals.GetMethod("startedCount")!;
        var bumpOnStart = globals.GetMethod("bumpOnStart")!;

        var before = (int)startedCount.Invoke(null, null)!;

        var enumerable = (IAsyncEnumerable<int>)bumpOnStart.Invoke(null, null)!;
        Assert.Equal(before, startedCount.Invoke(null, null));

        Assert.Equal([before + 1], await ToListAsync(enumerable));
        Assert.Equal(before + 1, startedCount.Invoke(null, null));
    }

    [Fact]
    public async Task AsyncIterator_EachEnumerationStartsFresh()
    {
        var (globals, _) = Compiled.Value;
        var method = globals.GetMethod("numbers")!;

        var first = await ToListAsync((IAsyncEnumerable<int>)method.Invoke(null, null)!);
        var second = await ToListAsync((IAsyncEnumerable<int>)method.Invoke(null, null)!);

        Assert.Equal([1, 2, 3], first);
        Assert.Equal([1, 2, 3], second);
    }

    [Fact]
    public async Task AsyncIterator_CanConsumeAnotherAsyncIteratorWithAwaitFor()
    {
        var (globals, _) = Compiled.Value;

        var values = await ToListAsync((IAsyncEnumerable<int>)globals.GetMethod("consuming")!.Invoke(null, null)!);

        Assert.Equal([6], values);
    }

    [Fact]
    public async Task AsyncIterator_ExceptionInBodyPropagates()
    {
        var (globals, _) = Compiled.Value;

        var enumerator = ((IAsyncEnumerable<int>)globals.GetMethod("throwing")!.Invoke(null, null)!)
            .GetAsyncEnumerator();
        try {
            Assert.True(await enumerator.MoveNextAsync());
            Assert.Equal(1, enumerator.Current);

            var ex = await Assert.ThrowsAnyAsync<Exception>(async () => await enumerator.MoveNextAsync());
            Assert.Contains("async iterator failed", ex.Message);
        }
        finally {
            await enumerator.DisposeAsync();
        }
    }

    [Fact]
    public async Task AsyncIterator_NestedLoops()
    {
        var (globals, _) = Compiled.Value;

        var values = await ToListAsync(
            (IAsyncEnumerable<int>)globals.GetMethod("pairs")!.Invoke(null, [1, 2])!);

        Assert.Equal([0, 1, 2, 10, 11, 12], values);
    }

    // A Socordia async iterator can `await for` over a C#-produced sequence (AsyncFeed.Numbers) and yield a result.
    [Fact]
    public async Task AsyncIterator_ConsumesCSharpAsyncSequence()
    {
        var (globals, _) = Compiled.Value;
        var feed = Assembly.LoadFrom(Path.Combine(AppContext.BaseDirectory, "AsyncFeed.dll"));
        var numbers = feed.GetType("AsyncFeed.Feed")!.GetMethod("Numbers")!.Invoke(null, null);

        var values = await ToListAsync(
            (IAsyncEnumerable<int>)globals.GetMethod("totalOf")!.Invoke(null, [numbers])!);

        Assert.Equal([6], values);
    }

    // Passing a token through WithCancellation reaches GetAsyncEnumerator(CancellationToken) on the state machine.
    [Fact]
    public async Task AsyncIterator_WithCancellation_StillEnumerates()
    {
        var (globals, _) = Compiled.Value;

        var enumerable = (IAsyncEnumerable<int>)globals.GetMethod("numbers")!.Invoke(null, null)!;
        using var cts = new CancellationTokenSource();

        var values = new List<int>();
        await foreach (var value in enumerable.WithCancellation(cts.Token)) {
            values.Add(value);
        }

        Assert.Equal([1, 2, 3], values);
    }

    private static (Assembly Assembly, Type Globals) CompileFeature(string fixture)
    {
        var ns = $"AsyncIteratorOut{Guid.NewGuid():N}";
        var dll = CompilerRunner.CompileWith([Fixture(fixture)], "--root-namespace", ns);
        var assembly = Assembly.LoadFrom(dll);
        return (assembly, assembly.GetType($"{ns}.Globals")!);
    }

    private static string CompileError(string fixture, params string[] arguments)
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            CompilerRunner.CompileWith([ErrorFixture(fixture)], arguments));
        return ex.Message;
    }

    [Fact]
    public async Task AsyncIterator_InInstanceMethod_CapturesReceiverAndMutatesFields()
    {
        var (assembly, _) = CompileFeature("async-iterator-instance.scs");
        var counterType = assembly.GetTypes().Single(type => type.Name == "Counter");
        var counter = Activator.CreateInstance(counterType, 10)!;
        var countdown = counterType.GetMethod("countdown")!;
        var current = counterType.GetMethod("Current")!;

        var first = await ToListAsync((IAsyncEnumerable<int>)countdown.Invoke(counter, [3])!);
        Assert.Equal([10, 11, 12], first);
        Assert.Equal(13, current.Invoke(counter, null));

        // Each enumeration captures the receiver as it is then, and the body does not run until it is enumerated.
        var second = (IAsyncEnumerable<int>)countdown.Invoke(counter, [2])!;
        Assert.Equal(13, current.Invoke(counter, null));
        Assert.Equal([13, 14], await ToListAsync(second));
        Assert.Equal(15, current.Invoke(counter, null));
    }

    [Fact]
    public async Task AsyncIterator_InInstanceMethod_CanCallInstanceAndStaticMembers()
    {
        var (assembly, _) = CompileFeature("async-iterator-instance.scs");
        var counterType = assembly.GetTypes().Single(type => type.Name == "Counter");
        var counter = Activator.CreateInstance(counterType, 7)!;

        var values = await ToListAsync(
            (IAsyncEnumerable<int>)counterType.GetMethod("withCalls")!.Invoke(counter, null)!);

        Assert.Equal([7, 8, 108], values);
    }

    [Fact]
    public async Task AsyncIterator_InStructInstanceMethod_MutatesCapturedCopy()
    {
        var (assembly, _) = CompileFeature("async-iterator-instance.scs");
        var pointType = assembly.GetTypes().Single(type => type.Name == "Point");
        var point = Activator.CreateInstance(pointType, 5)!;

        // The receiver is held as a copy in the state machine, mutated across a real suspension. Force a collection
        // while the awaited operation is pending so a stale interior pointer into the state machine would surface.
        var enumerator = ((IAsyncEnumerable<int>)pointType.GetMethod("values")!.Invoke(point, null)!)
            .GetAsyncEnumerator();
        try {
            Assert.True(await enumerator.MoveNextAsync());
            Assert.Equal(5, enumerator.Current);

            var pending = enumerator.MoveNextAsync().AsTask();
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            Assert.True(await pending);
            Assert.Equal(15, enumerator.Current);

            Assert.False(await enumerator.MoveNextAsync());
        }
        finally {
            await enumerator.DisposeAsync();
        }
    }

    [Fact]
    public async Task AsyncIterator_InGenericFunction_UsesClosedTypeArguments()
    {
        var (_, globals) = CompileFeature("async-iterator-generic.scs");
        var method = globals.GetMethod("repeated")!;

        var strings = await ToListAsync((IAsyncEnumerable<string>)method.MakeGenericMethod(typeof(string))
            .Invoke(null, ["x", 3])!);
        var numbers = await ToListAsync((IAsyncEnumerable<int>)method.MakeGenericMethod(typeof(int))
            .Invoke(null, [7, 2])!);

        Assert.Equal(["x", "x", "x"], strings);
        Assert.Equal([7, 7], numbers);
    }

    [Fact]
    public async Task AsyncIterator_InGenericFunction_PreservesOrMapsConstraints()
    {
        var (assembly, globals) = CompileFeature("async-iterator-generic.scs");
        var taggedType = assembly.GetTypes().Single(type => type.Name == "Tagged");
        var tagged = Activator.CreateInstance(taggedType)!;
        var method = globals.GetMethod("constrained")!.MakeGenericMethod(taggedType);

        var values = await ToListAsync((IAsyncEnumerable<object>)method.Invoke(null, [tagged])!);

        Assert.Single(values);
        Assert.Same(tagged, values[0]);
    }

    [Fact]
    public async Task AsyncIterator_InGenericClass_IteratesFieldsAndParameters()
    {
        var (assembly, _) = CompileFeature("async-iterator-generic.scs");
        var boxDefinition = assembly.GetTypes().Single(type => type.Name == "Box`1");
        var boxType = boxDefinition.MakeGenericType(typeof(int));
        var box = Activator.CreateInstance(boxType, 10)!;

        var values = await ToListAsync((IAsyncEnumerable<int>)boxType.GetMethod("values")!.Invoke(box, null)!);
        var pair = await ToListAsync((IAsyncEnumerable<int>)boxType.GetMethod("pair")!.Invoke(box, [20])!);

        Assert.Equal([10], values);
        Assert.Equal([10, 20], pair);
    }

    [Fact]
    public async Task AsyncIterator_GenericMethodInsideGenericClass_CombinesBothTypeParameters()
    {
        var (assembly, _) = CompileFeature("async-iterator-generic.scs");
        var boxDefinition = assembly.GetTypes().Single(type => type.Name == "Box`1");
        var boxType = boxDefinition.MakeGenericType(typeof(int));
        var box = Activator.CreateInstance(boxType, 10)!;
        var copies = boxType.GetMethod("copies")!.MakeGenericMethod(typeof(string));

        var values = await ToListAsync((IAsyncEnumerable<string>)copies.Invoke(box, ["a"])!);

        Assert.Equal(["a", "a"], values);
    }

    [Fact]
    public async Task AsyncIterator_EnumeratorCancellation_BindsTokenFromWithCancellation()
    {
        var (globals, _) = Compiled.Value;
        var method = globals.GetMethod("tokenState")!;
        Assert.NotNull(method.GetParameters()[0].GetCustomAttribute<EnumeratorCancellationAttribute>());

        using var cts = new CancellationTokenSource();
        cts.Cancel();

        // An explicit argument is kept when the consumer passes no token through WithCancellation.
        var explicitToken = (IAsyncEnumerable<int>)method.Invoke(null, [cts.Token])!;
        Assert.Equal([1], await ToListAsync(explicitToken));

        // A non-default token from WithCancellation replaces the argument.
        var provided = (IAsyncEnumerable<int>)method.Invoke(null, [CancellationToken.None])!;
        var providedValues = new List<int>();
        await foreach (var value in provided.WithCancellation(cts.Token)) {
            providedValues.Add(value);
        }

        Assert.Equal([1], providedValues);
    }

    [Fact]
    public async Task AsyncIterator_EnumeratorCancellation_ObservesCancellationDuringEnumeration()
    {
        var (globals, _) = Compiled.Value;
        var enumerable = (IAsyncEnumerable<int>)globals.GetMethod("tokenAware")!
            .Invoke(null, [CancellationToken.None])!;
        using var cts = new CancellationTokenSource();

        var enumerator = enumerable.WithCancellation(cts.Token).GetAsyncEnumerator();
        try {
            Assert.True(await enumerator.MoveNextAsync());
            Assert.Equal(1, enumerator.Current);

            cts.Cancel();
            Assert.True(await enumerator.MoveNextAsync());
            Assert.Equal(2, enumerator.Current);
            Assert.False(await enumerator.MoveNextAsync());
        }
        finally {
            await enumerator.DisposeAsync();
        }
    }

    [Fact]
    public async Task AsyncIterator_ConsumesFaultingCSharpSequence_PropagatesAndDisposes()
    {
        var (globals, _) = Compiled.Value;
        var feed = Assembly.LoadFrom(Path.Combine(AppContext.BaseDirectory, "AsyncFeed.dll"));
        var feedType = feed.GetType("AsyncFeed.Feed")!;
        var disposedField = feedType.GetField("Disposed")!;
        var before = (int)disposedField.GetValue(null)!;
        var faulting = feedType.GetMethod("Faulting")!.Invoke(null, null);

        var enumerable = (IAsyncEnumerable<int>)globals.GetMethod("totalOf")!.Invoke(null, [faulting])!;
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(async () => {
            await ToListAsync(enumerable);
        });

        Assert.Contains("boom", exception.Message);
        Assert.Equal(before + 1, (int)disposedField.GetValue(null)!);
    }

    [Fact]
    public async Task AsyncIterator_DisposeAsync_StopsEnumerationAndIsIdempotent()
    {
        var (globals, _) = Compiled.Value;
        var enumerator = (IAsyncEnumerator<int>)globals.GetMethod("fromTo")!.Invoke(null, [1, 3])!;

        Assert.True(await enumerator.MoveNextAsync());
        Assert.Equal(1, enumerator.Current);

        await enumerator.DisposeAsync();
        await enumerator.DisposeAsync();
        Assert.False(await enumerator.MoveNextAsync());
    }

    [Fact]
    public void AsyncIterator_NotAsync_IsRejected()
    {
        var message = CompileError("async-iterator-not-async.scs");

        Assert.Contains(
            "An iterator function that returns IAsyncEnumerable<T> or IAsyncEnumerator<T> must be 'async'", message);
    }

    [Fact]
    public void AsyncIterator_AsyncEnumerableWithoutYield_IsRejected()
    {
        var message = CompileError("async-iterator-missing-yield.scs");

        Assert.Contains(
            "An async function returning IAsyncEnumerable<T> or IAsyncEnumerator<T> must contain 'yield'", message);
    }

    [Fact]
    public void AsyncIterator_SyncEnumerableReturn_IsRejected()
    {
        var message = CompileError("async-iterator-sync-return.scs");

        Assert.Contains("An async function must return Task, Task<T>, ValueTask or ValueTask<T>", message);
    }

    [Fact]
    public void AsyncIterator_WithOutParameter_IsRejected()
    {
        var message = CompileError("async-iterator-out-parameter.scs");

        Assert.Contains("An iterator cannot have an 'out' or byref parameter", message);
    }

    [Fact]
    public async Task AsyncIterator_YieldInTry_RunsFinallyAfterCompletion()
    {
        var (_, globals) = CompileFeature("async-iterator-try.scs");
        var log = new List<string>();

        var values = await ToListAsync(
            (IAsyncEnumerable<int>)globals.GetMethod("withFinally")!.Invoke(null, [log])!);

        Assert.Equal([1, 2], values);
        Assert.Equal(["start", "between", "end", "finally"], log);
    }

    [Fact]
    public async Task AsyncIterator_YieldInTry_RunsFinallyOnYieldBreak()
    {
        var (_, globals) = CompileFeature("async-iterator-try.scs");
        var log = new List<string>();

        var values = await ToListAsync(
            (IAsyncEnumerable<int>)globals.GetMethod("withBreak")!.Invoke(null, [log])!);

        Assert.Equal([10], values);
        Assert.Equal(["finally"], log);
    }

    [Fact]
    public async Task AsyncIterator_YieldInTry_DoesNotRunFinallyAtYieldAndRunsItOnDisposeAsync()
    {
        var (_, globals) = CompileFeature("async-iterator-try.scs");
        var log = new List<string>();
        var enumerator = ((IAsyncEnumerable<int>)globals.GetMethod("withFinally")!.Invoke(null, [log])!)
            .GetAsyncEnumerator();

        Assert.True(await enumerator.MoveNextAsync());
        Assert.Equal(1, enumerator.Current);
        Assert.Equal(["start"], log);

        await enumerator.DisposeAsync();
        await enumerator.DisposeAsync();

        Assert.Equal(["start", "finally"], log);
        Assert.False(await enumerator.MoveNextAsync());
    }

    [Fact]
    public async Task AsyncIterator_YieldInTry_RunsFinallyOnExceptionAfterAwait()
    {
        var (_, globals) = CompileFeature("async-iterator-try.scs");
        var log = new List<string>();
        var enumerator = ((IAsyncEnumerable<int>)globals.GetMethod("withException")!.Invoke(null, [log])!)
            .GetAsyncEnumerator();
        try {
            Assert.True(await enumerator.MoveNextAsync());
            Assert.Equal(1, enumerator.Current);

            var ex = await Assert.ThrowsAnyAsync<Exception>(async () => await enumerator.MoveNextAsync());
            Assert.Contains("boom", ex.Message);
            Assert.Equal(["finally"], log);

            await enumerator.DisposeAsync();
            Assert.Equal(["finally"], log);
        }
        finally {
            await enumerator.DisposeAsync();
        }
    }

    [Fact]
    public async Task AsyncIterator_InTryWithCatch_CatchesExceptionAfterAwait()
    {
        var (_, globals) = CompileFeature("async-iterator-try.scs");
        var log = new List<string>();

        var values = await ToListAsync(
            (IAsyncEnumerable<int>)globals.GetMethod("catches")!.Invoke(null, [log])!);

        Assert.Equal([1, 2], values);
        Assert.Equal(["caught", "after"], log);
    }

    [Fact]
    public async Task AsyncIterator_YieldInTryWithDefer_RunsDefer()
    {
        var (_, globals) = CompileFeature("async-iterator-try.scs");
        var log = new List<string>();

        var values = await ToListAsync(
            (IAsyncEnumerable<int>)globals.GetMethod("withDefer")!.Invoke(null, [log])!);

        Assert.Equal([1, 2], values);
        Assert.Equal(["defer"], log);
    }

    [Fact]
    public async Task AsyncIterator_InNestedTry_RunsFinallyBlocksInOrder()
    {
        var (_, globals) = CompileFeature("async-iterator-try.scs");
        var log = new List<string>();

        var values = await ToListAsync(
            (IAsyncEnumerable<int>)globals.GetMethod("nested")!.Invoke(null, [log])!);

        Assert.Equal([1, 2, 3], values);
        Assert.Equal(["inner", "outer"], log);
    }

    [Fact]
    public void AsyncIterator_AwaitInFinally_IsRejected()
    {
        var message = CompileError("async-iterator-await-in-finally.scs");

        Assert.Contains("'await' cannot be used inside a 'finally' or 'defer' block of an async iterator", message);
    }

    [Fact]
    public void AsyncIterator_WrongElementType_IsRejected()
    {
        var message = CompileError("async-iterator-wrong-element.scs");

        Assert.Contains("Cannot yield a value of type 'String' from an iterator that produces 'Int32'", message);
    }

    [Fact]
    public void AsyncIterator_EnumeratorCancellationOnNonToken_IsRejected()
    {
        var message = CompileError("async-iterator-enumerator-cancellation.scs");

        Assert.Contains("@EnumeratorCancellation can only be used on a parameter of type CancellationToken", message);
    }

    [Fact]
    public void AsyncIterator_RequiresLanguageVersion3()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            CompilerRunner.CompileWith([Fixture("async-iterator.scs")], "--lang-version", "2"));

        Assert.Contains("yield return requires language version 3 or later", ex.Message);
    }

    [Fact]
    public void AsyncIterator_RequiresTargetFramework11()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            CompilerRunner.CompileWith([Fixture("async-iterator.scs")], "--target-framework", "net10.0"));

        Assert.Contains("async/await requires target framework net11.0 or later", ex.Message);
    }
}
