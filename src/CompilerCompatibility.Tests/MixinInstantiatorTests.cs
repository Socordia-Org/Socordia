using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Literals;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.AST.TypeNames;
using Socordia.CodeAnalysis.Mixins.Templates;
using Socordia.CodeAnalysis.Mixins.Templates.Syntax;
using Socordia.CodeAnalysis.Parsing;
using Xunit;

namespace CompilerCompatibility.Tests;

// A member of a mixin whose placeholders the parser kept is built from its syntax graph: `SELF`, a `$name` placeholder
// and a type parameter become the target, the argument node or the type argument, without rendering text and parsing
// it again. A member with a `$fields` block or a `$code` placeholder keeps the text path and carries no graph.
public class MixinInstantiatorTests
{
    private static readonly string MixinDirectory = Path.GetFullPath(
        Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "Socordia.Base", "Mixins"));

    private static MixinTemplateModel ModelOf(string source)
    {
        var unit = CompilationUnit.FromText("mixins.scs", source);
        Assert.Empty(unit.Messages);

        var mixin = Assert.Single(unit.Declarations.Children.OfType<MixinDeclaration>());
        return MixinTemplateModelBuilder.FromDeclaration(mixin, source);
    }

    private static MixinInstantiator InstantiatorFor(string target, IEnumerable<string> typeParameters,
        IEnumerable<KeyValuePair<string, AstNode>> arguments, IEnumerable<KeyValuePair<string, AstNode>>? typeArguments = null)
    {
        var argumentGraphs = arguments.ToDictionary(pair => pair.Key,
            pair => SyntaxEncoder.Encode(pair.Value), StringComparer.Ordinal);

        var typeArgumentGraphs = (typeArguments ?? []).ToDictionary(pair => pair.Key,
            pair => SyntaxEncoder.Encode(pair.Value), StringComparer.Ordinal);

        return new MixinInstantiator(new MixinInstantiationContext(target, [.. typeParameters], argumentGraphs,
            typeArgumentGraphs));
    }

    // Which base mixins keep the graph and which keep the text path. A `$fields` block and a `$code` placeholder lose
    // their body in the parser, so their members carry no graph.
    [Theory]
    [InlineData("Collection.scs", true)]
    [InlineData("EqualityBy.scs", true)]
    [InlineData("Identified.scs", true)]
    [InlineData("Iterator.scs", true)]
    [InlineData("Ordering.scs", true)]
    [InlineData("Versioned.scs", true)]
    [InlineData("Aggregates.scs", false)]
    [InlineData("Arithmetic.scs", false)]
    [InlineData("Comparable.scs", false)]
    [InlineData("Copy.scs", false)]
    [InlineData("DebugPrint.scs", false)]
    [InlineData("Deconstruct.scs", false)]
    [InlineData("Deserialize.scs", false)]
    [InlineData("Disposable.scs", false)]
    [InlineData("Equality.scs", false)]
    [InlineData("Hashing.scs", false)]
    [InlineData("Increment.scs", false)]
    [InlineData("Packable.scs", false)]
    [InlineData("Ranging.scs", false)]
    [InlineData("Serialize.scs", false)]
    [InlineData("Tolerance.scs", false)]
    [InlineData("ToString.scs", false)]
    public void BaseMixin_CarriesAGraphOnlyWhenNoPlaceholderWasDropped(string fileName, bool hasGraph)
    {
        var path = Path.Combine(MixinDirectory, fileName);
        var text = File.ReadAllText(path);
        var unit = CompilationUnit.FromText(path, text);
        var mixin = Assert.Single(unit.Declarations.Children.OfType<MixinDeclaration>());

        var model = MixinTemplateModelBuilder.FromDeclaration(mixin, text);

        Assert.NotEmpty(model.Members);
        Assert.All(model.Members, member => Assert.Equal(hasGraph, member.Graph is not null));
    }

    // `$factor` in the body becomes the argument node, here the literal `2`.
    [Fact]
    public void Graph_InstantiatesAParameterAsTheArgumentNode()
    {
        var model = ModelOf("""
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
            """);

        var graph = Assert.IsType<TemplateSyntax>(Assert.Single(model.Members).Graph);
        var instantiator = InstantiatorFor("Point", [], [new("factor", new LiteralNode(2))]);

        Assert.True(instantiator.TryInstantiate(graph, out var node));

        var block = Assert.IsType<ImplementationDeclaration>(node);
        var function = Assert.Single(block.Members.OfType<FunctionDefinition>());
        var returns = Assert.IsType<ReturnStatement>(Assert.Single(function.Body!.Children));
        var binary = Assert.IsType<Socordia.CodeAnalysis.AST.Expressions.BinaryOperatorExpression>(
            Assert.Single(returns.Children));

        Assert.Equal("Scaled", function.Signature.Name.Name);
        Assert.Equal(2, Assert.IsType<LiteralNode>(binary.Children[1]).Value);
    }

    // A type parameter in a type position and in `default(T)` becomes the type argument; `SELF` becomes the target.
    [Fact]
    public void Graph_SubstitutesTheTargetTypeAndTheTypeArgument()
    {
        var model = ModelOf("""
            mixin Producer<T> for class
            {
                implement SELF
                {
                    func Produce(value: T) -> T
                    {
                        return value;
                    }

                    func DefaultValue() -> T
                    {
                        return default(T);
                    }
                }
            }
            """);

        var graph = Assert.IsType<TemplateSyntax>(Assert.Single(model.Members).Graph);
        var instantiator = InstantiatorFor("IntProducer", ["T"], [],
            [new("T", new SimpleTypeName("i32"))]);

        Assert.True(instantiator.TryInstantiate(graph, out var node));

        var block = Assert.IsType<ImplementationDeclaration>(node);
        Assert.Equal("IntProducer", block.Target.ToString());

        var functions = block.Members.OfType<FunctionDefinition>().ToList();
        var produce = functions.Single(function => function.Signature.Name.Name == "Produce");
        var defaultValue = functions.Single(function => function.Signature.Name.Name == "DefaultValue");

        Assert.Equal("i32", produce.Signature.ReturnType!.ToString());
        Assert.Equal("i32", Assert.Single(produce.Signature.Parameters).Type.ToString());

        var returns = Assert.IsType<ReturnStatement>(defaultValue.Body!.Children[0]);
        var literal = Assert.IsType<DefaultLiteral>(returns.Children[0]);

        Assert.Equal("i32", literal.Type!.ToString());
    }

    // A `$name` in a name position and in a type position is a placeholder the parser kept, and the argument is the
    // identifier it was written as.
    [Fact]
    public void Graph_SubstitutesPlaceholdersInNameAndTypePositions()
    {
        var model = ModelOf("""
            mixin Named(member: name, target: name) for class
            {
                implement SELF
                {
                    func $member(value: $target) -> $target
                    {
                        return value;
                    }
                }
            }
            """);

        var graph = Assert.IsType<TemplateSyntax>(Assert.Single(model.Members).Graph);
        var instantiator = InstantiatorFor("Holder", [],
            [new("member", new Identifier("Chosen")), new("target", new Identifier("Size"))]);

        Assert.True(instantiator.TryInstantiate(graph, out var node));

        var function = Assert.Single(Assert.IsType<ImplementationDeclaration>(node).Members.OfType<FunctionDefinition>());

        Assert.Equal("Chosen", function.Signature.Name.Name);
        Assert.Equal("Size", function.Signature.ReturnType!.ToString());
        Assert.Equal("Size", Assert.Single(function.Signature.Parameters).Type.ToString());
    }

    // A type parameter that was left out takes its default, which is text in the template: the graph has no node for
    // it, so the member keeps the text path.
    [Fact]
    public void Graph_ReportsFailure_WhenATypeParameterTakesItsDefault()
    {
        var model = ModelOf("""
            mixin Holds<T, U = string> for class
            {
                func label() -> U
                {
                    return "label";
                }
            }
            """);

        var graph = Assert.IsType<TemplateSyntax>(Assert.Single(model.Members).Graph);
        var instantiator = InstantiatorFor("Box", ["T", "U"], [], [new("T", new SimpleTypeName("i32"))]);

        Assert.False(instantiator.TryInstantiate(graph, out _));
    }

    // A placeholder inside a string keeps the text path: the syntax tree holds the string as plain text.
    [Fact]
    public void MemberWithSelfInsideAString_HasNoGraph()
    {
        var model = ModelOf("""
            mixin Texted for class
            {
                implement SELF
                {
                    func Text() -> string
                    {
                        return "SELF";
                    }
                }
            }
            """);

        Assert.Null(Assert.Single(model.Members).Graph);
    }
}
