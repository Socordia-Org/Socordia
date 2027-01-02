using System.Collections;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// Query expressions lower to the Where and Select methods of their source, so each query runs as the LINQ call it names.
public class QueryExecutionTests
{
    [Theory]
    [InlineData("where_select", new[] { 4, 6 })]
    [InlineData("select_only", new[] { 2, 4, 6 })]
    [InlineData("identity", new[] { 1, 2, 3 })]
    [InlineData("typed_select", new[] { 2, 3, 4 })]
    public void Query_OverArray_ReturnsTheSelectedValues(string function, int[] expected)
    {
        var globals = CompileGlobals("query.scs");

        Assert.Equal(expected, Values(Call(globals, function, ImmutableArray.Create(1, 2, 3))));
    }

    // An IEnumerable<T> source is queried through the same Where and Select, without a buffer.
    [Fact]
    public void Query_OverSequence_ReturnsTheSelectedValues()
    {
        var globals = CompileGlobals("query.scs");

        Assert.Equal(new[] { 4, 6 }, Values(Call(globals, "sequence_select", new List<int> { 1, 2, 3 })));
    }

    // An ImmutableArray source uses the Where and Select of ImmutableArray's sequence, with the same result.
    [Fact]
    public void Query_OverImmutableArray_ReturnsTheSelectedValues()
    {
        var globals = CompileGlobals("query.scs");

        Assert.Equal(new[] { 4, 6 }, Values(Call(globals, "immutable_select", ImmutableArray.Create(1, 2, 3))));
    }

    // A let binds a name for the clauses after it: y is x * 10, and select reads both y and x.
    [Fact]
    public void Query_WithLet_ReadsTheBoundNamesInLaterClauses()
    {
        var globals = CompileGlobals("query.scs");

        Assert.Equal(new[] { 22, 33 }, Values(Call(globals, "let_where_select", ImmutableArray.Create(1, 2, 3))));
    }

    // `into` continues the query over the results: y is x * 2, and the second select runs over y alone.
    [Fact]
    public void Query_WithInto_ContinuesOverTheResults()
    {
        var globals = CompileGlobals("query.scs");

        Assert.Equal(new[] { 5, 7 }, Values(Call(globals, "into_continues", ImmutableArray.Create(1, 2, 3))));
    }

    // `orderby` sorts stably by its key: keys 1,2,0,1,2,0 keep the input order inside each key.
    [Fact]
    public void Query_WithOrderby_SortsStablyByTheKey()
    {
        var globals = CompileGlobals("query.scs");

        Assert.Equal(new[] { 3, 6, 1, 4, 2, 5 }, Values(Call(globals, "orderby_key", ImmutableArray.Create(1, 2, 3, 4, 5, 6))));
    }

    // `descending` reverses the order of its key.
    [Fact]
    public void Query_WithOrderbyDescending_SortsFromTheLargest()
    {
        var globals = CompileGlobals("query.scs");

        Assert.Equal(new[] { 3, 2, 1 }, Values(Call(globals, "orderby_descending", ImmutableArray.Create(1, 2, 3))));
    }

    // A second key breaks ties of the first: within key 0 the larger value comes first.
    [Fact]
    public void Query_WithTwoOrderbyKeys_BreaksTiesWithTheSecond()
    {
        var globals = CompileGlobals("query.scs");

        Assert.Equal(new[] { 6, 3, 4, 1, 5, 2 }, Values(Call(globals, "orderby_then", ImmutableArray.Create(1, 2, 3, 4, 5, 6))));
    }

    // A join keeps each outer element once per match of its key, and the select reads both variables.
    [Fact]
    public void Query_WithJoin_PairsElementsWithEqualKeys()
    {
        var globals = CompileGlobals("query.scs");

        Assert.Equal(new[] { 22, 44 }, Values(Call(globals, "join_matches", ImmutableArray.Create(1, 2, 3, 4, 5, 6))));
    }

    // Each match of a key gives its own result, so an outer element with two matches appears twice.
    [Fact]
    public void Query_WithJoin_GivesOneResultPerMatch()
    {
        var globals = CompileGlobals("query.scs");

        Assert.Equal(new[] { 22, 22, 33 }, Values(Call(globals, "join_many_matches", ImmutableArray.Create(1, 2, 3))));
    }

    // A group join gives each outer element the sequence of its matches, so an element without a match stays in the result
    // with an empty sequence.
    [Fact]
    public void Query_WithGroupJoin_KeepsOuterElementsWithoutMatches()
    {
        var globals = CompileGlobals("query.scs");

        Assert.Equal(new[] { 0, 2, 0 }, Values(Call(globals, "group_join_counts", ImmutableArray.Create(1, 2, 3))));
    }

