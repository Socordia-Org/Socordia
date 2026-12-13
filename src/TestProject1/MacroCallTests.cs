using Microsoft.VisualStudio.TestTools.UnitTesting;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Literals;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.AST.Statements.Loops;
using Socordia.CodeAnalysis.AST.TypeNames;
using Socordia.CodeAnalysis.Macros;
using Socordia.CodeAnalysis.Parsing;

namespace TestProject1;

[TestClass]
public class MacroCallTests : ParserTestBase
{
    [TestMethod]
    public void MacroCall_WithArguments_ParsesAsMacroCallExpression()
    {
        var (node, errors) = ParseAndGetNode("func main() { let x = #todo(\"later\"); }");

        Assert.AreEqual(0, errors.Count);
        var call = FindMacroCall(node);
        Assert.AreEqual("todo", call.Callee.Name);
        Assert.AreEqual(1, call.Arguments.Count());
    }

    [TestMethod]
    public void MacroCall_WithoutArguments_ParsesWithNoArguments()
    {
        var (node, errors) = ParseAndGetNode("func main() { let x = #now(); }");

        Assert.AreEqual(0, errors.Count);
        var call = FindMacroCall(node);
        Assert.AreEqual("now", call.Callee.Name);
        Assert.AreEqual(0, call.Arguments.Count());
    }

    [TestMethod]
    public void QuasiQuote_ParsesBodyAsQuotedStatements()
    {
        var (node, errors) = ParseAndGetNode("func main() { let q = <[ let y = 1; ]>; }");

        Assert.AreEqual(0, errors.Count);
        var quote = FindNode<QuasiQuote>(node);
        Assert.AreEqual(1, quote.Body.Count());
    }

    [TestMethod]
    public void Placeholder_InQuasiQuote_ParsesAsPlaceholderNode()
    {
        var (node, errors) = ParseAndGetNode("func main() { let q = <[ let y = $value; ]>; }");

        Assert.AreEqual(0, errors.Count);
        var placeholder = FindNode<Placeholder>(node);
        Assert.AreEqual("value", placeholder.Name.Name);
    }

    [TestMethod]
    public void Expansion_ReplacesCallWithSubstitutedTemplate()
    {
        var unit = CompilationUnit.FromText(
            "macro twice(x: i32) { <[ $x + $x; ]>; }\nfunc main() { let y = #twice(1); }");
        Expand(unit);

        Assert.AreEqual(0, unit.Messages.Count(m => m.ToString().Contains("error")));
        var function = unit.Declarations.Children.OfType<FunctionDefinition>().Single();
        Assert.IsNull(FindOrNull<MacroCallExpression>(function));
        var sum = FindNode<BinaryOperatorExpression>(function);
        Assert.AreEqual("+", sum.Operator);
        Assert.AreEqual(1, ((LiteralNode)sum.Left).Value);
        Assert.AreEqual(1, ((LiteralNode)sum.Right).Value);
    }

    [TestMethod]
    public void Expansion_UnknownMacro_ReportsError()
    {
        var unit = CompilationUnit.FromText("func main() { let y = #missing(1); }");
        Expand(unit);

        Assert.IsTrue(unit.Messages.Any(m => m.ToString().Contains("Unknown macro 'missing'")));
    }

    [TestMethod]
    public void Expansion_WrongArgumentCount_ReportsError()
    {
        var unit = CompilationUnit.FromText(
            "macro twice(x: i32) { <[ $x; ]>; }\nfunc main() { let y = #twice(1, 2); }");
        Expand(unit);

        Assert.IsTrue(unit.Messages.Any(m => m.ToString().Contains("expects 1 argument(s) but got 2")));
    }

    [TestMethod]
    public void Expansion_SelfRecursion_StopsAtDepthLimit()
    {
        var unit = CompilationUnit.FromText(
            "macro loop(x: i32) { <[ #loop($x); ]>; }\nfunc main() { let y = #loop(1); }");
        Expand(unit);

        Assert.IsTrue(unit.Messages.Any(m => m.ToString().Contains("exceeds the maximum depth")));
    }

    [TestMethod]
    public void SystemMacro_Todo_ExpandsToItsMessage()
    {
        var unit = CompilationUnit.FromText(
            "macro todo(message: string) { <[ $message; ]>; }\nfunc main() { #todo(\"later\"); }");
        Expand(unit);

        Assert.AreEqual(0, unit.Messages.Count(m => m.ToString().Contains("error")));
        Assert.IsNull(FindOrNull<MacroCallExpression>(unit.Declarations));
    }

