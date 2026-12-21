using System.Reflection;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Literals;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.Mixins;
using Xunit;

namespace CompilerCompatibility.Tests;

// A mixin parameter can stand where a name or a type is expected, so a mixin generates a member or a signature without
// knowing what it is called.
public class MixinPlaceholderTests
{
    private static CompilationUnit Expand(string source)
    {
        var unit = CompilationUnit.FromText("mixins.scs", source);
        Assert.Empty(unit.Messages);

        var expander = new MixinExpander(unit.Messages);
        expander.Collect(unit);
        expander.Expand(unit);

        return unit;
    }

    private static ClassDeclaration Type(CompilationUnit unit, string name) =>
        unit.Declarations.Children.OfType<ClassDeclaration>().Single(type => type.Name == name);

    // `func $member()` becomes a member with the name of the argument.
    [Fact]
    public void Placeholder_InNamePosition_NamesTheMember()
    {
        var unit = Expand("""
            public mixin Named(member: name) for class
            {
                implement SELF
                {
                    func $member() -> i32
                    {
                        return 1;
                    }
                }
            }

            public class Point includes Named(Chosen)
            {
                let X: i32;
            }
            """);

        var unit2 = unit.Declarations.Children.OfType<ImplementationDeclaration>()
            .Single(block => block.Target.ToString() == "Point");

        Assert.Contains(unit2.Members.OfType<FunctionDefinition>(),
            function => function.Signature.Name.Name == "Chosen");
    }

    // `-> $target` becomes the type named by the argument.
    [Fact]
    public void Placeholder_InTypePosition_NamesTheType()
    {
        var unit = Expand("""
            public mixin Typed(target: name) for class
            {
                implement SELF
                {
                    func Same(value: $target) -> $target
                    {
                        return value;
                    }
                }
            }

            public class Holder includes Typed(Size)
            {
                let N: i32;
            }
            """);

        var function = unit.Declarations.Children.OfType<ImplementationDeclaration>()
            .Single(block => block.Target.ToString() == "Holder")
            .Members.OfType<FunctionDefinition>()
            .Single(candidate => candidate.Signature.Name.Name == "Same");

        Assert.Equal("Size", function.Signature.ReturnType!.ToString());
    }

    // A field written inside `implement SELF` belongs to the declaration of the type, because an `implement` block
    // holds members only. Before, the field was dropped and every read of it reported a missing member.
    [Fact]
    public void Field_InImplementBlock_BelongsToTheType()
    {
        var unit = Expand("""
            public mixin Versioned for class
            {
                implement SELF
                {
                    let Version: i32;
                }
            }

            public class Point includes Versioned
            {
                let X: i32;
            }
            """);

        Assert.Contains(Type(unit, "Point").Children.OfType<VariableStatement>(),
            field => field.Name == "Version");
    }

    // A `$code` whose type no rule covers is reported, instead of leaving the placeholder in the generated code where it
    // would fail far from the mixin.
    [Fact]
    public void FieldCode_WithoutAMatchingRule_IsReported()
    {
        var unit = CompilationUnit.FromText("mixins.scs", """
            public mixin Texted for class
            {
                implement SELF
                {
                    func Text() -> string
                    {
                        return $fields(", ") { $code(text, $field) };
                    }

                    $rule(text, i32) { System.Convert::ToString($value) }
                }
            }

            public class Holder includes Texted
            {
                let Ratio: f64;
            }
            """);

        var expander = new MixinExpander(unit.Messages);
        expander.Collect(unit);
        expander.Expand(unit);

        Assert.Contains(unit.Messages, message => message.Text.Contains("has no 'text' rule for the type 'f64'"));
    }

    // A `?kind` rule only fits a target of that kind; a target of another kind falls back to the wildcard rule.
    [Fact]
    public void Rule_TargetKind_SelectsOnlyMatchingKinds()
    {
        var unit = Expand("""
            public mixin Texted for class
            {
                func Text() -> string
                {
                    return $fields(", ") { $code(text, $field) };
                }

                $rule(text, ?enum) { "enum" }
                $rule(text, *) { "fallback" }
            }

            public class Point includes Texted
            {
                let X: i32;
            }
            """);

        Assert.Empty(unit.Messages);
        Assert.Equal("fallback", RuleText(unit, "Point"));
    }

    // A `?class` rule fits a class even when a wildcard rule is also present.
    [Fact]
    public void Rule_TargetKind_MatchesTheTargetClass()
    {
        var unit = Expand("""
            public mixin Texted for class
            {
                func Text() -> string
                {
                    return $fields(", ") { $code(text, $field) };
                }

                $rule(text, ?class) { "class" }
                $rule(text, *) { "fallback" }
            }

            public class Point includes Texted
            {
                let X: i32;
            }
            """);

        Assert.Empty(unit.Messages);
        Assert.Equal("class", RuleText(unit, "Point"));
    }

    // An interface constraint fits a target that implements that interface and is more specific than a target kind.
    [Fact]
    public void Rule_InterfaceConstraint_BeatsTargetKind()
    {
        var unit = Expand("""
            public interface IMarker
            {
            }

            public mixin Texted for class
            {
                func Text() -> string
                {
                    return $fields(", ") { $code(text, $field) };
                }

                $rule(text, *:IMarker) { "interface" }
                $rule(text, ?class) { "class" }
                $rule(text, *) { "fallback" }
            }

            public class Point : IMarker includes Texted
            {
                let X: i32;
            }
            """);

        Assert.Empty(unit.Messages);
        Assert.Equal("interface", RuleText(unit, "Point"));
    }

    // Two equally specific rules for the same type are reported instead of silently choosing the first one.
    [Fact]
    public void Rule_AmbiguousSelection_IsReported()
    {
        var unit = Expand("""
            public interface IA
            {
            }

            public interface IB
            {
            }

            public mixin Texted for class
            {
                func Text() -> string
                {
                    return $fields(", ") { $code(text, $field) };
                }

                $rule(text, *:IA) { "a" }
                $rule(text, *:IB) { "b" }
            }

            public class Point : IA, IB includes Texted
            {
                let X: i32;
            }
            """);

        Assert.Contains(unit.Messages, message => message.Text.Contains("more than one 'text' rule"));
    }

    // A rule type with nested generic arguments is scanned as one type, not split at the inner comma.
    [Fact]
    public void Rule_NestedGenericArguments_AreScannedAsOneType()
    {
        var rule = Assert.Single(MixinSourceText.RulesOf(
            "$rule(text, Dictionary<string, i32>, *) { $value }"));

        Assert.Equal(["Dictionary<string, i32>", "*"], rule.Types);
    }

    private static string RuleText(CompilationUnit unit, string typeName)
    {
        var function = Type(unit, typeName).Children.OfType<FunctionDefinition>()
            .Single(candidate => candidate.Signature.Name.Name == "Text");
        var returnStatement = function.Body!.Children.OfType<ReturnStatement>().Single();
        var literal = returnStatement.Children.OfType<LiteralNode>().Single();

        return Assert.IsType<string>(literal.Value);
    }

    // A `SELF` in the generated code is the name of the type the mixin is applied to, never the placeholder itself. A
    // qualified `implement Shop.Point includes …;` finds the declaration and names the type by its name.
    [Fact]
    public void Self_BecomesTheNameOfTheType()
    {
        var dll = CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Mixins",
            "qualified-target.scs"));
        var globals = CompilerRunner.ProgramGlobals(Assembly.LoadFrom(dll));

        Assert.Equal("Point", globals.GetMethod("labelOf", BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, null));
    }
}
