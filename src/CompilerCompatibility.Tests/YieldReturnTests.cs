using System.Collections;
using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// `yield return` and `yield break` turn a function into an iterator: a compiler-generated state machine that
// implements IEnumerable<T>/IEnumerator<T> (and the non-generic interfaces).
public class YieldReturnTests
{
    private static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", name);
    private static string ErrorFixture(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", "Errors", name);

    private static (Type Globals, Assembly Assembly) CompileFeature(string fixture)
    {
        var ns = $"YieldOut{Guid.NewGuid():N}";
        var dll = CompilerRunner.CompileWith([Fixture(fixture)], "--root-namespace", ns);
        var assembly = Assembly.LoadFrom(dll);
        return (assembly.GetType($"{ns}.Globals")!, assembly);
    }

    private static (Type Globals, Assembly Assembly) CompileFixture() => CompileFeature("yield-return.scs");

    [Fact]
    public void YieldReturn_EnumeratesValuesInOrder()
    {
        var (globals, _) = CompileFixture();

        var values = ((IEnumerable<int>)globals.GetMethod("numbers")!.Invoke(null, null)!).ToList();

        Assert.Equal([1, 2, 3], values);
    }

    [Fact]
    public void YieldReturn_WithEnumeratorReturnType_SupportsManualMoveNext()
    {
        var (globals, _) = CompileFixture();

        var enumerator = (IEnumerator<int>)globals.GetMethod("fromTo")!.Invoke(null, [5, 3])!;

        Assert.True(enumerator.MoveNext());
        Assert.Equal(5, enumerator.Current);
        Assert.True(enumerator.MoveNext());
        Assert.Equal(6, enumerator.Current);
        Assert.True(enumerator.MoveNext());
        Assert.Equal(7, enumerator.Current);
        Assert.False(enumerator.MoveNext());
    }

    [Fact]
    public void YieldReturn_YieldBreakStopsEnumeration()
    {
        var (globals, _) = CompileFixture();

        var values = ((IEnumerable<int>)globals.GetMethod("withBreak")!.Invoke(null, null)!).ToList();

        Assert.Equal([10, 20], values);
    }

    [Fact]
    public void YieldReturn_NonGenericEnumerable_YieldsBoxedValues()
    {
        var (globals, _) = CompileFixture();

        var values = ((IEnumerable)globals.GetMethod("nonGeneric")!.Invoke(null, null)!).Cast<object>().ToList();

        Assert.Equal([1, 2], values);
    }

    [Fact]
    public void YieldReturn_EachEnumerationStartsFresh()
    {
        var (globals, _) = CompileFixture();
        var method = globals.GetMethod("numbers")!;

        var first = ((IEnumerable<int>)method.Invoke(null, null)!).ToList();
        var second = ((IEnumerable<int>)method.Invoke(null, null)!).ToList();

        Assert.Equal([1, 2, 3], first);
        Assert.Equal([1, 2, 3], second);
    }

    [Fact]
    public void YieldReturn_ConditionalYieldInLoop()
    {
        var (globals, _) = CompileFixture();

        var values = ((IEnumerable<int>)globals.GetMethod("evens")!.Invoke(null, [4])!).ToList();

        Assert.Equal([0, 2, 4], values);
    }

    [Fact]
    public void YieldReturn_NestedLoops()
    {
        var (globals, _) = CompileFixture();

        var values = ((IEnumerable<int>)globals.GetMethod("pairs")!.Invoke(null, [1, 2])!).ToList();

        Assert.Equal([0, 1, 2, 10, 11, 12], values);
    }

    [Fact]
    public void YieldReturn_StringElements()
    {
        var (globals, _) = CompileFixture();

        var values = ((IEnumerable<string>)globals.GetMethod("words")!.Invoke(null, null)!).ToList();

        Assert.Equal(["a", "b"], values);
    }

    [Fact]
    public void YieldReturn_BodyDoesNotRunUntilEnumerated()
    {
        var (globals, _) = CompileFixture();
        var startedCount = globals.GetMethod("startedCount")!;
        var bumpOnStart = globals.GetMethod("bumpOnStart")!;

        Assert.Equal(0, startedCount.Invoke(null, null));

        var enumerable = (IEnumerable<int>)bumpOnStart.Invoke(null, null)!;
        Assert.Equal(0, startedCount.Invoke(null, null));

        Assert.Equal([1], enumerable.ToList());
        Assert.Equal(1, startedCount.Invoke(null, null));
    }

    [Fact]
    public void YieldReturn_ExceptionInBodyPropagates()
    {
        var (globals, _) = CompileFixture();

        var enumerator = ((IEnumerable<int>)globals.GetMethod("throwing")!.Invoke(null, null)!).GetEnumerator();

        Assert.True(enumerator.MoveNext());
        Assert.Equal(1, enumerator.Current);
        var ex = Assert.ThrowsAny<Exception>(() => enumerator.MoveNext());
        Assert.Contains("iterator failed", ex.Message);
    }

    private static string CompileError(string fixture, params string[] arguments)
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            CompilerRunner.CompileWith([ErrorFixture(fixture)], arguments));
        return ex.Message;
    }

    [Fact]
    public void YieldReturn_InvalidReturnType_IsRejected()
    {
        var message = CompileError("yield-invalid-return.scs");

        Assert.Contains("An iterator function must return IEnumerable<T>, IEnumerator<T>, IEnumerable or IEnumerator", message);
    }

    [Fact]
    public void YieldReturn_InTryWithCatch_CatchesExceptionAfterYield()
    {
        var (globals, _) = CompileFeature("yield-try-catch.scs");
        var log = new List<string>();

        var values = ((IEnumerable<int>)globals.GetMethod("catches")!.Invoke(null, [log])!).ToList();

        Assert.Equal([1, 2], values);
        Assert.Equal(["before", "caught", "after"], log);
    }

    [Fact]
    public void YieldReturn_InTryWithCatchAndFinally_RunsFinallyAfterYield()
    {
        var (globals, _) = CompileFeature("yield-try-catch.scs");
        var log = new List<string>();

        var values = ((IEnumerable<int>)globals.GetMethod("catchesAndFinally")!.Invoke(null, [log])!).ToList();

        Assert.Equal([1, 2], values);
        Assert.Equal(["finally"], log);
    }

    [Fact]
    public void YieldReturn_InTryWithFinally_RunsFinallyAfterCompletion()
    {
        var (globals, _) = CompileFeature("yield-try-finally.scs");
        var log = new List<string>();

        var values = ((IEnumerable<int>)globals.GetMethod("withFinally")!.Invoke(null, [log])!).ToList();

        Assert.Equal([1, 2], values);
        Assert.Equal(["start", "between", "end", "finally"], log);
    }

    [Fact]
    public void YieldReturn_InTryWithFinally_RunsFinallyOnYieldBreak()
    {
        var (globals, _) = CompileFeature("yield-try-finally.scs");
        var log = new List<string>();

        var values = ((IEnumerable<int>)globals.GetMethod("withBreak")!.Invoke(null, [log])!).ToList();

        Assert.Equal([10], values);
        Assert.Equal(["finally"], log);
    }

    [Fact]
    public void YieldReturn_InTryWithFinally_DoesNotRunFinallyAtYield()
    {
        var (globals, _) = CompileFeature("yield-try-finally.scs");
        var log = new List<string>();
        var enumerator = ((IEnumerable<int>)globals.GetMethod("withFinally")!.Invoke(null, [log])!).GetEnumerator();

        Assert.True(enumerator.MoveNext());
        Assert.Equal(1, enumerator.Current);
        Assert.Equal(["start"], log);

        enumerator.Dispose();
        enumerator.Dispose();

        Assert.Equal(["start", "finally"], log);
        Assert.False(enumerator.MoveNext());
    }

    [Fact]
    public void YieldReturn_InTryWithFinally_RunsFinallyOnExceptionAfterYield()
    {
        var (globals, _) = CompileFeature("yield-try-finally.scs");
        var log = new List<string>();
        var enumerator = ((IEnumerable<int>)globals.GetMethod("withException")!.Invoke(null, [log])!).GetEnumerator();

        Assert.True(enumerator.MoveNext());
        Assert.Equal(1, enumerator.Current);
        var ex = Assert.ThrowsAny<Exception>(() => enumerator.MoveNext());
        Assert.Contains("boom", ex.Message);
        Assert.Equal(["finally"], log);

        enumerator.Dispose();
        Assert.Equal(["finally"], log);
    }

    [Fact]
    public void YieldReturn_InNestedTry_RunsFinallyBlocksInOrder()
    {
        var (globals, _) = CompileFeature("yield-try-finally.scs");
        var log = new List<string>();

        var values = ((IEnumerable<int>)globals.GetMethod("nested")!.Invoke(null, [log])!).ToList();

        Assert.Equal([1, 2, 3], values);
        Assert.Equal(["inner", "outer"], log);
    }

    [Fact]
    public void YieldReturn_InTryInsideLoop_RunsFinallyOnContinueAndBreak()
    {
        var (globals, _) = CompileFeature("yield-try-finally.scs");
        var log = new List<string>();

        var values = ((IEnumerable<int>)globals.GetMethod("inLoop")!.Invoke(null, [log])!).ToList();

        Assert.Equal([0, 2], values);
        Assert.Equal(["f", "f", "f", "f"], log);
    }

    [Fact]
    public void YieldReturn_WithDefer_RunsDeferOnCompletion()
    {
        var (globals, _) = CompileFeature("yield-defer.scs");
        var log = new List<string>();

        var values = ((IEnumerable<int>)globals.GetMethod("deferred")!.Invoke(null, [log])!).ToList();

        Assert.Equal([1, 2], values);
        Assert.Equal(["start", "middle", "end", "defer"], log);
    }

    [Fact]
    public void YieldReturn_WithDefer_RunsDeferOnYieldBreak()
    {
        var (globals, _) = CompileFeature("yield-defer.scs");
        var log = new List<string>();

        var values = ((IEnumerable<int>)globals.GetMethod("deferredBreak")!.Invoke(null, [log])!).ToList();

        Assert.Equal([10], values);
        Assert.Equal(["defer"], log);
    }

    [Fact]
    public void YieldReturn_WithDefer_RunsDeferOnExceptionAfterYield()
    {
        var (globals, _) = CompileFeature("yield-defer.scs");
        var log = new List<string>();
        var enumerator = ((IEnumerable<int>)globals.GetMethod("deferredException")!.Invoke(null, [log])!).GetEnumerator();

        Assert.True(enumerator.MoveNext());
        Assert.Equal(1, enumerator.Current);
        var ex = Assert.ThrowsAny<Exception>(() => enumerator.MoveNext());
        Assert.Contains("boom", ex.Message);
        Assert.Equal(["defer"], log);
    }

    [Fact]
    public void YieldReturn_WithDefer_RunsDeferOnDispose()
    {
        var (globals, _) = CompileFeature("yield-defer.scs");
        var log = new List<string>();
        var enumerator = ((IEnumerable<int>)globals.GetMethod("deferred")!.Invoke(null, [log])!).GetEnumerator();

        Assert.True(enumerator.MoveNext());
        Assert.Equal(1, enumerator.Current);
        Assert.Equal(["start"], log);

        enumerator.Dispose();

        Assert.Equal(["start", "defer"], log);
    }

    [Fact]
    public void YieldReturn_WithMultipleDefers_RunsInReverseOrder()
    {
        var (globals, _) = CompileFeature("yield-defer.scs");
        var log = new List<string>();

        var values = ((IEnumerable<int>)globals.GetMethod("ordered")!.Invoke(null, [log])!).ToList();

        Assert.Equal([1, 2], values);
        Assert.Equal(["inner", "outer"], log);
    }

    [Fact]
    public void YieldReturn_InCatchOrFinally_IsRejected()
    {
        Assert.Contains(
            "'yield' cannot be used inside a 'catch' or 'finally' block",
            CompileError("yield-in-catch.scs"));
        Assert.Contains(
            "'yield' cannot be used inside a 'catch' or 'finally' block",
            CompileError("yield-in-finally.scs"));
    }

    [Fact]
    public void YieldReturn_InAsyncFunction_IsRejected()
    {
        var message = CompileError("yield-in-async.scs");

        Assert.Contains("'yield' cannot be used in an async function", message);
    }

    [Fact]
    public void YieldReturn_InVoidFunction_RequiresIteratorReturnType()
    {
        var message = CompileError("yield-outside-iterator.scs");

        Assert.Contains("An iterator function must return IEnumerable<T>, IEnumerator<T>, IEnumerable or IEnumerator", message);
    }

    [Fact]
    public void YieldReturn_MissingValue_IsRejected()
    {
        var message = CompileError("yield-missing-value.scs");

        Assert.Contains("'yield return' requires a value", message);
    }

    [Fact]
    public void YieldReturn_ReturnStatementInIterator_IsRejected()
    {
        var message = CompileError("yield-return-statement.scs");

        Assert.Contains("'return' cannot be used in an iterator function; use 'yield break'", message);
    }

    [Fact]
    public void YieldReturn_InInstanceMethod_CapturesReceiverAndMutatesFields()
    {
        var (_, assembly) = CompileFeature("yield-instance.scs");
        var counterType = assembly.GetTypes().Single(type => type.Name == "Counter");
        var counter = Activator.CreateInstance(counterType, 10)!;
        var countdown = counterType.GetMethod("countdown")!;
        var current = counterType.GetMethod("Current")!;

        var first = ((IEnumerable<int>)countdown.Invoke(counter, [3])!).ToList();
        Assert.Equal([10, 11, 12], first);
        Assert.Equal(13, current.Invoke(counter, null));

        // Each enumeration captures the receiver as it is then, and the body does not run until it is enumerated.
        var second = (IEnumerable<int>)countdown.Invoke(counter, [2])!;
        Assert.Equal(13, current.Invoke(counter, null));
        Assert.Equal([13, 14], second.ToList());
        Assert.Equal(15, current.Invoke(counter, null));
    }

    [Fact]
    public void YieldReturn_InInstanceMethod_CanCallInstanceAndStaticMembers()
    {
        var (_, assembly) = CompileFeature("yield-instance.scs");
        var counterType = assembly.GetTypes().Single(type => type.Name == "Counter");
        var counter = Activator.CreateInstance(counterType, 7)!;

        var values = ((IEnumerable<int>)counterType.GetMethod("withCalls")!.Invoke(counter, null)!).ToList();

        Assert.Equal([7, 8, 108], values);
    }

    [Fact]
    public void YieldReturn_InStructInstanceMethod_MutatesCapturedCopy()
    {
        var (_, assembly) = CompileFeature("yield-instance.scs");
        var pointType = assembly.GetTypes().Single(type => type.Name == "Point");
        var point = Activator.CreateInstance(pointType, 5)!;

        var values = ((IEnumerable<int>)pointType.GetMethod("values")!.Invoke(point, null)!).ToList();

        Assert.Equal([5, 15], values);
    }

    [Fact]
    public void YieldReturn_InGenericFunction_UsesClosedTypeArguments()
    {
        var (globals, _) = CompileFeature("yield-generic.scs");
        var method = globals.GetMethod("repeated")!;

        var strings = ((IEnumerable<string>)method.MakeGenericMethod(typeof(string))
            .Invoke(null, ["x", 3])!).ToList();
        var numbers = ((IEnumerable<int>)method.MakeGenericMethod(typeof(int))
            .Invoke(null, [7, 2])!).ToList();
        var boxed = ((IEnumerable)method.MakeGenericMethod(typeof(int))
            .Invoke(null, [7, 2])!).Cast<object>().ToList();

        Assert.Equal(["x", "x", "x"], strings);
        Assert.Equal([7, 7], numbers);
        Assert.Equal([7, 7], boxed);
    }

    [Fact]
    public void YieldReturn_InGenericFunction_PreservesOrMapsConstraints()
    {
        var (globals, assembly) = CompileFeature("yield-generic.scs");
        var taggedType = assembly.GetTypes().Single(type => type.Name == "Tagged");
        var tagged = Activator.CreateInstance(taggedType)!;
        var method = globals.GetMethod("constrained")!.MakeGenericMethod(taggedType);

        var values = ((IEnumerable)method.Invoke(null, [tagged])!).Cast<object>().ToList();

        Assert.Single(values);
        Assert.Same(tagged, values[0]);
    }

    [Fact]
    public void YieldReturn_InGenericClass_IteratesFieldsAndParameters()
    {
        var (_, assembly) = CompileFeature("yield-generic.scs");
        var boxDefinition = assembly.GetTypes().Single(type => type.Name == "Box`1");
        var boxType = boxDefinition.MakeGenericType(typeof(int));
        var box = Activator.CreateInstance(boxType, 10)!;

        var values = ((IEnumerable<int>)boxType.GetMethod("values")!.Invoke(box, null)!).ToList();
        var pair = ((IEnumerable<int>)boxType.GetMethod("pair")!.Invoke(box, [20])!).ToList();

        Assert.Equal([10], values);
        Assert.Equal([10, 20], pair);
    }

    [Fact]
    public void YieldReturn_GenericMethodInsideGenericClass_CombinesBothTypeParameters()
    {
        var (_, assembly) = CompileFeature("yield-generic.scs");
        var boxDefinition = assembly.GetTypes().Single(type => type.Name == "Box`1");
        var boxType = boxDefinition.MakeGenericType(typeof(int));
        var box = Activator.CreateInstance(boxType, 10)!;
        var copies = boxType.GetMethod("copies")!.MakeGenericMethod(typeof(string));

        var values = ((IEnumerable<string>)copies.Invoke(box, ["a"])!).ToList();

        Assert.Equal(["a", "a"], values);
    }

    [Fact]
    public void YieldReturn_WithOutParameter_IsRejected()
    {
        var message = CompileError("yield-out-parameter.scs");

        Assert.Contains("An iterator cannot have an 'out' or byref parameter", message);
    }

    [Fact]
    public void YieldReturn_InLambda_IsRejected()
    {
        var message = CompileError("yield-in-lambda.scs");

        Assert.Contains("'yield' can only be used inside an iterator function", message);
    }

    [Fact]
    public void YieldReturn_RequiresLanguageVersion3()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            CompilerRunner.CompileWith([Fixture("yield-return.scs")], "--lang-version", "2"));
        Assert.Contains("yield return requires language version 3 or later", ex.Message);
    }

    [Fact]
    public void YieldReturn_RequiresTargetFramework10()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            CompilerRunner.CompileWith([Fixture("yield-return.scs")], "--target-framework", "net9.0"));
        Assert.Contains("yield return requires target framework net10.0 or later", ex.Message);
    }
}