    [TestMethod]
    public void SystemMacro_Dbg_ReturnsItsArgument()
    {
        var unit = CompilationUnit.FromText(
            "macro dbg(expr: i32) { <[ $expr; ]>; }\nfunc main() { let v = #dbg(7); }");
        Expand(unit);

        Assert.AreEqual(0, unit.Messages.Count(m => m.ToString().Contains("error")));
        Assert.IsNull(FindOrNull<MacroCallExpression>(unit.Declarations));
        var function = unit.Declarations.Children.OfType<FunctionDefinition>().Single();
        Assert.AreEqual(7, ((LiteralNode)FindNode<VariableStatement>(function).Initializer).Value);
    }

    [TestMethod]
    public void BlockMacro_Unless_SplicesBlockIntoIf()
    {
        var unit = CompilationUnit.FromText(
            "macro unless(condition: bool, body: block) { <[ if (!$condition) { $body; } ]>; }\n"
            + "func main() { #unless(false) { let a = 1; } }");
        Expand(unit);

        Assert.AreEqual(0, unit.Messages.Count(m => m.ToString().Contains("error")));
        Assert.IsNull(FindOrNull<MacroCallExpression>(unit.Declarations));
        Assert.IsNotNull(FindOrNull<VariableStatement>(unit.Declarations.Children.OfType<FunctionDefinition>().Single()));
    }

    [TestMethod]
    public void BlockMacro_DebugOnly_DropsBlockOutsideDebugBuild()
    {
        var unit = CompilationUnit.FromText(
            "macro debug_only(body: block) { <[ $body; ]>; }\n"
            + "func main() { #debug_only { let a = 1; } }");
        var expander = new MacroExpander(unit.Messages, isDebug: false);
        expander.Collect(unit.Declarations);
        expander.Expand(unit.Declarations);

        Assert.AreEqual(0, unit.Messages.Count(m => m.ToString().Contains("error")));
        Assert.IsNull(FindOrNull<VariableStatement>(unit.Declarations.Children.OfType<FunctionDefinition>().Single()));
    }