    // A group query gives one group per key, in the order the keys first appear. The select reads the key of each group.
    [Fact]
    public void Query_WithGroup_GivesTheKeysInOrderOfFirstAppearance()
    {
        var globals = CompileGlobals("query.scs");

        Assert.Equal(new[] { 1, 0 }, Values(Call(globals, "group_keys", ImmutableArray.Create(1, 2, 3, 4, 5, 6))));
    }

    // Each group holds the elements with its key, so counting a group gives the size of that group.
    [Fact]
    public void Query_WithGroup_EachGroupHoldsItsElements()
    {
        var globals = CompileGlobals("query.scs");

        Assert.Equal(new[] { 3, 3 }, Values(Call(globals, "group_counts", ImmutableArray.Create(1, 2, 3, 4, 5, 6))));
    }

    // `into` after a group continues the query over the groups, so a where can read each group.
    [Fact]
    public void Query_WithGroupInto_FiltersTheGroups()
    {
        var globals = CompileGlobals("query.scs");

        Assert.Equal(new[] { 1, 0 }, Values(Call(globals, "group_then_filter", ImmutableArray.Create(1, 2, 3, 4, 5, 6))));
    }

    // `distinct by` keeps the first element of each key in input order, so 1, 2 and 3 are the first of their remainders.
    [Fact]
    public void Query_WithDistinctBy_KeepsTheFirstElementOfEachKey()
    {
        var globals = CompileGlobals("query.scs");

        Assert.Equal(new[] { 1, 2, 3 }, Values(Call(globals, "distinct_by_key", ImmutableArray.Create(1, 2, 3, 4, 5, 6))));
    }

    // `skip` and `take` page the sorted results: the descending sort gives 6..1, skip drops the 6 and take keeps three.
    [Fact]
    public void Query_WithSkipAndTake_PagesTheSortedResults()
    {
        var globals = CompileGlobals("query.scs");

        Assert.Equal(new[] { 5, 4, 3 }, Values(Call(globals, "paging_skip_take", ImmutableArray.Create(1, 2, 3, 4, 5, 6))));
    }

    // Paging after an `into` continuation applies to the results of the continuation.
    [Fact]
    public void Query_WithSkipAfterInto_PagesTheContinuation()
    {
        var globals = CompileGlobals("query.scs");

        Assert.Equal(new[] { 6, 8, 10, 12 }, Values(Call(globals, "paging_into", ImmutableArray.Create(1, 2, 3, 4, 5, 6))));
    }

    // `at` binds the zero-based position of each element, so `x + i` adds 0, 1 and 2 to the values 10, 20 and 30.
    [Fact]
    public void Query_WithFromAtIndex_BindsThePositionOfEachElement()
    {
        var globals = CompileGlobals("query.scs");

        Assert.Equal(new[] { 10, 21, 32 }, Values(Call(globals, "from_at_index", ImmutableArray.Create(10, 20, 30))));
    }

    // A nested `from` pairs each element with every element of its source, in order: 1 and 2 with 10 and 20.
    [Fact]
    public void Query_WithNestedFrom_PairsEachElementWithEveryElementOfTheSource()
    {
        var globals = CompileGlobals("query.scs");

        Assert.Equal(new[] { 11, 21, 12, 22 }, Values(Call(globals, "nested_from", ImmutableArray.Create(1, 2))));
    }

    // The source of a nested `from` reads the variable of the `from` before it.
    [Fact]
    public void Query_WithNestedFrom_SourceCanReadTheOuterVariable()
    {
        var globals = CompileGlobals("query.scs");

        Assert.Equal(new[] { 1, 2, 2, 4 }, Values(Call(globals, "nested_from_uses_outer", ImmutableArray.Create(1, 2))));
    }

    // A nested source written as an array literal reads the outer variable like any other source.
    [Fact]
    public void Query_WithNestedFrom_LiteralSourceCanReadTheOuterVariable()
    {
        var globals = CompileGlobals("query.scs");

        Assert.Equal(new[] { 1, 10, 2, 20 }, Values(Call(globals, "nested_from_literal", ImmutableArray.Create(1, 2))));
    }

    // `aggregate sum` ends the query with the sum of the elements that pass the where: 2 + 3 + 4.
    [Fact]
    public void Query_WithAggregateSum_EndsWithTheSum()
    {
        var globals = CompileGlobals("query.scs");

        Assert.Equal(9, (int)Call(globals, "aggregate_sum", ImmutableArray.Create(1, 2, 3, 4))!);
    }

