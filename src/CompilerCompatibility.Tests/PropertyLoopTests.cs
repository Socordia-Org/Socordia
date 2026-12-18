using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.Mixins;
using Xunit;

namespace CompilerCompatibility.Tests;

// `$properties { … }` repeats the body once per property of the target type, with `$property` and `$propertyType`
// standing for the member of the repetition.
public class PropertyLoopTests
{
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
    public void PropertiesBlock_IsRepeatedPerProperty()
    {
        var unit = Expand("""
            mixin Reset for class, struct
            {
                implement SELF
                {
                    func Reset()
                    {
                        $properties { self.$property = 0; }
                    }
                }
            }

            class Bag includes Reset
            {
                prop X: i32 { get; set; }
                prop Y: i32 { get; set; }
            }
            """);

        Assert.Empty(unit.Messages);

        var implementation = Assert.Single(unit.Declarations.Children.OfType<ImplementationDeclaration>());
        var function = Assert.IsType<FunctionDefinition>(Assert.Single(implementation.Members));

        var body = Descendants(function.Body!).ToList();
        var assignments = body.OfType<BinaryOperatorExpression>().Where(expression => expression.Operator == "=").ToList();
        var identifiers = body.OfType<Identifier>().Select(identifier => identifier.Name).ToList();

        Assert.Equal(2, assignments.Count);
        Assert.Contains("X", identifiers);
        Assert.Contains("Y", identifiers);
        Assert.DoesNotContain("$property", identifiers);
    }

    [Fact]
    public void PropertiesBlock_WithSeparator_BuildsAList()
    {
        var unit = Expand("""
            mixin PropNames for class
            {
                implement SELF
                {
                    func Names() -> string
                    {
                        return "SELF(" + $properties(' + ", " + ') { $property } + ")";
                    }
                }
            }

            class Bag includes PropNames
            {
                prop X: i32 { get; set; }
                prop Y: i32 { get; set; }
            }
            """);

        Assert.Empty(unit.Messages);

        var implementation = Assert.Single(unit.Declarations.Children.OfType<ImplementationDeclaration>());
        var function = Assert.IsType<FunctionDefinition>(Assert.Single(implementation.Members));

        var names = Descendants(function.Body!).OfType<Identifier>().Select(identifier => identifier.Name).ToList();

        Assert.Contains("X", names);
        Assert.Contains("Y", names);
        Assert.DoesNotContain("$property", names);
    }

    [Fact]
    public void PropertyType_IsWrittenAsTheDeclaredType()
    {
        var unit = Expand("""
            mixin Labels for class
            {
                implement SELF
                {
                    func Labels() -> string
                    {
                        return $properties(' + ", " + ') { "1" };
                    }
                }
            }

            class Bag includes Labels
            {
                prop X: i32 { get; set; }
                prop Y: string { get; set; }
            }
            """);

        Assert.Empty(unit.Messages);
    }

    // Properties a mixin brings take part in the loop of a later mixin of the same `includes` clause.
    [Fact]
    public void PropertiesBlock_SeesPropertiesOfAnEarlierMixin()
    {
        var unit = Expand("""
            mixin Facts for class
            {
                implement SELF
                {
                    prop Answer: i32 => 42;
                }
            }

            mixin Names for class
            {
                implement SELF
                {
                    func Names() -> string
                    {
                        return $properties(' + ", " + ') { $property };
                    }
                }
            }

            class Bag includes Facts, Names
            {
                prop Raw: i32 { get; set; }
            }
            """);

        Assert.Empty(unit.Messages);

        var names = unit.Declarations.Children.OfType<ImplementationDeclaration>()
            .SelectMany(implementation => implementation.Members.OfType<FunctionDefinition>())
            .Single(function => function.Signature.Name.Name == "Names")
            .Body is { } body
            ? Descendants(body).OfType<Identifier>().Select(identifier => identifier.Name).ToList()
            : [];

        Assert.Contains("Raw", names);
        Assert.Contains("Answer", names);
    }
}