    [TestMethod]
    public void Hygiene_TemplateLocal_GetsFreshNameForEachExpansion()
    {
        var unit = CompilationUnit.FromText(
            "macro swap_twice(x: i32) { <[ let __tmp = $x; ]>; }\n"
            + "func main() { #swap_twice(1); #swap_twice(2); }");
        Expand(unit);

        var names = unit.Declarations.Children.OfType<FunctionDefinition>().Single().Body!.Children
            .OfType<VariableStatement>().Select(v => v.Name).ToList();
        Assert.AreEqual(2, names.Count);
        Assert.AreNotEqual(names[0], names[1]);
        Assert.IsTrue(names.All(n => n.StartsWith("__tmp_", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void SystemMacro_Swap_ExpandsToThreeStatements()
    {
        var unit = CompilationUnit.FromText(
            "macro swap(a: i32, b: i32) { <[ let __tmp = $a; $a = $b; $b = __tmp; ]>; }\n"
            + "func main() { let x = 1; let y = 2; #swap(x, y); }");
        Expand(unit);

        Assert.AreEqual(0, unit.Messages.Count(m => m.ToString().Contains("error")));
        Assert.IsNull(FindOrNull<MacroCallExpression>(unit.Declarations));
        var body = unit.Declarations.Children.OfType<FunctionDefinition>().Single().Body!;
        Assert.AreEqual(5, body.Children.Count);
    }

    [TestMethod]
    public void SystemMacro_Repeat_WrapsBlockInWhileLoop()
    {
        var unit = CompilationUnit.FromText(
            "macro repeat(count: i32, body: block) { <[ let __i = 0; while (__i < $count) { $body; __i = __i + 1; } ]>; }\n"
            + "func main() { #repeat(3) { let a = 1; } }");
        Expand(unit);

        Assert.AreEqual(0, unit.Messages.Count(m => m.ToString().Contains("error")));
        Assert.IsNull(FindOrNull<MacroCallExpression>(unit.Declarations));
        var function = unit.Declarations.Children.OfType<FunctionDefinition>().Single();
        Assert.IsNotNull(FindOrNull<WhileStatement>(function));
        Assert.IsNotNull(FindOrNull<VariableStatement>(function));
    }

    [TestMethod]
    public void Expansion_NestedCallInExpressionPosition_IsFullyExpanded()
    {
        var unit = CompilationUnit.FromText(
            "macro inner(x: i32) { <[ $x + 1; ]>; }\nmacro outer(x: i32) { <[ #inner($x); ]>; }\n"
            + "func main() { let y = #outer(5); }");
        Expand(unit);

        Assert.AreEqual(0, unit.Messages.Count(m => m.ToString().Contains("error")));
        var function = unit.Declarations.Children.OfType<FunctionDefinition>().Single();
        Assert.IsNull(FindOrNull<MacroCallExpression>(function));
        Assert.IsNotNull(FindOrNull<BinaryOperatorExpression>(function));
    }

    [TestMethod]
    public void SystemMacro_Timeit_WrapsBlockWithStopwatch()
    {
        var unit = CompilationUnit.FromText(
            "macro timeit(body: block) { <[ let __sw = System.Diagnostics.Stopwatch.StartNew(); $body; System.Console.WriteLine(__sw.Elapsed); ]>; }\n"
            + "func main() { #timeit { let a = 1; } }");
        Expand(unit);

        Assert.AreEqual(0, unit.Messages.Count(m => m.ToString().Contains("error")));
        Assert.IsNull(FindOrNull<MacroCallExpression>(unit.Declarations));
        var function = unit.Declarations.Children.OfType<FunctionDefinition>().Single();
        Assert.IsNotNull(FindOrNull<VariableStatement>(function));
    }

    [TestMethod]
    public void SystemMacro_WithLock_WrapsBlockInTryFinally()
    {
        var unit = CompilationUnit.FromText(
            "macro with_lock(target: object, body: block) { <[ System.Threading.Monitor.Enter($target); try { $body; } finally { System.Threading.Monitor.Exit($target); } ]>; }\n"
            + "func main() { let o = 1; #with_lock(o) { let a = 1; } }");
        Expand(unit);

        Assert.AreEqual(0, unit.Messages.Count(m => m.ToString().Contains("error")));
        Assert.IsNull(FindOrNull<MacroCallExpression>(unit.Declarations));
        var function = unit.Declarations.Children.OfType<FunctionDefinition>().Single();
        Assert.IsNotNull(FindOrNull<TryStatement>(function));
    }

    [TestMethod]
    public void SystemMacro_Defer_MovesBodyToEndOfBlock()
    {
        var unit = CompilationUnit.FromText(
            "macro defer(body: block) { <[ $body; ]>; }\n"
            + "func main() { #defer { let a = 1; } let b = 2; }");
        Expand(unit);

        Assert.AreEqual(0, unit.Messages.Count(m => m.ToString().Contains("error")));
        var body = unit.Declarations.Children.OfType<FunctionDefinition>().Single().Body!;
        var names = body.Children.OfType<VariableStatement>().Select(v => v.Name).ToList();
        Assert.AreEqual(2, names.Count);
        Assert.AreEqual("b", names[0]);
        Assert.AreEqual("a", names[1]);
    }

    [TestMethod]
    public void SystemMacro_Using_BindsNameAndDisposesInFinally()
    {
        var unit = CompilationUnit.FromText(
            "func main() { #use(f = open()) { let a = f; } }");
        Expand(unit);

        Assert.AreEqual(0, unit.Messages.Count(m => m.ToString().Contains("error")));
        Assert.IsNull(FindOrNull<MacroCallExpression>(unit.Declarations));
        var function = unit.Declarations.Children.OfType<FunctionDefinition>().Single();
        Assert.IsNotNull(FindOrNull<TryStatement>(function));
        var names = function.Body!.Children.OfType<VariableStatement>().Select(v => v.Name).ToList();
        Assert.AreEqual("f", names[0]);
    }

    [TestMethod]
    public void SystemMacro_Nameof_ReturnsIdentifierAsString()
    {
        var unit = CompilationUnit.FromText("func main() { let s = #nameof(total); }");
        Expand(unit);

        Assert.AreEqual(0, unit.Messages.Count(m => m.ToString().Contains("error")));
        Assert.IsNull(FindOrNull<MacroCallExpression>(unit.Declarations));
        var variable = FindNode<VariableStatement>(unit.Declarations.Children.OfType<FunctionDefinition>().Single());
        Assert.AreEqual("total", ((LiteralNode)variable.Initializer).Value);
    }

    [TestMethod]
    public void SystemMacro_Nameof_QualifiedNameUsesLastSegment()
    {
        var unit = CompilationUnit.FromText("func main() { let s = #nameof(config.total); }");
        Expand(unit);

        Assert.AreEqual(0, unit.Messages.Count(m => m.ToString().Contains("error")));
        var variable = FindNode<VariableStatement>(unit.Declarations.Children.OfType<FunctionDefinition>().Single());
        Assert.AreEqual("total", ((LiteralNode)variable.Initializer).Value);
    }

    [TestMethod]
    public void SystemMacro_StaticAssert_TrueExpandsToNothing()
    {
        var unit = CompilationUnit.FromText("func main() { #static_assert(true, \"ok\"); }");
        Expand(unit);

        Assert.AreEqual(0, unit.Messages.Count(m => m.ToString().Contains("error")));
        Assert.IsNull(FindOrNull<MacroCallExpression>(unit.Declarations));
    }

    [TestMethod]
    public void SystemMacro_StaticAssert_FalseReportsCompileError()
    {
        var unit = CompilationUnit.FromText("func main() { #static_assert(false, \"must hold\"); }");
        Expand(unit);

        Assert.IsTrue(unit.Messages.Any(m => m.ToString().Contains("Static assertion failed: must hold")));
    }

    [TestMethod]
    public void SystemMacro_Deprecated_WarnsOnCall()
    {
        var unit = CompilationUnit.FromText(
            "func old() { #deprecated(\"use new\"); }\nfunc main() { old(); }");
        Expand(unit);

        Assert.AreEqual(0, unit.Messages.Count(m => m.ToString().Contains("error")));
        Assert.IsTrue(unit.Messages.Any(m => m.Text.Contains("old") && m.Text.Contains("use new")));
    }

    [TestMethod]
    public void SystemMacro_EnumToString_GeneratesNameFunction()
    {
        var unit = CompilationUnit.FromText(
            "enum Color { Red, Green }\nfunc main() { #enum_to_string(Color); }");
        Expand(unit);

        Assert.AreEqual(0, unit.Messages.Count(m => m.ToString().Contains("error")));
        var functions = unit.Declarations.Children.OfType<FunctionDefinition>()
            .Select(f => f.Signature.Name.Name).ToList();
        Assert.IsTrue(functions.Contains("Color_to_string"));
    }

    [TestMethod]
    public void SystemMacro_Memoize_AddsCacheCheckToFunction()
    {
        var unit = CompilationUnit.FromText(
            "func square(n: i32): i32 { #memoize(); return n * n; }\nfunc main() { let x = square(3); }");
        Expand(unit);

        Assert.AreEqual(0, unit.Messages.Count(m => m.ToString().Contains("error")));
        Assert.IsNull(FindOrNull<MacroCallExpression>(unit.Declarations));
        var function = unit.Declarations.Children.OfType<FunctionDefinition>().First();
        Assert.IsNotNull(FindOrNull<IfStatement>(function));
    }

    [TestMethod]
    public void SystemMacro_Memoize_UsesSignatureTypesForCache()
    {
        var unit = CompilationUnit.FromText(
            "func known(name: string): bool { #memoize(); return true; }\nfunc main() { let x = known(\"a\"); }");
        Expand(unit);

        Assert.AreEqual(0, unit.Messages.Count(m => m.ToString().Contains("error")));
        var cache = unit.Declarations.Children.OfType<VariableStatement>().Single(v => v.Name == "known__cache");
        Assert.AreEqual("Dictionary", cache.Type!.ToString());
        Assert.AreEqual("string", ((GenericTypeName)cache.Type).GenericArguments[0].ToString());
        Assert.AreEqual("bool", ((GenericTypeName)cache.Type).GenericArguments[1].ToString());
    }

    private static void Expand(CompilationUnit unit)
    {
        var expander = new MacroExpander(unit.Messages, isDebug: true);
        expander.Collect(unit.Declarations);
        expander.Expand(unit.Declarations);
    }

    private static T? FindOrNull<T>(AstNode node) where T : AstNode
    {
        if (node is T match)
        {
            return match;
        }

        foreach (var child in node.Children)
        {
            var found = FindOrNull<T>(child);
            if (found is not null)
            {
                return found;
            }
        }

        return null;
    }

    private static T FindNode<T>(AstNode node) where T : AstNode
    {
        if (node is T match)
        {
            return match;
        }

        foreach (var child in node.Children)
        {
            var found = TryFindNode<T>(child);
            if (found is not null)
            {
                return found;
            }
        }

        return null!;
    }

    private static T? TryFindNode<T>(AstNode node) where T : AstNode
    {
        if (node is T match)
        {
            return match;
        }

        foreach (var child in node.Children)
        {
            var found = TryFindNode<T>(child);
            if (found is not null)
            {
                return found;
            }
        }

        return null;
    }

    // Depth-first search over the children, returning the first macro call in the tree.
    private static MacroCallExpression FindMacroCall(AstNode node)
    {
        if (node is MacroCallExpression call)
        {
            return call;
        }

        foreach (var child in node.Children)
        {
            var found = FindMacroCall(child);
            if (found is not null)
            {
                return found;
            }
        }

        return null!;
    }
}
