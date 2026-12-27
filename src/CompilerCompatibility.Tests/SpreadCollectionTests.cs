using System.Collections.Immutable;
using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// `..source` in a collection literal materializes the source elements at that position. Entries are evaluated left to
// right, each source is enumerated once completely, empty sources add nothing, and elements are converted implicitly.
public class SpreadCollectionTests
{
    private static readonly Lazy<Assembly> Compiled = new(() => Assembly.LoadFrom(
        CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features",
            "spread-collection.scs"))));

    private static Type Globals => CompilerRunner.ProgramGlobals(Compiled.Value);

    private static T Call<T>(string name) =>
        (T)Globals.GetMethod(name, BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null)!;

    [Fact]
    public void Spread_MixesScalarsAndArrays()
    {
        Assert.Equal([0, 1, 2, 3, 99], Call<ImmutableArray<int>>("basic").ToArray());
    }

    [Fact]
    public void Spread_InferredRangeAndScalar()
    {
        Assert.Equal([1, 2, 3, 4, 10], Call<ImmutableArray<int>>("rangeSpread").ToArray());
    }

    [Fact]
    public void Spread_ConvertsElementsImplicitly()
    {
        Assert.Equal([0L, 1L, 2L, 3L], Call<ImmutableArray<long>>("conversion").ToArray());
    }

    [Fact]
    public void Spread_EmptySourceAddsNothing()
    {
        Assert.Equal([0, 7], Call<ImmutableArray<int>>("emptyResult").ToArray());
    }

    [Fact]
    public void Spread_EvaluatesEntriesLeftToRight()
    {
        Assert.Equal(12345678, Call<int>("order"));
    }

    [Fact]
    public void Spread_EvaluatesEachSourceOnceAndFully()
    {
        var values = Call<ImmutableArray<int>>("orderValues").ToArray();

        Assert.Equal([10, 20, 21, 50, 60, 61], values);
        Assert.Equal(12345678, Call<int>("order"));
    }

    // A custom enumerator records its Dispose call explicitly, so a normal spread also proves cleanup after the last
    // element.
    [Fact]
    public void Spread_DisposesEnumeratorOnNormalEnd()
    {
        var feed = Assembly.LoadFrom(Path.Combine(AppContext.BaseDirectory, "AsyncFeed.dll"));
        var feedType = feed.GetType("AsyncFeed.Feed")!;
        var source = feedType.GetMethod("SyncTracked")!.Invoke(null, null);
        var disposedField = feedType.GetField("SyncDisposed")!;
        var before = (int)disposedField.GetValue(null)!;

        var result = Spread(source!);

        Assert.Equal([1], result.ToArray());
        Assert.Equal(before + 1, (int)disposedField.GetValue(null)!);
    }

    // A fault from MoveNext escapes the spread, and the enumerator is still disposed exactly once.
    [Fact]
    public void Spread_DisposesEnumeratorOnException()
    {
        var feed = Assembly.LoadFrom(Path.Combine(AppContext.BaseDirectory, "AsyncFeed.dll"));
        var feedType = feed.GetType("AsyncFeed.Feed")!;
        var source = feedType.GetMethod("SyncFaulting")!.Invoke(null, null);
        var disposedField = feedType.GetField("SyncDisposed")!;
        var before = (int)disposedField.GetValue(null)!;

        var ex = Assert.Throws<TargetInvocationException>(() => Spread(source!));

        Assert.Equal("boom", Assert.IsType<InvalidOperationException>(ex.InnerException).Message);
        Assert.Equal(before + 1, (int)disposedField.GetValue(null)!);
    }

    private static ImmutableArray<int> Spread(object source) =>
        (ImmutableArray<int>)Globals.GetMethod("spreadOf", BindingFlags.Public | BindingFlags.Static)!.Invoke(null,
            [source])!;
}
