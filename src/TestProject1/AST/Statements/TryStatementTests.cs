using Microsoft.VisualStudio.TestTools.UnitTesting;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Statements;

namespace TestProject1.AST.Statements;

[TestClass]
public class TryStatementTests : ParserTestBase
{
    private static CatchStatement CatchOf(string src)
    {
        var (nodes, errors) = ParseAndGetNodes(src);
        Assert.AreEqual(0, errors.Count);

        var function = (FunctionDefinition)nodes.Single();
        var statement = (TryStatement)function.Body!.Children.First();
        return statement.Catches.Single();
    }

    [TestMethod]
    public void Catch_With_When_Filter_Parses_Filter_And_Body()
    {
        var src = "func test() { try { } catch (e: Exception) when (e.Message == \"x\") { none; } }";
        var catchStatement = CatchOf(src);

        Assert.IsNotNull(catchStatement.Filter);
        Assert.AreEqual(1, catchStatement.Body.Children.Count);
        Assert.IsTrue(catchStatement.Span is { } span && span.Start == src.IndexOf("catch", StringComparison.Ordinal));
    }

    [TestMethod]
    public void Catch_Without_When_Has_No_Filter()
    {
        var catchStatement = CatchOf("func test() { try { } catch (e: Exception) { none; } }");

        Assert.IsNull(catchStatement.Filter);
    }

    [TestMethod]
    public void When_Without_OpenParen_ReportsErrorAtWhen_And_KeepsBody()
    {
        var src = "func test() { try { } catch (e: Exception) when { none; } }";
        var (nodes, errors) = ParseAndGetNodes(src);

        var error = errors.Single(m => m.Text == "Expected '(' after 'when'");
        Assert.AreEqual(src.IndexOf("when", StringComparison.Ordinal) + 1, error.Range!.StartColumnNumber);

        var function = (FunctionDefinition)nodes.Single();
        var statement = (TryStatement)function.Body!.Children.First();
        var catchStatement = statement.Catches.Single();
        Assert.IsNull(catchStatement.Filter);
        Assert.AreEqual(1, catchStatement.Body.Children.Count);
    }

    [TestMethod]
    public void When_WithoutExpression_ReportsErrorAtWhen()
    {
        var src = "func test() { try { } catch (e: Exception) when () { none; } }";
        var (_, errors) = ParseAndGetNodes(src);

        var error = errors.Single(m => m.Text == "Expected a filter expression after 'when'");
        Assert.AreEqual(src.IndexOf("when", StringComparison.Ordinal) + 1, error.Range!.StartColumnNumber);
    }

    [TestMethod]
    public void When_WithoutCloseParen_ReportsErrorAtWhen_And_KeepsFilter()
    {
        var src = "func test() { try { } catch (e: Exception) when (e.Message == \"x\" { none; } }";
        var (nodes, errors) = ParseAndGetNodes(src);

        var error = errors.Single(m => m.Text == "Expected ')' after the filter expression");
        Assert.AreEqual(src.IndexOf("when", StringComparison.Ordinal) + 1, error.Range!.StartColumnNumber);

        var function = (FunctionDefinition)nodes.Single();
        var statement = (TryStatement)function.Body!.Children.First();
        Assert.IsNotNull(statement.Catches.Single().Filter);
    }
}
