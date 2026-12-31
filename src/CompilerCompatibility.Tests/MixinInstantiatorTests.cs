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
    [InlineData("Identity.scs", true)]
    [InlineData("Iterator.scs", true)]
    [InlineData("Ordering.scs", true)]
    [InlineData("Versioned.scs", true)]
    [InlineData("Aggregates.scs", true)]
    [InlineData("Arithmetic.scs", true)]
    [InlineData("Comparable.scs", true)]
    [InlineData("Builder.scs", true)]
    [InlineData("Copy.scs", true)]
    [InlineData("DebugPrint.scs", true)]
    [InlineData("Deconstruct.scs", true)]
    [InlineData("Deserialize.scs", true)]
    [InlineData("Disposable.scs", true)]
    [InlineData("Equality.scs", true)]
    [InlineData("Hashing.scs", true)]
    [InlineData("Increment.scs", true)]
    [InlineData("Packable.scs", true)]
    [InlineData("Ranging.scs", true)]
    [InlineData("Serialize.scs", true)]
    [InlineData("Tolerance.scs", true)]
    [InlineData("ToString.scs", true)]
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

    // The safety net of the migration: a member built from the graph equals the member the text path builds, node for
    // node. Both paths read the same model; the text path gets it without its graphs.
    [Theory]
    [InlineData("Aggregates.scs", "")]
    [InlineData("Arithmetic.scs", "")]
    [InlineData("Comparable.scs", "")]
    [InlineData("Copy.scs", "")]
    [InlineData("Disposable.scs", "")]
    [InlineData("Equality.scs", "")]
    [InlineData("Hashing.scs", "")]
    [InlineData("Increment.scs", "")]
    [InlineData("Ranging.scs", "")]
    [InlineData("Tolerance.scs", "(3)")]
    [InlineData("EqualityBy.scs", "(Id)")]
    [InlineData("Ordering.scs", "(Id)")]
    [InlineData("Identity.scs", "")]
    [InlineData("Versioned.scs", "")]
    [InlineData("ToString.scs", "")]
    [InlineData("Builder.scs", "")]
    [InlineData("Deconstruct.scs", "")]
    [InlineData("DebugPrint.scs", "")]
    [InlineData("Packable.scs", "")]
    [InlineData("Collection.scs", "<i32>(Items)")]
    [InlineData("Iterator.scs", "<i32>(Items)")]
    public void BaseMixin_GraphPathEqualsTheTextPath(string fileName, string arguments) =>
        RoundTrip(fileName, arguments);

    // The array rules of `Packable` run here too: `$elementType[n]` creates the array of a field.
    [Fact]
    public void ArrayReadRule_CarriesAGraph()
    {
        var path = Path.Combine(MixinDirectory, "Packable.scs");
        var text = File.ReadAllText(path);
        var mixin = Assert.Single(CompilationUnit.FromText(path, text).Declarations.Children.OfType<MixinDeclaration>());
        var model = MixinTemplateModelBuilder.FromDeclaration(mixin, text);

        Assert.All(model.Rules, rule => Assert.NotNull(rule.Graph));
    }

    // `Serialize` and `Deserialize` declare no rule for an array field, so the target type of the round trip has none.
    [Theory]
    [InlineData("Serialize.scs", "")]
    [InlineData("Deserialize.scs", "")]
    public void BaseMixinWithoutArrayField_GraphPathEqualsTheTextPath(string fileName, string arguments) =>
        RoundTrip(fileName, arguments, includeArray: false);

    [Theory]
    [InlineData("$factory Create(x: i32) { return SELF::new(x, x); }")]
    [InlineData("$factory Origin { return SELF::new(0, 0); }")]
    [InlineData("$fields { $if $name == \"Id\" { let Is$name: bool; } $else { let Not$name: bool; } }")]
    [InlineData("$if $has(field, Nope) { let A: bool; } $else if $has(field, Id) { let B: bool; } $else { let C: bool; }")]
    [InlineData("$if $has(field, Id) { let A: bool; } $else $if $has(field, Count) { let B: bool; }")]
    public void CompileTimeMember_IsBuiltFromTheGraphLikeFromText(string member)
    {
        var model = ModelOf("mixin Built for class\n{\n    " + member + "\n}\n");

        Assert.All(model.Members, candidate => Assert.NotNull(candidate.Graph));

        var withGraph = ExpandedMembers(model, "Built", string.Empty, includeArray: false);
        var withText = ExpandedMembers(
            model with { Members = [.. model.Members.Select(candidate => candidate with { Graph = null })] },
            "Built", string.Empty, includeArray: false);

        Assert.Equal(withText.Count, withGraph.Count);
        Assert.True(withGraph.Count > 2);

        for (var index = 0; index < withText.Count; index++)
            Assert.Null(SyntaxTreeDiff.FirstDifference(SyntaxEncoder.Encode(withText[index]),
                SyntaxEncoder.Encode(withGraph[index])));
    }

    private static void RoundTrip(string fileName, string arguments, bool includeArray = true)
    {
        var path = Path.Combine(MixinDirectory, fileName);
        var text = File.ReadAllText(path);
        var mixin = Assert.Single(CompilationUnit.FromText(path, text).Declarations.Children.OfType<MixinDeclaration>());
        var model = MixinTemplateModelBuilder.FromDeclaration(mixin, text);

        Assert.Contains(model.Members, member => member.Graph is not null);

        var withGraph = ExpandedMembers(model, mixin.Name, arguments, includeArray);
        var withText = ExpandedMembers(
            model with { Members = [.. model.Members.Select(member => member with { Graph = null })] },
            mixin.Name, arguments, includeArray);

        Assert.Equal(withText.Count, withGraph.Count);

        for (var index = 0; index < withText.Count; index++)
        {
            var difference = SyntaxTreeDiff.FirstDifference(SyntaxEncoder.Encode(withText[index]),
                SyntaxEncoder.Encode(withGraph[index]));

            Assert.True(difference is null, $"member {index} of {fileName}: {difference}");
        }
    }

    private static List<AstNode> ExpandedMembers(MixinTemplateModel model, string mixin, string arguments,
        bool includeArray = true)
    {
        var items = includeArray ? "    let Items: i32[];\n" : string.Empty;
        var unit = CompilationUnit.FromText("use.scs", $"public class Entry includes {mixin}{arguments}\n"
                                                         + "{\n    let Id: i32;\n" + items
                                                         + "    let Count: i32;\n}\n");
        Assert.Empty(unit.Messages);

        var messages = new List<Message>();
        var expander = new Socordia.CodeAnalysis.Mixins.MixinExpander(messages);
        expander.Collect(model);

        if (model.Name != "Constructor")
        {
            var path = Path.Combine(MixinDirectory, "Constructor.scs");
            expander.Collect(CompilationUnit.FromText(path, File.ReadAllText(path)));
        }

        expander.Expand(unit);

        Assert.Empty(messages);

        var entry = unit.Declarations.Children.OfType<ClassDeclaration>().Single(type => type.Name == "Entry");

        return
        [
            .. entry.Children.Where(child => child is not (Signature or TypeName)),
            .. unit.Declarations.Children.OfType<ImplementationDeclaration>().SelectMany(block => block.Members)
        ];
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

    // A string that names a placeholder is a node of its own, so `"SELF"` is written with the name of the target.
    [Fact]
    public void Graph_WritesThePlaceholdersOfAString()
    {
        var model = ModelOf("""
            mixin Texted<T>(label: name) for class
            {
                implement SELF
                {
                    func Text() -> string
                    {
                        return "SELF of T as $label";
                    }
                }
            }
            """);

        var graph = Assert.IsType<TemplateSyntax>(Assert.Single(model.Members).Graph);
        var instantiator = InstantiatorFor("Holder", ["T"], [new("label", new Identifier("tag"))],
            [new("T", new SimpleTypeName("i32"))]);

        Assert.True(instantiator.TryInstantiate(graph, out var node));

        var function = Assert.Single(Assert.IsType<ImplementationDeclaration>(node).Members.OfType<FunctionDefinition>());
        var returns = Assert.IsType<ReturnStatement>(Assert.Single(function.Body!.Children));

        Assert.Equal("Holder of i32 as tag", Assert.IsType<LiteralNode>(Assert.Single(returns.Children)).Value);
    }

    // A body joined by the same operator as the loop is one chain with the loop in the text path, so the graph takes
    // it; a parenthesis would regroup it and cannot be seen in a tree. A member access is no grouping operator.
    [Theory]
    [InlineData("$field + 1", true)]
    [InlineData("$field + (1 + 2)", false)]
    [InlineData("$field.ToString()", true)]
    [InlineData("$field", true)]
    public void ExpressionLoop_TakesTheGraphOnlyForASimpleBody(string body, bool hasGraph)
    {
        var model = ModelOf($$"""
            mixin Joined for class
            {
                implement SELF
                {
                    func Text() -> string
                    {
                        return "a" + $fields(' + ", " + ') { {{body}} };
                    }
                }
            }
            """);

        Assert.Equal(hasGraph, Assert.Single(model.Members).Graph is not null);
    }

    // A loop that is not the right operand of its own operator joins differently in the text path, so it has no graph.
    [Fact]
    public void ExpressionLoop_OutsideItsOperator_HasNoGraph()
    {
        var model = ModelOf("""
            mixin Joined for class
            {
                implement SELF
                {
                    func Text() -> string
                    {
                        return $fields(' + ", " + ') { $field } + "a";
                    }
                }
            }
            """);

        Assert.Null(Assert.Single(model.Members).Graph);
    }

    // The graph writes the joined text for the fields of the type, with the separator between them.
    [Theory]
    [InlineData("Header", "'x'", "Entry(Id, Items, Count)")]
    public void ExpressionLoop_JoinsTheFieldsWithTheSeparator(string name, string _, string expected)
    {
        var source = $$"""
            mixin {{name}} for class
            {
                implement SELF
                {
                    func Text() -> string
                    {
                        return "SELF(" + $fields(' + ", " + ') { "$field" } + ")";
                    }
                }
            }
            """;
        var unit = CompilationUnit.FromText("joined.scs", source);
        var mixin = Assert.Single(unit.Declarations.Children.OfType<MixinDeclaration>());
        var model = MixinTemplateModelBuilder.FromDeclaration(mixin, source);
        var graph = Assert.IsType<TemplateSyntax>(Assert.Single(model.Members).Graph);

        var instantiator = new MixinInstantiator(new MixinInstantiationContext("Entry", [],
            new Dictionary<string, TemplateSyntax>(), new Dictionary<string, TemplateSyntax>(),
            [new TemplateField("Id", "i32"), new TemplateField("Items", "i32[]"), new TemplateField("Count", "i32")]));

        Assert.True(instantiator.TryInstantiate(graph, out var node));

        var function = Assert.Single(Assert.IsType<ImplementationDeclaration>(node).Members.OfType<FunctionDefinition>());
        var returns = Assert.IsType<ReturnStatement>(Assert.Single(function.Body!.Children));

        Assert.Equal(expected, Text(Assert.Single(returns.Children)));

        static string Text(AstNode expression) => expression switch
        {
            LiteralNode literal => literal.Value.ToString()!,
            Socordia.CodeAnalysis.AST.Expressions.BinaryOperatorExpression binary =>
                Text(binary.Left) + Text(binary.Right),
            _ => "?"
        };
    }

    // A type without fields has nothing to join, so the graph reports failure and the text path decides.
    [Fact]
    public void ExpressionLoop_WithoutFields_ReportsFailure()
    {
        var model = ModelOf("""
            mixin Joined for class
            {
                implement SELF
                {
                    func Text() -> string
                    {
                        return "a" + $fields(' + ", " + ') { $field };
                    }
                }
            }
            """);
        var graph = Assert.IsType<TemplateSyntax>(Assert.Single(model.Members).Graph);
        var instantiator = new MixinInstantiator(new MixinInstantiationContext("Entry", [],
            new Dictionary<string, TemplateSyntax>(), new Dictionary<string, TemplateSyntax>(), []));

        Assert.False(instantiator.TryInstantiate(graph, out _));
    }

    // A hole of the string's own is a value at run time, which a graph of text cannot describe, so the member keeps the
    // text path.
    [Fact]
    public void MemberWithAHoleOfItsOwn_HasNoGraph()
    {
        var model = ModelOf("""
            mixin Texted for class
            {
                implement SELF
                {
                    func Text(count: i32) -> string
                    {
                        return "SELF has ${count + 1}";
                    }
                }
            }
            """);

        Assert.Null(Assert.Single(model.Members).Graph);
    }

    // A string without a placeholder stays a literal and does not make the member different.
    [Fact]
    public void MemberWithAPlainString_KeepsAGraph()
    {
        var model = ModelOf("""
            mixin Texted for class
            {
                implement SELF
                {
                    func Text() -> string
                    {
                        return "plain";
                    }
                }
            }
            """);

        Assert.NotNull(Assert.Single(model.Members).Graph);
    }

    // The graph writes the same members as the text path for strings that name `SELF`, a type parameter, a parameter and
    // the field of a loop.
    [Theory]
    [InlineData("Texts", "<i32>(tag)")]
    public void StringMixin_GraphPathEqualsTheTextPath(string name, string arguments)
    {
        var source = $$"""
            mixin {{name}}<T>(label: name) for class
            {
                implement SELF
                {
                    func Header() -> string
                    {
                        return "SELF of T as $label";
                    }

                    func Reset()
                    {
                        let mut seen = "";
                        $fields { seen = "$field:$fieldType;"; }
                    }
                }
            }
            """;
        var unit = CompilationUnit.FromText("texts.scs", source);
        Assert.Empty(unit.Messages);

        var mixin = Assert.Single(unit.Declarations.Children.OfType<MixinDeclaration>());
        var model = MixinTemplateModelBuilder.FromDeclaration(mixin, source);

        Assert.All(model.Members, member => Assert.NotNull(member.Graph));

        var withGraph = ExpandedMembers(model, name, arguments);
        var withText = ExpandedMembers(
            model with { Members = [.. model.Members.Select(member => member with { Graph = null })] }, name, arguments);

        Assert.Equal(withText.Count, withGraph.Count);

        for (var index = 0; index < withText.Count; index++)
        {
            var difference = SyntaxTreeDiff.FirstDifference(SyntaxEncoder.Encode(withText[index]),
                SyntaxEncoder.Encode(withGraph[index]));

            Assert.True(difference is null, $"member {index}: {difference}");
        }
    }
}
