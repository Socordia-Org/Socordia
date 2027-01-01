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
            "@BuiltIn(\"debug_only\")\nmacro debug_only(body: block) { <[ $body; ]>; }\n"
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
        // `$` cannot appear in a source identifier, so the fresh names cannot clash with the caller's.
        Assert.IsTrue(names.All(n => n.StartsWith("tmp$", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void Hygiene_LocalWithoutPrefix_IsRenamedToo()
    {
        var unit = CompilationUnit.FromText(
            "macro set(x: i32) { <[ let tmp = $x; print(tmp); ]>; }\nfunc main() { let tmp = 5; #set(1); }");
        Expand(unit);

        var body = unit.Declarations.Children.OfType<FunctionDefinition>().Single().Body!;
        var names = body.Children.OfType<VariableStatement>().Select(v => v.Name).ToList();
        CollectionAssert.AreEqual(new[] { "tmp", names[1] }, names);
        Assert.AreNotEqual("tmp", names[1]);
        var printed = (Identifier)FindNode<CallExpression>(body).Arguments.Single();
        Assert.AreEqual(names[1], printed.Name);
    }

    [TestMethod]
    public void Hygiene_ArgumentWithSameNameAsTemplateLocal_KeepsCallerVariable()
    {
        var unit = CompilationUnit.FromText(
            "macro show(x: i32) { <[ let tmp = 0; print($x); ]>; }\nfunc main() { let tmp = 5; #show(tmp); }");
        Expand(unit);

        var body = unit.Declarations.Children.OfType<FunctionDefinition>().Single().Body!;
        var printed = (Identifier)FindNode<CallExpression>(body).Arguments.Single();
        Assert.AreEqual("tmp", printed.Name);
    }

    [TestMethod]
    public void Deprecated_CallBeforeDeclaration_IsWarned()
    {
        var unit = CompilationUnit.FromText(
            "func main() { let x = 1 + old(); }\nfunc old(): i32 { #deprecated(\"use new\"); return 1; }");
        Expand(unit);

        Assert.AreEqual(1, unit.Messages.Count(m => m.Severity == MessageSeverity.Warning && m.Text.Contains("old")));
    }

    [TestMethod]
    public void Deprecated_CallInOtherUnit_IsWarned()
    {
        var library = CompilationUnit.FromText("func old() { #deprecated(\"use new\"); }");
        var program = CompilationUnit.FromText("func main() { old(); }");
        var messages = new List<Message>();
        var expander = new MacroExpander(messages, isDebug: true);
        expander.Collect(library.Declarations);
        expander.Collect(program.Declarations);
        expander.Expand(program.Declarations);
        expander.Expand(library.Declarations);

        Assert.IsTrue(messages.Any(m => m.Severity == MessageSeverity.Warning && m.Text.Contains("use new")));
    }

    [TestMethod]
    public void Error_HasPositionOfTheCall()
    {
        var unit = CompilationUnit.FromText("func main() {\n    #missing(1);\n}");
        var expander = new MacroExpander(unit.Messages, isDebug: true);
        expander.Collect(unit.Declarations);
        expander.Expand(unit.Declarations, unit.Document);

        var error = unit.Messages.Single(m => m.Text.Contains("Unknown macro"));
        Assert.IsNotNull(error.Range);
        Assert.AreEqual(2, error.Range!.StartLineNumber);
        StringAssert.StartsWith(error.ToString(), "inline.sc:2:");
    }

    [TestMethod]
    public void Error_InsideExpansion_NamesTheMacro()
    {
        var unit = CompilationUnit.FromText("macro outer(x: i32) { <[ #missing($x); ]>; }\nfunc main() { #outer(1); }");
        Expand(unit);

        Assert.IsTrue(unit.Messages.Any(m => m.Text.Contains("Unknown macro 'missing'") && m.Text.Contains("'#outer'")));
    }

    [TestMethod]
    public void Collect_DuplicateLocalMacro_IsError()
    {
        var unit = CompilationUnit.FromText("macro m(x: i32) { <[ $x; ]>; }\nmacro m(x: i32) { <[ $x; ]>; }");
        Expand(unit);

        Assert.IsTrue(unit.Messages.Any(m => m.Severity == MessageSeverity.Error && m.Text.Contains("more than once")));
    }

    [TestMethod]
    public void Collect_LocalMacroWithReferencedName_IsError()
    {
        var local = CompilationUnit.FromText("macro m(x: i32) { <[ $x + 1; ]>; }\nfunc main() { let y = #m(1); }");
        var library = CompilationUnit.FromText("macro m(x: i32) { <[ $x * 2; ]>; }");
        var messages = new List<Message>();
        var expander = new MacroExpander(messages, isDebug: true);
        expander.Collect(local.Declarations);
        expander.Collect(library.Declarations, fromReference: true);
        expander.Expand(local.Declarations);

        Assert.IsTrue(messages.Any(m => m.Severity == MessageSeverity.Error && m.Text.Contains("already declared in this compilation")));
    }

    [TestMethod]
    public void Collect_LocalMacroWithReferencedName_IsNotExpandedWithLocalBody()
    {
        var local = CompilationUnit.FromText("macro m(x: i32) { <[ $x + 1; ]>; }\nfunc main() { let y = #m(1); }");
        var library = CompilationUnit.FromText("macro m(x: i32) { <[ $x * 2; ]>; }");
        var expander = new MacroExpander(local.Messages, isDebug: true);
        expander.Collect(local.Declarations);
        expander.Collect(library.Declarations, fromReference: true);
        expander.Expand(local.Declarations);

        Assert.IsNotNull(FindOrNull<BinaryOperatorExpression>(local.Declarations));
        Assert.AreEqual("+", FindNode<BinaryOperatorExpression>(local.Declarations).Operator);
    }

    private static string? EvaluateTyped(string body, Dictionary<string, string> types)
    {
        var unit = CompilationUnit.FromText("macro m(x: expr, y: expr) { " + body + " }");
        var macro = unit.Declarations.Children.OfType<MacroDeclaration>().Single();
        return CompileTimeEvaluator.Expand(macro.Body, types)?.Trim();
    }

    private static string? EvaluateTypedInfo(string body, MacroTypeInfo info)
    {
        var unit = CompilationUnit.FromText("macro m(x: expr) { " + body + " }");
        Assert.AreEqual(0, unit.Messages.Count(m => m.Severity == MessageSeverity.Error),
            string.Join("\n", unit.Messages));
        var macro = unit.Declarations.Children.OfType<MacroDeclaration>().Single();
        return CompileTimeEvaluator.Expand(macro.Body,
            new Dictionary<string, MacroTypeInfo> { ["x"] = info })?.Trim();
    }

    [TestMethod]
    public void TypedMacro_HasMember_KnownMember_TakesBranch()
    {
        var result = EvaluateTypedInfo(
            "if (#hasMember($x, \"Length\")) { <[ 1; ]>; } else { <[ 0; ]>; }",
            new MacroTypeInfo("String", members: ["Length", "Substring"], interfaces: ["IComparable"]));

        Assert.AreEqual("1;", result);
    }

    [TestMethod]
    public void TypedMacro_HasMember_MissingMember_TakesElse()
    {
        var result = EvaluateTypedInfo(
            "if (#hasMember($x, \"Nope\")) { <[ 1; ]>; } else { <[ 0; ]>; }",
            new MacroTypeInfo("String", members: ["Length"]));

        Assert.AreEqual("0;", result);
    }

    [TestMethod]
    public void TypedMacro_HasMember_UnknownMembers_TakesElse()
    {
        var result = EvaluateTypedInfo(
            "if (#hasMember($x, \"Length\")) { <[ 1; ]>; } else { <[ 0; ]>; }",
            MacroTypeInfo.FromName("String"));

        Assert.AreEqual("0;", result);
    }

    [TestMethod]
    public void TypedMacro_Implements_SimpleAndFullName_Match()
    {
        var info = new MacroTypeInfo("List", members: ["Add"], interfaces: ["System.Collections.IList", "ICloneable"]);

        Assert.AreEqual("1;", EvaluateTypedInfo(
            "if (#implements($x, \"IList\")) { <[ 1; ]>; } else { <[ 0; ]>; }", info));
        Assert.AreEqual("1;", EvaluateTypedInfo(
            "if (#implements($x, \"System.Collections.IList\")) { <[ 1; ]>; } else { <[ 0; ]>; }", info));
        Assert.AreEqual("0;", EvaluateTypedInfo(
            "if (#implements($x, \"IDisposable\")) { <[ 1; ]>; } else { <[ 0; ]>; }", info));
    }

    [TestMethod]
    public void TypedMacro_Implements_UnknownInterfaces_TakesElse()
    {
        var result = EvaluateTypedInfo(
            "if (#implements($x, \"IList\")) { <[ 1; ]>; } else { <[ 0; ]>; }",
            MacroTypeInfo.FromName("List"));

        Assert.AreEqual("0;", result);
    }

    [TestMethod]
    public void TypedMacro_HasMember_CombinedWithTypeof()
    {
        var info = new MacroTypeInfo("String", members: ["Length"]);

        Assert.AreEqual("1;", EvaluateTypedInfo(
            "if ((#typeof($x) == \"string\") && (#hasMember($x, \"Length\"))) { <[ 1; ]>; } else { <[ 0; ]>; }", info));
        Assert.AreEqual("0;", EvaluateTypedInfo(
            "if ((#typeof($x) == \"i32\") && (#hasMember($x, \"Length\"))) { <[ 1; ]>; } else { <[ 0; ]>; }", info));
    }

    private static CompileTimeExpansion? EvaluateNode(string body, string source)
    {
        var unit = CompilationUnit.FromText("macro m(x: expr) { " + body + " }");
        Assert.AreEqual(0, unit.Messages.Count(m => m.Severity == MessageSeverity.Error),
            string.Join("\n", unit.Messages));
        var macro = unit.Declarations.Children.OfType<MacroDeclaration>().Single();
        return CompileTimeEvaluator.Expand(macro.Body,
            new Dictionary<string, string> { ["x"] = "Int32" },
            new Dictionary<string, string> { ["x"] = source });
    }

    [TestMethod]
    public void MatchNode_CallExpressionPattern_CapturesArguments()
    {
        var result = EvaluateNode(
            "match_node($x) { CallExpression { Callee: Identifier { Name: \"print\" }, Arguments: (arg,) } => <[ print($arg); ]>, _ => <[ 0; ]> }",
            "print(42)");

        Assert.IsNotNull(result);
        Assert.AreEqual("print($arg);", result.Source.Trim());
        Assert.AreEqual("42", result.Bindings["arg"]);
    }

    [TestMethod]
    public void MatchNode_BinaryExpression_CapturesOperands()
    {
        var result = EvaluateNode(
            "match_node($x) { BinaryOperatorExpression { Operator: \"+\", Left: (a), Right: (b) } => <[ $a - $b; ]>, _ => <[ 0; ]> }",
            "1 + 2");

        Assert.IsNotNull(result);
        Assert.AreEqual("$a - $b;", result.Source.Trim());
        Assert.AreEqual("1", result.Bindings["a"]);
        Assert.AreEqual("2", result.Bindings["b"]);
    }

    [TestMethod]
    public void MatchNode_ConstantAndRangePatterns_MatchLiteralValues()
    {
        Assert.AreEqual("42;", EvaluateNode(
            "match_node($x) { LiteralNode { Value: 42 } => <[ 42; ]>, _ => <[ 0; ]> }", "42")!.Source.Trim());
        Assert.AreEqual("true;", EvaluateNode(
            "match_node($x) { LiteralNode { Value: 1..10 } => <[ true; ]>, _ => <[ false; ]> }", "5")!.Source.Trim());
        Assert.AreEqual("false;", EvaluateNode(
            "match_node($x) { LiteralNode { Value: 1..10 } => <[ true; ]>, _ => <[ false; ]> }", "11")!.Source.Trim());
    }

    [TestMethod]
    public void MatchNode_NoMatchingArm_ReturnsNull()
    {
        var result = EvaluateNode(
            "match_node($x) { Identifier => <[ 1; ]>, _ when false => <[ 2; ]> }", "42");

        Assert.IsNull(result);
    }

    [TestMethod]
    public void MatchNode_TypedMacroExpandsWithCapturedArgument()
    {
        var unit = CompilationUnit.FromText(
            "@Typed\nmacro emit(x: expr) { match_node($x) { CallExpression { Callee: Identifier { Name: \"print\" }, Arguments: (arg,) } => <[ print($arg); ]>, _ => <[ 0; ]> } }\nfunc main() { #emit(print(42)); }");
        Assert.AreEqual(0, unit.Messages.Count(m => m.Severity == MessageSeverity.Error),
            string.Join("\n", unit.Messages));
        var expander = new MacroExpander(unit.Messages, isDebug: true);
        expander.Collect(unit.Declarations);
        expander.Expand(unit.Declarations);
        var call = FindNode<MacroCallExpression>(unit.Declarations.Children.OfType<FunctionDefinition>().Single());

        var result = expander.ExpandTypedBody(call, new Dictionary<string, string> { ["x"] = "Unit" });

        Assert.IsNotNull(result);
        Assert.IsTrue(unit.Messages.Count(m => m.Severity == MessageSeverity.Error) == 0,
            string.Join("\n", unit.Messages));
        var print = FindNode<CallExpression>(result![0]);
        Assert.AreEqual("print", print.Callee.Name);
        Assert.AreEqual(42, ((LiteralNode)print.Arguments.Single()).Value);
    }

    [TestMethod]
    public void Evaluator_AcceptsSocordiaAndDotnetTypeNames()
    {
        var types = new Dictionary<string, string> { ["x"] = "Int32[]" };

        Assert.AreEqual("1;", EvaluateTyped("if (#typeof($x) == \"i32[]\") { <[ 1; ]>; } else { <[ 2; ]>; }", types));
        Assert.AreEqual("1;", EvaluateTyped("if (#typeof($x) == \"Int32[]\") { <[ 1; ]>; } else { <[ 2; ]>; }", types));
    }

    [TestMethod]
    public void Evaluator_HandlesNotEqualAndLogicalOperators()
    {
        var types = new Dictionary<string, string> { ["x"] = "Int32", ["y"] = "String" };

        Assert.AreEqual("1;", EvaluateTyped(
            "if ((#typeof($x) == \"i32\") && (#typeof($y) != \"i32\")) { <[ 1; ]>; } else { <[ 2; ]>; }", types));
        Assert.AreEqual("2;", EvaluateTyped(
            "if (!(#typeof($x) == \"i32\") || (#typeof($y) == \"bool\")) { <[ 1; ]>; } else { <[ 2; ]>; }", types));
    }

    [TestMethod]
    public void Evaluator_ElseIfChain_ChoosesMatchingBranch()
    {
        var types = new Dictionary<string, string> { ["x"] = "String" };

        Assert.AreEqual("2;", EvaluateTyped(
            "if (#typeof($x) == \"i32\") { <[ 1; ]>; } else if (#typeof($x) == \"string\") { <[ 2; ]>; } else { <[ 3; ]>; }",
            types));
    }

    [TestMethod]
    public void Evaluator_IsDebug_IsKnownAtCompileTime()
    {
        var types = new Dictionary<string, string> { [CompileTimeEvaluator.IsDebugKey] = "false" };

        Assert.AreEqual("2;", EvaluateTyped("if (isDebug) { <[ 1; ]>; } else { <[ 2; ]>; }", types));
    }

    [TestMethod]
    public void TypedMacro_ArgumentOfWrongDeclaredType_IsError()
    {
        var unit = CompilationUnit.FromText(
            "@Typed\nmacro twice(n: i32) { <[ $n + $n; ]>; }\nfunc main() { let s = #twice(\"a\"); }");
        var expander = new MacroExpander(unit.Messages, isDebug: true);
        expander.Collect(unit.Declarations);
        expander.Expand(unit.Declarations);
        var call = FindNode<MacroCallExpression>(unit.Declarations.Children.OfType<FunctionDefinition>().Single());

        var result = expander.ExpandTypedBody(call, new Dictionary<string, string> { ["n"] = "String" });

        Assert.IsNull(result);
        Assert.IsTrue(unit.Messages.Any(m => m.Text.Contains("must be 'i32', but is 'string'")));
    }

    [TestMethod]
    public void TypedMacro_ArgumentOfDeclaredType_Expands()
    {
        var unit = CompilationUnit.FromText(
            "@Typed\nmacro twice(n: i32) { <[ $n + $n; ]>; }\nfunc main() { let s = #twice(2); }");
        var expander = new MacroExpander(unit.Messages, isDebug: true);
        expander.Collect(unit.Declarations);
        expander.Expand(unit.Declarations);
        var call = FindNode<MacroCallExpression>(unit.Declarations.Children.OfType<FunctionDefinition>().Single());

        var result = expander.ExpandTypedBody(call, new Dictionary<string, string> { ["n"] = "Int32" });

        Assert.AreEqual(1, result!.Count);
    }

    [TestMethod]
    public void MacroNamedDefer_WithoutAttribute_IsNotDeferred()
    {
        var unit = CompilationUnit.FromText(
            "macro defer(body: block) { <[ $body; ]>; }\nfunc main() { #defer { let a = 1; } let b = 2; }");
        Expand(unit);

        var body = unit.Declarations.Children.OfType<FunctionDefinition>().Single().Body!;
        Assert.IsNull(FindOrNull<TryStatement>(body));
        CollectionAssert.AreEqual(new[] { "a", "b" }, body.Children.OfType<VariableStatement>().Select(v => v.Name).ToList());
    }

    [TestMethod]
    public void DeferredAttribute_WorksForAnyName()
    {
        var unit = CompilationUnit.FromText(
            "@BuiltIn(\"defer\")\nmacro later(body: block) { <[ $body; ]>; }\nfunc main() { #later { let a = 1; } let b = 2; }");
        Expand(unit);

        Assert.IsNotNull(FindOrNull<TryStatement>(unit.Declarations.Children.OfType<FunctionDefinition>().Single()));
    }

    [TestMethod]
    public void BuiltInAttribute_UnknownName_IsError()
    {
        var unit = CompilationUnit.FromText("@BuiltIn(\"defr\")\nmacro later(body: block) { <[ $body; ]>; }");
        Expand(unit);

        Assert.IsTrue(unit.Messages.Any(m => m.Severity == MessageSeverity.Error && m.Text.Contains("'defr'")));
    }

    [TestMethod]
    public void Collect_BuiltinName_IsError()
    {
        var unit = CompilationUnit.FromText("macro nameof(x: i32) { <[ $x; ]>; }");
        Expand(unit);

        Assert.IsTrue(unit.Messages.Any(m => m.Severity == MessageSeverity.Error && m.Text.Contains("built in")));
    }

    [TestMethod]
    public void BlockParameter_IsRecognisedByType()
    {
        var unit = CompilationUnit.FromText(
            "macro twice(b: block) { <[ $b; $b; ]>; }\nfunc main() { #twice { let a = 1; } }");
        Expand(unit);

        Assert.AreEqual(0, unit.Messages.Count(m => m.Severity == MessageSeverity.Error));
        var body = unit.Declarations.Children.OfType<FunctionDefinition>().Single().Body!;
        Assert.AreEqual(2, body.Children.OfType<VariableStatement>().Count());
    }

    [TestMethod]
    public void ParameterNamedBody_IsAnOrdinaryArgument()
    {
        var unit = CompilationUnit.FromText(
            "macro show(body: i32) { <[ print($body); ]>; }\nfunc main() { #show(3); }");
        Expand(unit);

        Assert.AreEqual(0, unit.Messages.Count(m => m.Severity == MessageSeverity.Error));
        var main = unit.Declarations.Children.OfType<FunctionDefinition>().Single();
        Assert.AreEqual(3, ((LiteralNode)FindNode<CallExpression>(main).Arguments.Single()).Value);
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
    public void LambdaParameter_TakesTrailingBlockAsLambdaBody()
    {
        var unit = CompilationUnit.FromText(
            "macro retry(n: i32, body: lambda) { <[ run($n, $body); ]>; }\n"
            + "func main() { #retry(3) { let a = 1; } }");
        Expand(unit);

        Assert.AreEqual(0, unit.Messages.Count(m => m.ToString().Contains("error")));
        var body = unit.Declarations.Children.OfType<FunctionDefinition>().Single().Body!;
        var call = FindOrNull<CallExpression>(body);
        Assert.IsNotNull(call);
        Assert.IsInstanceOfType<LambdaExpression>(call.Arguments.Last());
    }

    [TestMethod]
    public void BlockParameter_StillInlinesStatements()
    {
        var unit = CompilationUnit.FromText(
            "macro guard(condition: bool, body: block) { <[ if ($condition) { $body; } ]>; }\n"
            + "func main() { #guard(true) { let a = 1; } }");
        Expand(unit);

        Assert.AreEqual(0, unit.Messages.Count(m => m.ToString().Contains("error")));
        var body = unit.Declarations.Children.OfType<FunctionDefinition>().Single().Body!;
        Assert.IsNull(FindOrNull<LambdaExpression>(body));
        Assert.IsNotNull(FindOrNull<IfStatement>(body));
    }

    [TestMethod]
    public void SystemMacro_Defer_MovesBodyToEndOfBlock()
    {
        var unit = CompilationUnit.FromText(
            "@BuiltIn(\"defer\")\nmacro defer(body: block) { <[ $body; ]>; }\n"
            + "func main() { #defer { let a = 1; } let b = 2; }");
        Expand(unit);

        Assert.AreEqual(0, unit.Messages.Count(m => m.ToString().Contains("error")));
        var body = unit.Declarations.Children.OfType<FunctionDefinition>().Single().Body!;
        var wrapper = body.Children.OfType<TryStatement>().Single();
        Assert.AreEqual("b", wrapper.TryBlock.Children.OfType<VariableStatement>().Single().Name);
        Assert.AreEqual("a", wrapper.FinallyBlock!.Children.OfType<VariableStatement>().Single().Name);
    }

    [TestMethod]
    public void SystemMacro_Defer_RunsOnEarlyReturn()
    {
        var unit = CompilationUnit.FromText(
            "@BuiltIn(\"defer\")\nmacro defer(body: block) { <[ $body; ]>; }\n"
            + "func main(): i32 { #defer { let a = 1; } if (true) { return 1; } return 2; }");
        Expand(unit);

        Assert.AreEqual(0, unit.Messages.Count(m => m.ToString().Contains("error")));
        var body = unit.Declarations.Children.OfType<FunctionDefinition>().Single().Body!;
        var wrapper = (TryStatement)body.Children.Single();
        Assert.AreEqual(2, wrapper.TryBlock.Children.OfType<ReturnStatement>().Count()
            + wrapper.TryBlock.Children.OfType<IfStatement>().Count());
        Assert.IsNotNull(FindOrNull<VariableStatement>(wrapper.FinallyBlock!));
    }

    [TestMethod]
    public void SystemMacro_Defer_LaterDeferRunsFirst()
    {
        var unit = CompilationUnit.FromText(
            "@BuiltIn(\"defer\")\nmacro defer(body: block) { <[ $body; ]>; }\n"
            + "func main() { #defer { let a = 1; } #defer { let b = 2; } let c = 3; }");
        Expand(unit);

        var outer = (TryStatement)unit.Declarations.Children.OfType<FunctionDefinition>().Single().Body!.Children.Single();
        Assert.AreEqual("a", outer.FinallyBlock!.Children.OfType<VariableStatement>().Single().Name);
        var inner = (TryStatement)outer.TryBlock.Children.Single();
        Assert.AreEqual("b", inner.FinallyBlock!.Children.OfType<VariableStatement>().Single().Name);
        Assert.AreEqual("c", inner.TryBlock.Children.OfType<VariableStatement>().Single().Name);
    }

    [TestMethod]
    public void Expansion_BrokenTemplate_ReportsErrorInsteadOfThrowing()
    {
        var unit = CompilationUnit.FromText(
            "macro bad(x: i32) { <[ $x; ]>; }\nfunc main() { #bad(1) { let = ; } }");
        var expander = new MacroExpander(unit.Messages, isDebug: true);
        expander.Collect(unit.Declarations);
        unit.Messages.Clear();
        expander.Expand(unit.Declarations);

        Assert.IsTrue(unit.Messages.Any(m => m.Severity == MessageSeverity.Error));
    }

    [TestMethod]
    public void Expansion_UseWithBrokenBlock_ReportsError()
    {
        var unit = CompilationUnit.FromText("func main() { #use(f = open()) { let = ; } }");
        unit.Messages.Clear();
        Expand(unit);

        Assert.IsTrue(unit.Messages.Any(m => m.Text.Contains("does not parse")));
    }

    [TestMethod]
    public void Expansion_ArgumentUsedInLoop_IsEvaluatedOnce()
    {
        var unit = CompilationUnit.FromText(
            "macro repeat(count: i32, body: block) { <[ let __i = 0; while (__i < $count) { $body; __i = __i + 1; } ]>; }\n"
            + "func main() { #repeat(next()) { let a = 1; } }");
        Expand(unit);

        Assert.AreEqual(0, unit.Messages.Count(m => m.Severity == MessageSeverity.Error));
        var function = unit.Declarations.Children.OfType<FunctionDefinition>().Single();
        var loop = FindNode<WhileStatement>(function);
        Assert.IsNull(FindOrNull<CallExpression>(loop));
        var first = (VariableStatement)function.Body!.Children[0];
        Assert.IsInstanceOfType<CallExpression>(first.Initializer);
    }

    [TestMethod]
    public void Expansion_ArgumentUsedTwice_IsEvaluatedOnce()
    {
        var unit = CompilationUnit.FromText(
            "macro twice(x: i32) { <[ print($x); print($x); ]>; }\nfunc main() { #twice(next()); }");
        Expand(unit);

        var body = unit.Declarations.Children.OfType<FunctionDefinition>().Single().Body!;
        Assert.AreEqual(3, body.Children.Count);
        var local = (VariableStatement)body.Children[0];
        Assert.IsTrue(local.Name.Contains('$'));
        Assert.AreEqual(1, CountNodes<CallExpression>(body, c => c.Callee.Name == "next"));
    }

    [TestMethod]
    public void Expansion_AssignedArgument_IsNotHoisted()
    {
        var unit = CompilationUnit.FromText(
            "macro swap(a: i32, b: i32) { <[ let __tmp = $a; $a = $b; $b = __tmp; ]>; }\n"
            + "func main() { #swap(xs[f()], y); }");
        Expand(unit);

        var body = unit.Declarations.Children.OfType<FunctionDefinition>().Single().Body!;
        // The target `xs[f()]` stays in place, because a local copy would not be the caller's variable.
        Assert.AreEqual(3, body.Children.Count);
        Assert.AreEqual(2, CountNodes<CallExpression>(body, c => c.Callee.Name == "f"));
    }

    [TestMethod]
    public void SystemMacro_Memoize_StoresResultBeforeReturn()
    {
        var unit = CompilationUnit.FromText(
            "func square(n: i32): i32 { #memoize(); if (n == 0) { return 0; } return n * n; }\nfunc main() { }");
        Expand(unit);

        Assert.AreEqual(0, unit.Messages.Count(m => m.Severity == MessageSeverity.Error));
        var function = unit.Declarations.Children.OfType<FunctionDefinition>().First();
        // Two stores, one per return, plus the lookup in the cache check.
        Assert.AreEqual(2, CountNodes<BinaryOperatorExpression>(function,
            b => b.Operator == "=" && b.Left is IndexExpression));
        var cache = unit.Declarations.Children.OfType<VariableStatement>().Single(v => v.Name == "square__cache");
        Assert.IsNotInstanceOfType<LiteralNode>(cache.Initializer);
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
        Assert.AreEqual("Dictionary<string, bool>", cache.Type!.ToString());
        Assert.AreEqual("string", ((GenericTypeName)cache.Type).GenericArguments[0].ToString());
        Assert.AreEqual("bool", ((GenericTypeName)cache.Type).GenericArguments[1].ToString());
    }

    [TestMethod]
    public void SystemMacro_ConcatId_JoinsTwoIdentifiers()
    {
        var unit = CompilationUnit.FromText("func main() { let ab = 1; let x = #concatId(a, b); }");
        Expand(unit);

        Assert.AreEqual(0, unit.Messages.Count(m => m.ToString().Contains("error")));
        var body = unit.Declarations.Children.OfType<FunctionDefinition>().Single().Body!;
        var x = body.Children.OfType<VariableStatement>().Single(v => v.Name == "x");
        Assert.AreEqual("ab", ((Identifier)x.Initializer).Name);
    }

    [TestMethod]
    public void SystemMacro_ConcatId_RejectsNonIdentifierArgument()
    {
        var unit = CompilationUnit.FromText("func main() { let x = #concatId(a, 1); }");
        Expand(unit);

        Assert.IsTrue(unit.Messages.Any(m => m.ToString().Contains("concatId")));
    }

    [TestMethod]
    public void SystemMacro_ConcatId_UsesSubstitutedIdentifierInTemplate()
    {
        var unit = CompilationUnit.FromText(
            "macro make(prefix: name) { <[ let x = #concatId($prefix, Suffix); ]>; }\n"
            + "func main() { let FooSuffix = 1; #make(Foo); }");
        Expand(unit);

        Assert.AreEqual(0, unit.Messages.Count(m => m.ToString().Contains("error")));
        var body = unit.Declarations.Children.OfType<FunctionDefinition>().Single().Body!;
        var variable = body.Children.OfType<VariableStatement>().Single(v => v.Name != "FooSuffix");
        Assert.AreEqual("FooSuffix", ((Identifier)variable.Initializer).Name);
    }

    [TestMethod]
    public void SystemMacro_GenerateId_ProducesDistinctIdentifiers()
    {
        var unit = CompilationUnit.FromText(
            "func main() { let a = #generateId(); let b = #generateId(); }");
        Expand(unit);

        Assert.AreEqual(0, unit.Messages.Count(m => m.ToString().Contains("error")));
        var body = unit.Declarations.Children.OfType<FunctionDefinition>().Single().Body!;
        var variables = body.Children.OfType<VariableStatement>().ToList();
        var first = ((Identifier)variables.Single(v => v.Name == "a").Initializer).Name;
        var second = ((Identifier)variables.Single(v => v.Name == "b").Initializer).Name;

        Assert.AreNotEqual(first, second);
        StringAssert.StartsWith(first, "id$");
        StringAssert.StartsWith(second, "id$");
    }

    [TestMethod]
    public void SystemMacro_Unroll_Range_RepeatsBlockForEveryValue()
    {
        var unit = CompilationUnit.FromText("""
            func main() {
                #unroll(it, 1..3) { print("It also has: " + it); }
            }
            """);
        Expand(unit);

        Assert.AreEqual(0, unit.Messages.Count(m => m.ToString().Contains("error")));
        Assert.IsNull(FindOrNull<MacroCallExpression>(unit.Declarations));
        var function = unit.Declarations.Children.OfType<FunctionDefinition>().Single();
        Assert.AreEqual(3, CountNodes<CallExpression>(function, call => call.Callee.Name == "print"));
        Assert.AreEqual(1, CountNodes<LiteralNode>(function, literal => literal.Value is int value && value == 1));
        Assert.AreEqual(1, CountNodes<LiteralNode>(function, literal => literal.Value is int value && value == 2));
        Assert.AreEqual(1, CountNodes<LiteralNode>(function, literal => literal.Value is int value && value == 3));
    }

    [TestMethod]
    public void SystemMacro_Unroll_ExclusiveRange_StopsBeforeUpperBound()
    {
        var unit = CompilationUnit.FromText(
            "func main() { #unroll(i, 1..<3) { use(i); } }");
        Expand(unit);

        Assert.AreEqual(0, unit.Messages.Count(m => m.ToString().Contains("error")));
        var function = unit.Declarations.Children.OfType<FunctionDefinition>().Single();
        Assert.AreEqual(2, CountNodes<CallExpression>(function, call => call.Callee.Name == "use"));
        Assert.AreEqual(0, CountNodes<LiteralNode>(function, literal => literal.Value is int value && value == 3));
    }

    [TestMethod]
    public void SystemMacro_Unroll_DescendingRange_CountsDown()
    {
        var unit = CompilationUnit.FromText(
            "func main() { #unroll(i, 3..1) { print(i); } }");
        Expand(unit);

        Assert.AreEqual(0, unit.Messages.Count(m => m.ToString().Contains("error")));
        var function = unit.Declarations.Children.OfType<FunctionDefinition>().Single();
        Assert.AreEqual(1, CountNodes<LiteralNode>(function, literal => literal.Value is int value && value == 3));
        Assert.AreEqual(1, CountNodes<LiteralNode>(function, literal => literal.Value is int value && value == 2));
        Assert.AreEqual(1, CountNodes<LiteralNode>(function, literal => literal.Value is int value && value == 1));
    }

    [TestMethod]
    public void SystemMacro_Unroll_LiteralList_UsesEveryElement()
    {
        var unit = CompilationUnit.FromText(
            "func main() { #unroll(x, [10, 20]) { print(x); } }");
        Expand(unit);

        Assert.AreEqual(0, unit.Messages.Count(m => m.ToString().Contains("error")));
        var function = unit.Declarations.Children.OfType<FunctionDefinition>().Single();
        Assert.AreEqual(2, CountNodes<CallExpression>(function, call => call.Callee.Name == "print"));
        Assert.AreEqual(1, CountNodes<LiteralNode>(function, literal => literal.Value is int value && value == 10));
        Assert.AreEqual(1, CountNodes<LiteralNode>(function, literal => literal.Value is int value && value == 20));
    }

    [TestMethod]
    public void SystemMacro_Unroll_DoesNotReplaceInsideStringLiteral()
    {
        var unit = CompilationUnit.FromText(
            "func main() { #unroll(it, 1..1) { print(\"it\"); } }");
        Expand(unit);

        Assert.AreEqual(0, unit.Messages.Count(m => m.ToString().Contains("error")));
        var function = unit.Declarations.Children.OfType<FunctionDefinition>().Single();
        Assert.AreEqual(1, CountNodes<LiteralNode>(function, literal => literal.Value is string text && text == "it"));
    }

    [TestMethod]
    public void SystemMacro_Unroll_NonConstantRange_IsError()
    {
        var unit = CompilationUnit.FromText(
            "func main() { let start = 1; #unroll(i, start..3) { print(i); } }");
        Expand(unit);

        Assert.IsTrue(unit.Messages.Any(m => m.ToString().Contains("unroll")));
    }

    private static void Expand(CompilationUnit unit)
    {
        var expander = new MacroExpander(unit.Messages, isDebug: true);
        expander.Collect(unit.Declarations);
        expander.Expand(unit.Declarations);
    }

    private static int CountNodes<T>(AstNode node, Func<T, bool> predicate) where T : AstNode
    {
        var count = node is T match && predicate(match) ? 1 : 0;
        foreach (var child in node.Children)
        {
            if (child is not null)
            {
                count += CountNodes(child, predicate);
            }
        }

        return count;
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
