using Socordia.Formatting;
using Xunit;

namespace CompilerCompatibility.Tests;

// The query clauses `from`, `let`, `where` and `select` stand one under the other, one step in from the line that opens
// the query. A query that is already on one line keeps its layout.
public class QueryFormatterTests
{
    [Fact]
    public void Query_ClausesStandUnderEachOther()
    {
        var text = "func f(values: i32[]) -> IEnumerable<i32>\n{\n    return from x in values let y = x * 10 where y > 10 select y + x;\n}\n";

        var formatted = Formatter.Format(text);

        Assert.Equal(
            "func f(values: i32[]) -> IEnumerable<i32> {\n    return\n    from x in values\n    let y = x * 10\n    where y > 10\n    select y + x;\n}\n",
            formatted);
    }

    [Fact]
    public void Query_AsVariableValue_ClausesStandUnderEachOther()
    {
        var text = "func f(values: i32[]) -> none {\n    let r = from x in values where x > 1 select x;\n}\n";

        Assert.Equal(
            "func f(values: i32[]) -> none {\n    let r = from x in values\n    where x > 1\n    select x;\n}\n",
            Formatter.Format(text));
    }

    [Fact]
    public void Query_WithInto_ContinuationStandsUnderTheSelect()
    {
        var text = "func f(values: i32[]) -> IEnumerable<i32> {\n    return from x in values select x * 2 into y where y > 2 select y + 1;\n}\n";

        Assert.Equal(
            "func f(values: i32[]) -> IEnumerable<i32> {\n    return\n    from x in values\n    select x * 2 into y\n    where y > 2\n    select y + 1;\n}\n",
            Formatter.Format(text));
    }

    [Fact]
    public void Query_WithOrderby_StandsOnItsOwnLine()
    {
        var text = "func f(values: i32[]) -> IEnumerable<i32> {\n    return from x in values where x > 1 orderby x % 3, x descending select x;\n}\n";

        Assert.Equal(
            "func f(values: i32[]) -> IEnumerable<i32> {\n    return\n    from x in values\n    where x > 1\n    orderby x % 3, x descending\n    select x;\n}\n",
            Formatter.Format(text));
    }

    [Fact]
    public void Query_WithJoin_StandsOnItsOwnLine()
    {
        var text = "func f(values: i32[]) -> IEnumerable<i32> {\n    return from x in values join y in values on x equals y select x;\n}\n";

        Assert.Equal(
            "func f(values: i32[]) -> IEnumerable<i32> {\n    return\n    from x in values\n    join y in values on x equals y\n    select x;\n}\n",
            Formatter.Format(text));
    }

    [Fact]
    public void Query_WithGroupJoin_IntoStaysOnTheJoinLine()
    {
        var text = "func f(values: i32[]) -> IEnumerable<i32> {\n    return from x in values join y in values on x equals y into g select g;\n}\n";

        Assert.Equal(
            "func f(values: i32[]) -> IEnumerable<i32> {\n    return\n    from x in values\n    join y in values on x equals y into g\n    select g;\n}\n",
            Formatter.Format(text));
    }

    [Fact]
    public void Query_WithGroup_StandsOnItsOwnLine()
    {
        var text = "func f(values: i32[]) -> IEnumerable<i32> {\n    return from x in values group x by x % 2 into g select g.Key;\n}\n";

        Assert.Equal(
            "func f(values: i32[]) -> IEnumerable<i32> {\n    return\n    from x in values\n    group x by x % 2 into g\n    select g.Key;\n}\n",
            Formatter.Format(text));
    }

    [Fact]
    public void Query_WithPaging_StandsOnItsOwnLines()
    {
        var text = "func f(values: i32[]) -> IEnumerable<i32> {\n    return from x in values distinct by x % 3 orderby x skip 1 take 2 select x;\n}\n";

        Assert.Equal(
            "func f(values: i32[]) -> IEnumerable<i32> {\n    return\n    from x in values\n    distinct by x % 3\n    orderby x\n    skip 1\n    take 2\n    select x;\n}\n",
            Formatter.Format(text));
    }

