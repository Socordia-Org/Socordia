using System.Reflection;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Literals;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.Mixins;
using Xunit;

namespace CompilerCompatibility.Tests;

// Expanding an `includes` clause: the members of the mixin become members of the type, with `SELF` replaced.
public class MixinTests
{
    // Every node below the given node, the node itself excluded.
    private static IEnumerable<AstNode> Descendants(AstNode node) =>
        node.Children.SelectMany(child => Descendants(child).Prepend(child));

    private static CompilationUnit Expand(string source)
    {
        var unit = CompilationUnit.FromText("mixins.scs", source);
        Assert.Empty(unit.Messages);

        var expander = new MixinExpander(unit.Messages);
        expander.Collect(unit);
        expander.Expand(unit);

        return unit;
    }

    [Fact]
    public void Members_AreAddedToTheType()
    {
        var unit = Expand("""
            mixin Equality for class, struct
            {
                implement SELF
                {
                    func Equals(other: SELF) -> bool
                    {
                        return true;
                    }
                }
            }

            class Point includes Equality
            {
                let X: i32;
            }
            """);

        Assert.Empty(unit.Messages);

        var implementation = Assert.Single(unit.Declarations.Children.OfType<ImplementationDeclaration>());
        Assert.Equal("Point", implementation.Target.ToString());

        var function = Assert.IsType<FunctionDefinition>(Assert.Single(implementation.Members));
        Assert.Equal("Equals", function.Signature.Name.Name);

        // SELF stands for the type the mixin is applied to.
        Assert.Equal("Point", function.Signature.Parameters.Single().Type.ToString());
    }

    [Fact]
    public void InterfacesAndAnnotations_AreAddedToTheType()
    {
        var unit = Expand("""
            mixin Equality for class
            {
                implements IEquatable;

                implement SELF
                {
                    func Equals(other: SELF) -> bool
                    {
                        return true;
                    }
                }
            }

            class Point includes Equality
            {
                let X: i32;
            }
            """);

        var point = Assert.Single(unit.Declarations.Children.OfType<ClassDeclaration>());
        Assert.Equal(["IEquatable"], point.Implementations.Select(name => name.ToString()));
    }

    [Fact]
    public void AnnotationOfTheMixin_IsAddedToTheType()
    {
        var unit = Expand("""
            @Serializable
            mixin Marked
            {
                let Field: i32;
            }

            class Point includes Marked
            {
                let X: i32;
            }
            """);

        var point = Assert.Single(unit.Declarations.Children.OfType<ClassDeclaration>());
        Assert.Equal("Serializable", Assert.Single(point.Annotations).Name.ToString());
    }

    [Fact]
    public void Fields_AreAddedToTheType()
    {
        var unit = Expand("""
            mixin Versioned
            {
                let Version: i32;
            }

            class Point includes Versioned
            {
                let X: i32;
            }
            """);

        Assert.Empty(unit.Messages);

        var point = Assert.Single(unit.Declarations.Children.OfType<ClassDeclaration>());
        var names = point.Children.OfType<VariableStatement>().Select(member => member.Name).ToList();

        Assert.Contains("Version", names);
        Assert.Contains("X", names);
    }

    // A `$`-placeholder is replaced by the argument text, here inside the body of a generated function.
    [Fact]
    public void Argument_ReplacesThePlaceholderInTheBody()
    {
        var unit = Expand("""
            mixin Scale(factor: expr) for class
            {
                implement SELF
                {
                    func Scaled(value: i32) -> i32
                    {
                        return value * $factor;
                    }
                }
            }

            class Point includes Scale(2)
            {
                let X: i32;
            }
            """);

        Assert.Empty(unit.Messages);

        var implementation = Assert.Single(unit.Declarations.Children.OfType<ImplementationDeclaration>());
        var function = Assert.IsType<FunctionDefinition>(Assert.Single(implementation.Members));

        Assert.Equal("Scaled", function.Signature.Name.Name);

        // The argument stands where the placeholder was: `return value * 2;` holds the literal 2.
        Assert.Contains(Descendants(function.Body!), node => node is LiteralNode { Value: 2 });
    }