    // `aggregate count` ends the query with the number of elements that pass the where.
    [Fact]
    public void Query_WithAggregateCount_EndsWithTheCount()
    {
        var globals = CompileGlobals("query.scs");

        Assert.Equal(3, (int)Call(globals, "aggregate_count", ImmutableArray.Create(1, 2, 3, 4))!);
    }

    // The sum of no elements is zero, as in LINQ.
    [Fact]
    public void Query_WithAggregateSum_OfNoElementsIsZero()
    {
        var globals = CompileGlobals("query.scs");

        Assert.Equal(0, (int)Call(globals, "aggregate_empty", ImmutableArray.Create(1, 2, 3, 4))!);
    }

    // `aggregate min` and `aggregate max` pick the smallest and largest of the elements that pass the where: 2 and 4.
    [Fact]
    public void Query_WithAggregateMinAndMax_EndWithTheExtremes()
    {
        var globals = CompileGlobals("query.scs");

        Assert.Equal(2, (int)Call(globals, "aggregate_min", ImmutableArray.Create(1, 2, 3, 4))!);
        Assert.Equal(4, (int)Call(globals, "aggregate_max", ImmutableArray.Create(1, 2, 3, 4))!);
    }

    // `aggregate average` ends the query with the mean as a f64: (2 + 3 + 4) / 3.
    [Fact]
    public void Query_WithAggregateAverage_EndsWithTheMeanAsDouble()
    {
        var globals = CompileGlobals("query.scs");

        Assert.Equal(3.0, (double)Call(globals, "aggregate_average", ImmutableArray.Create(1, 2, 3, 4))!);
    }

    // Like LINQ, min of no elements throws instead of returning a value.
    [Fact]
    public void Query_WithAggregateMin_OfNoElementsThrows()
    {
        var globals = CompileGlobals("query.scs");

        var error = Assert.Throws<TargetInvocationException>(() => Call(globals, "aggregate_min_empty", ImmutableArray.Create(1, 2, 3, 4)));
        Assert.IsType<InvalidOperationException>(error.InnerException);
    }

    // `chunk 2` groups five elements into chunks of 2, 2 and 1: the last, shorter chunk is kept, as in LINQ.
    [Fact]
    public void Query_WithChunk_KeepsTheShorterLastChunk()
    {
        var globals = CompileGlobals("query.scs");

        Assert.Equal(new[] { 2, 2, 1 }, Values(Call(globals, "chunk_sizes", ImmutableArray.Create(1, 2, 3, 4, 5))));
    }

    // Several `where` clauses filter in the order written: x > 1 and then x < 4 keeps 2 and 3.
    [Fact]
    public void Query_WithSeveralWhere_FiltersInOrder()
    {
        var globals = CompileGlobals("query.scs");

        Assert.Equal(new[] { 2, 3 }, Values(Call(globals, "multiple_where", ImmutableArray.Create(1, 2, 3, 4, 5))));
    }

    // `collect list` materialises the elements that pass the where into a List<T>: 2, 3, 4.
    [Fact]
    public void Query_WithCollectList_MaterialisesAList()
    {
        var globals = CompileGlobals("query.scs");

        var list = Assert.IsAssignableFrom<System.Collections.IEnumerable>(Call(globals, "collect_list", ImmutableArray.Create(1, 2, 3, 4)));
        Assert.Equal(new[] { 2, 3, 4 }, list.Cast<int>());
    }

    // `collect array` materialises the same elements into an immutable array, as ToImmutableArray does.
    [Fact]
    public void Query_WithCollectArray_MaterialisesAnImmutableArray()
    {
        var globals = CompileGlobals("query.scs");

        Assert.Equal(new[] { 2, 3, 4 }, ((ImmutableArray<int>)Call(globals, "collect_array", ImmutableArray.Create(1, 2, 3, 4))!).ToArray());
    }

    // `collect mut array` materialises the same elements into a mutable array, as ToArray does.
    [Fact]
    public void Query_WithCollectMutArray_MaterialisesAMutableArray()
    {
        var globals = CompileGlobals("query.scs");

        Assert.Equal(new[] { 2, 3, 4 }, (int[])Call(globals, "collect_mut_array", ImmutableArray.Create(1, 2, 3, 4))!);
    }

