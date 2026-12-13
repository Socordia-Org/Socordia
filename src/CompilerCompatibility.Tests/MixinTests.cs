using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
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