    // `implement Point includes Equality;` adds the mixin to a type declared elsewhere in the same compilation.
    [Fact]
    public void ImplementBlock_CanIncludeAMixin()
    {
        var unit = Expand("""
            mixin Equality
            {
                implement SELF
                {
                    func Equals(other: SELF) -> bool
                    {
                        return true;
                    }
                }
            }

            class Point
            {
                let X: i32;
            }

            implement Point includes Equality;
            """);

        Assert.Empty(unit.Messages);

        var implementation = Assert.Single(unit.Declarations.Children.OfType<ImplementationDeclaration>());
        var function = Assert.IsType<FunctionDefinition>(Assert.Single(implementation.Members));

        Assert.Equal("Equals", function.Signature.Name.Name);
        Assert.Equal("Point", function.Signature.Parameters.Single().Type.ToString());
    }

    // The interface of the mixin belongs to the declared type, even when the mixin is included by an implement block.
    [Fact]
    public void ImplementBlock_AddsInterfacesToTheDeclaredType()
    {
        var unit = Expand("""
            mixin Equality
            {
                implements IEquatable;

                implement SELF
                {
                    func Equals(other: SELF) -> bool
                    {
                        return true;
                    }
                }
            }

            class Point
            {
                let X: i32;
            }

            implement Point includes Equality;
            """);

        var point = Assert.Single(unit.Declarations.Children.OfType<ClassDeclaration>());
        Assert.Equal(["IEquatable"], point.Implementations.Select(name => name.ToString()));
    }

    [Fact]
    public void Interface_ReadsIncludes()
    {
        var unit = CompilationUnit.FromText("mixins.scs", """
            mixin Marker
            {
                let Field: i32;
            }

            interface IShape includes Marker
            {
            }
            """);

        Assert.Empty(unit.Messages);

        var shape = Assert.Single(unit.Declarations.Children.OfType<InterfaceDeclaration>());
        Assert.Equal(["Marker"], shape.Includes.Select(mixin => mixin.Name));
    }

    // Two mixins that generate the same signature are an error instead of silently picking one.
    [Fact]
    public void TwoMixins_WithTheSameSignature_AreAnError()
    {
        var unit = CompilationUnit.FromText("mixins.scs", """
            mixin First
            {
                implement SELF
                {
                    func Value() -> i32
                    {
                        return 1;
                    }
                }
            }

            mixin Second
            {
                implement SELF
                {
                    func Value() -> i32
                    {
                        return 2;
                    }
                }
            }

            class Point includes First, Second
            {
                let X: i32;
            }
            """);
        Assert.Empty(unit.Messages);

        var expander = new MixinExpander(unit.Messages);
        expander.Collect(unit);
        expander.Expand(unit);

        Assert.Contains(unit.Messages, message => message.Text.Contains("both declare 'Value'"));
    }

    // A member the type declares itself wins, so a mixin can complete a type without replacing its own code.
    [Fact]
    public void DeclaredMember_WinsOverTheGeneratedOne()
    {
        var unit = Expand("""
            mixin Versioned
            {
                let Version: i32;
            }

            class Point includes Versioned
            {
                let Version: i32;
                let X: i32;
            }
            """);

        Assert.Empty(unit.Messages);

        var point = Assert.Single(unit.Declarations.Children.OfType<ClassDeclaration>());
        var versions = point.Children.OfType<VariableStatement>().Where(field => field.Name == "Version");

        Assert.Single(versions);
    }

    [Fact]
    public void UnfulfilledRequirement_IsAnError()
    {
        var unit = CompilationUnit.FromText("mixins.scs", """
            mixin Equality
            {
                requires IComparable;

                let Field: i32;
            }

            interface IComparable
            {
            }

            class Point includes Equality
            {
                let X: i32;
            }
            """);
        Assert.Empty(unit.Messages);

        var expander = new MixinExpander(unit.Messages);
        expander.Collect(unit);
        expander.Expand(unit);

        Assert.Contains(unit.Messages,
            message => message.Text.Contains("requires 'IComparable', which 'Point' does not implement"));
    }