    [Fact]
    public void Query_WithCollectCustomGenericType_UsesEnumerableConstructor()
    {
        var globals = CompileGlobals("query.scs");

        var queue = Assert.IsType<Queue<int>>(Call(globals, "collect_queue", ImmutableArray.Create(1, 2, 3, 4)));
        Assert.Equal(new[] { 2, 3, 4 }, queue);
        var inferred = Assert.IsType<Queue<int>>(Call(globals, "collect_queue_inferred", ImmutableArray.Create(1, 2, 3, 4)));
        Assert.Equal(new[] { 2, 3, 4 }, inferred);
    }

    // `reverse` runs after the paging: sorting [4, 1, 3, 2] and taking 3 gives 1, 2, 3, which reversed is 3, 2, 1.
    [Fact]
    public void Query_WithReverse_ReversesThePageAfterPaging()
    {
        var globals = CompileGlobals("query.scs");

        Assert.Equal(new[] { 3, 2, 1 }, Values(Call(globals, "reverse_page", ImmutableArray.Create(4, 1, 3, 2))));
    }

    // `aggregate first` and `aggregate last` take the first and the last of the elements that pass the where: 2 and 4.
    [Fact]
    public void Query_WithAggregateFirstAndLast_TakeTheEnds()
    {
        var globals = CompileGlobals("query.scs");

        Assert.Equal(2, (int)Call(globals, "aggregate_first", ImmutableArray.Create(1, 2, 3, 4))!);
        Assert.Equal(4, (int)Call(globals, "aggregate_last", ImmutableArray.Create(1, 2, 3, 4))!);
    }

    // As with min and max, first of no elements throws, as LINQ's First does.
    [Fact]
    public void Query_WithAggregateFirst_OfNoElementsThrows()
    {
        var globals = CompileGlobals("query.scs");

        var error = Assert.Throws<TargetInvocationException>(() => Call(globals, "aggregate_first_empty", ImmutableArray.Create(1, 2, 3, 4)));
        Assert.IsType<InvalidOperationException>(error.InnerException);
    }

    // A chunk size of zero is an error, as in LINQ, where `Chunk` throws an ArgumentOutOfRangeException.
    [Fact]
    public void Query_WithChunkOfZero_Throws()
    {
        var globals = CompileGlobals("query.scs");

        var error = Assert.Throws<TargetInvocationException>(() => Call(globals, "chunk_zero", ImmutableArray.Create(1, 2, 3)));
        Assert.IsType<ArgumentOutOfRangeException>(error.InnerException);
    }

    // `at` is only the index marker when a name follows it, so a variable named `at` keeps working.
    [Fact]
    public void Query_WithVariableNamedAt_IsNotAnIndex()
    {
        var globals = CompileGlobals("query.scs");

        Assert.Equal(new[] { 2, 3, 4 }, Values(Call(globals, "from_named_at", ImmutableArray.Create(1, 2, 3))));
    }

    // The index is an ordinary variable in the clauses after it, so a where can filter on it.
    [Fact]
    public void Query_WithFromAtIndex_CanFilterOnTheIndex()
    {
        var globals = CompileGlobals("query.scs");

        Assert.Equal(new[] { 20, 30 }, Values(Call(globals, "from_at_where", ImmutableArray.Create(10, 20, 30))));
    }

    // The variable of the query before `into` is not visible after it, so reading it is an error.
    [Fact]
    public void Query_WithInto_HidesTheVariableOfTheQueryBeforeIt()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => CompilerRunner.CompileWith(
            [Path.Combine(AppContext.BaseDirectory, "Fixtures", "Errors", "query-into-scope.scs")]));

        Assert.Contains("x not found", ex.Message);
    }

    // A type with its own Where and Select is queried through those instance methods, not through extension methods.
    [Fact]
    public void Query_OverTypeWithInstanceMethods_CallsThem()
    {
        var globals = CompileGlobals("query.scs");
        var bag = Activator.CreateInstance(globals.Assembly.GetTypes().Single(t => t.Name == "Bag"))!;

        Assert.Same(bag, Call(globals, "over_bag", bag));
    }

    private static int[] Values(object? result) =>
        ((IEnumerable)result!).Cast<int>().ToArray();

    private static object? Call(Type globals, string name, params object[] arguments) =>
        globals.GetMethod(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!
            .Invoke(null, arguments);

    private static Type CompileGlobals(string fixture)
    {
        var dll = CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", fixture));
        var asm = Assembly.LoadFrom(dll);
        return asm.GetTypes().Single(t => t.FullName!.EndsWith(".Globals") || t.FullName == "Globals");
    }
}