    [Fact]
    public void Query_WithIndex_StaysOnTheFromLine()
    {
        var text = "func f(values: i32[]) -> IEnumerable<i32> {\n    return from x at i in values select x + i;\n}\n";

        Assert.Equal(
            "func f(values: i32[]) -> IEnumerable<i32> {\n    return\n    from x at i in values\n    select x + i;\n}\n",
            Formatter.Format(text));
    }

    [Fact]
    public void Query_WithAggregate_StandsOnItsOwnLine()
    {
        var text = "func f(values: i32[]) -> i32 {\n    return from x in values where x > 1 aggregate sum;\n}\n";

        Assert.Equal(
            "func f(values: i32[]) -> i32 {\n    return\n    from x in values\n    where x > 1\n    aggregate sum;\n}\n",
            Formatter.Format(text));
    }

    [Fact]
    public void Format_BreaksBeforeReverse()
    {
        var text = "func f(values: i32[]) -> i32 {\n    return from x in values orderby x reverse select x;\n}\n";

        Assert.Equal(
            "func f(values: i32[]) -> i32 {\n    return\n    from x in values\n    orderby x\n    reverse\n    select x;\n}\n",
            Formatter.Format(text));
    }

    [Fact]
    public void Format_BreaksBeforeEachWhere()
    {
        var text = "func f(values: i32[]) -> i32 {\n    return from x in values where x > 1 where x < 4 aggregate count;\n}\n";

        Assert.Equal(
            "func f(values: i32[]) -> i32 {\n    return\n    from x in values\n    where x > 1\n    where x < 4\n    aggregate count;\n}\n",
            Formatter.Format(text));
    }

    [Fact]
    public void Format_BreaksBeforeCollect()
    {
        var text = "func f(values: i32[]) -> i32[] {\n    return from x in values where x > 1 collect array;\n}\n";

        Assert.Equal(
            "func f(values: i32[]) -> i32[] {\n    return\n    from x in values\n    where x > 1\n    collect array;\n}\n",
            Formatter.Format(text));
    }

    [Fact]
    public void Format_BreaksBeforeChunk()
    {
        var text = "func f(values: i32[]) -> i32 {\n    return from x in values where x > 1 chunk 2;\n}\n";

        Assert.Equal(
            "func f(values: i32[]) -> i32 {\n    return\n    from x in values\n    where x > 1\n    chunk 2;\n}\n",
            Formatter.Format(text));
    }

    [Theory]
    [InlineData("min")]
    [InlineData("max")]
    [InlineData("average")]
    public void Format_BreaksBeforeAggregate(string kind)
    {
        var text = $"func f(values: i32[]) -> i32 {{\n    return from x in values where x > 1 aggregate {kind};\n}}\n";

        Assert.Equal(
            $"func f(values: i32[]) -> i32 {{\n    return\n    from x in values\n    where x > 1\n    aggregate {kind};\n}}\n",
            Formatter.Format(text));
    }

    [Fact]
    public void Query_WithNestedFrom_StandsOnItsOwnLine()
    {
        var text = "func f(values: i32[]) -> IEnumerable<i32> {\n    return from x in values from y in values select x + y;\n}\n";

        Assert.Equal(
            "func f(values: i32[]) -> IEnumerable<i32> {\n    return\n    from x in values\n    from y in values\n    select x + y;\n}\n",
            Formatter.Format(text));
    }

    [Fact]
    public void Query_AlreadyLaidOut_IsUnchanged()
    {
        var text = "func f(values: i32[]) -> IEnumerable<i32> {\n    return\n    from x in values\n    let y = x * 10\n    where y > 10\n    select y + x;\n}\n";

        Assert.Equal(text, Formatter.Format(text));
    }
}