    [Fact]
    public void FulfilledRequirement_IsNoError()
    {
        var unit = Expand("""
            mixin Equality
            {
                requires IComparable;

                let Field: i32;
            }

            class Point implements IComparable includes Equality
            {
                let X: i32;
            }
            """);

        Assert.Empty(unit.Messages);
    }
    // A `$fields { ... $field ... }` block is written once per field of the type, so a mixin can name the fields it
    // has never seen.
    [Fact]
    public void FieldsBlock_IsRepeatedPerField()
    {
        var unit = Expand("""
            mixin Hashing for class, struct
            {
                implement SELF
                {
                    func GetHashCode() -> i32
                    {
                        let mut hash: i32 = 17;
                        $fields { hash = hash * 31 + $field; }
                        return hash;
                    }
                }
            }

            class Point includes Hashing
            {
                let X: i32;
                let Y: i32;
            }
            """);

        Assert.Empty(unit.Messages);

        var implementation = Assert.Single(unit.Declarations.Children.OfType<ImplementationDeclaration>());
        var function = Assert.IsType<FunctionDefinition>(Assert.Single(implementation.Members));

        // One statement per field: two assignments inside the body of `GetHashCode`, one naming X and one naming Y.
        var body = Descendants(function.Body!).ToList();
        var assignments = body.OfType<BinaryOperatorExpression>().Where(expression => expression.Operator == "=").ToList();
        var identifiers = body.OfType<Identifier>().Select(identifier => identifier.Name).ToList();

        Assert.Equal(2, assignments.Count);
        Assert.Contains("X", identifiers);
        Assert.Contains("Y", identifiers);
    }

    // A separator between the repetitions builds a list: `$fields(", ") { $field }` is `X, Y`, which a constructor
    // call or an array can take.
    [Fact]
    public void FieldsBlock_WithSeparator_BuildsAList()
    {
        var unit = Expand("""
            mixin Copy for class, struct
            {
                implement SELF
                {
                    func Copy() -> SELF
                    {
                        return SELF::new($fields(", ") { $field });
                    }
                }
            }

            class Point includes Copy
            {
                let X: i32;
                let Y: i32;
            }
            """);

        Assert.Empty(unit.Messages);

        var implementation = Assert.Single(unit.Declarations.Children.OfType<ImplementationDeclaration>());
        var function = Assert.IsType<FunctionDefinition>(Assert.Single(implementation.Members));

        // `SELF::new(X, Y)`: one argument per field, in the order of the fields.
        var call = Descendants(function.Body!).OfType<CallExpression>().Single(expression => expression.Callee.Name == "new");
        var names = call.Arguments.OfType<Identifier>().Select(identifier => identifier.Name).ToList();

        Assert.Equal(["X", "Y"], names);
    }

    [Fact]
    public void MixinOfAnotherKind_IsAnError()
    {
        var unit = CompilationUnit.FromText("mixins.scs", """
            mixin Equality for struct
            {
                let Field: i32;
            }

            class Point includes Equality
            {
                let X: i32;
            }
            """);
        Assert.Empty(unit.Messages);

        var expander = new MixinExpander(unit.Messages);
        expander.Collect(unit);
        expander.Expand(unit);

        Assert.Contains(unit.Messages, message => message.Text.Contains("cannot be used on class 'Point'"));
    }

    [Fact]
    public void UnknownMixin_IsAnError()
    {
        var unit = CompilationUnit.FromText("mixins.scs", """
            class Point includes Unknown
            {
                let X: i32;
            }
            """);
        Assert.Empty(unit.Messages);

        var expander = new MixinExpander(unit.Messages);
        expander.Collect(unit);
        expander.Expand(unit);

        Assert.Contains(unit.Messages, message => message.Text.Contains("Mixin 'Unknown' is not known"));
    }
}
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

    // A `SELF` in the generated code is the name of the type the mixin is applied to, never the placeholder itself. A
    // qualified `implement Shop.Point includes …;` finds the declaration and names the type by its name.
    [Fact]
    public void Self_BecomesTheNameOfTheType()
    {
        var dll = CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Mixins",
            "qualified-target.scs"));
        var globals = Assembly.LoadFrom(dll).GetTypes().Single(type => type.Name == "Globals");

        Assert.Equal("Point", globals.GetMethod("labelOf", BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, null));
    }
}