using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Patterns;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.Semantics;
using Xunit;

namespace CompilerCompatibility.Tests;

public class FlowSensitiveTypingTests
{
    private static (CompilationUnit Unit, SemanticModel Model) Parse(string text)
    {
        var unit = CompilationUnit.FromText("flow.scs", text.Replace("\r\n", "\n"));
        Assert.Empty(unit.Messages);
        return (unit, new SemanticCompilation([unit]).GetModel(unit));
    }

    [Fact]
    public void IsNamePattern_NarrowsAStableLocalInThePositiveBranch()
    {
        var (unit, model) = Parse("""
            class Widget { }
            func main() {
                let value: object = Widget::new();
                if (value is Widget) {
                    let narrowed = value;
                }
            }
            """);
        var function = unit.Declarations.Children.OfType<FunctionDefinition>().Single();
        var ifStatement = function.Body!.Children.OfType<IfStatement>().Single();
        Assert.IsType<NamePattern>(Assert.IsType<IsPatternExpression>(ifStatement.Condition).Pattern);
        var variable = ifStatement.Body.Children.OfType<VariableStatement>().Single();

        Assert.Equal("Widget", model.GetTypeInfo(variable.Initializer).Type?.Display);
    }

    [Fact]
    public void IsTypePatternWithBinding_NarrowsSubjectAndKeepsBindingType()
    {
        var (unit, model) = Parse("""
            class Widget { }
            func main() {
                let value: object = Widget::new();
                if (value is Widget w) {
                    let narrowed = value;
                    let bound = w;
                }
            }
            """);
        var function = unit.Declarations.Children.OfType<FunctionDefinition>().Single();
        var ifStatement = function.Body!.Children.OfType<IfStatement>().Single();
        Assert.IsType<TypePattern>(Assert.IsType<IsPatternExpression>(ifStatement.Condition).Pattern);
        var variables = ifStatement.Body.Children.OfType<VariableStatement>().ToList();

        Assert.Equal("Widget", model.GetTypeInfo(variables[0].Initializer).Type?.Display);
        Assert.Equal("Widget", model.GetTypeInfo(variables[1].Initializer).Type?.Display);
    }

    [Fact]
    public void IsTypedPropertyPattern_NarrowsSubjectInPositiveBranch()
    {
        var (unit, model) = Parse("""
            class Widget {
                let Id: i32;
            }
            func main() {
                let value: object = Widget::new(1);
                if (value is Widget { Id: 1 }) {
                    let narrowed = value;
                }
            }
            """);
        var function = unit.Declarations.Children.OfType<FunctionDefinition>().Single();
        var ifStatement = function.Body!.Children.OfType<IfStatement>().Single();
        Assert.IsType<PropertyPattern>(Assert.IsType<IsPatternExpression>(ifStatement.Condition).Pattern);
        var variable = ifStatement.Body.Children.OfType<VariableStatement>().Single();

        Assert.Equal("Widget", model.GetTypeInfo(variable.Initializer).Type?.Display);
    }

    [Fact]
    public void IsPattern_NarrowsRightSideOfAndInIfCondition()
    {
        var (unit, model) = Parse("""
            class Widget { }
            func main() {
                let value: object = Widget::new();
                if (value is Widget && value == value) {
                    let inside = value;
                }
            }
            """);
        var function = unit.Declarations.Children.OfType<FunctionDefinition>().Single();
        var ifStatement = function.Body!.Children.OfType<IfStatement>().Single();
        var condition = Assert.IsType<BinaryOperatorExpression>(ifStatement.Condition);
        var equality = Assert.IsType<BinaryOperatorExpression>(condition.Right);
        var inside = ifStatement.Body.Children.OfType<VariableStatement>().Single();

        Assert.Equal("Widget", model.GetTypeInfo(equality.Left).Type?.Display);
        Assert.Equal("Widget", model.GetTypeInfo(inside.Initializer).Type?.Display);
    }

    [Fact]
    public void MatchExpression_NarrowsSubjectInMatchingTypeArmOnly()
    {
        var (unit, model) = Parse("""
            class Widget { }
            class Gadget { }
            func main() {
                let value: object = Widget::new();
                let result = match value {
                    Widget => value,
                    Gadget g => value,
                    _ => value,
                };
            }
            """);
        var function = unit.Declarations.Children.OfType<FunctionDefinition>().Single();
        var match = (MatchExpression)function.Body!.Children.OfType<VariableStatement>().Last().Initializer;
        Assert.IsType<NamePattern>(match.Arms[0].Pattern);
        Assert.IsType<TypePattern>(match.Arms[1].Pattern);

        Assert.Equal("Widget", model.GetTypeInfo(match.Arms[0].Body).Type?.Display);
        Assert.Equal("Gadget", model.GetTypeInfo(match.Arms[1].Body).Type?.Display);
        Assert.Equal("object", model.GetTypeInfo(match.Arms[2].Body).Type?.Display);
    }

    [Fact]
    public void MatchStatement_NarrowsSubjectInCaseAndPreservesDefault()
    {
        var (unit, model) = Parse("""
            class Widget { }
            func main() {
                let value: object = Widget::new();
                match (value) {
                    case Widget:
                        let narrowed = value;
                    default:
                        let fallback = value;
                }
            }
            """);
        var function = unit.Declarations.Children.OfType<FunctionDefinition>().Single();
        var match = function.Body!.Children.OfType<MatchStatement>().Single();
        var narrowed = ((Block)match.Cases[0].Body).Children.OfType<VariableStatement>().Single();
        var fallback = ((Block)match.Cases[1].Body).Children.OfType<VariableStatement>().Single();

        Assert.Equal("Widget", model.GetTypeInfo(narrowed.Initializer).Type?.Display);
        Assert.Equal("object", model.GetTypeInfo(fallback.Initializer).Type?.Display);
    }

    [Fact]
    public void IsTypePattern_DoesNotNarrowElseOrAfterTheBranch()
    {
        var (unit, model) = Parse("""
            class Widget { }
            func main() {
                let value: object = Widget::new();
                if (value is Widget) {
                    let narrowed = value;
                } else {
                    let other = value;
                }
                let after = value;
            }
            """);
        var function = unit.Declarations.Children.OfType<FunctionDefinition>().Single();
        var ifStatement = function.Body!.Children.OfType<IfStatement>().Single();
        var after = function.Body.Children.OfType<VariableStatement>().Last();

        Assert.Equal("Widget", model.GetTypeInfo(ifStatement.Body.Children.OfType<VariableStatement>().Single().Initializer).Type?.Display);
        Assert.Equal("object", model.GetTypeInfo(ifStatement.ElseBlock.Children.OfType<VariableStatement>().Single().Initializer).Type?.Display);
        Assert.Equal("object", model.GetTypeInfo(after.Initializer).Type?.Display);
    }

    [Fact]
    public void PossibleOutArgumentBeforeRead_InvalidatesTheNarrowing()
    {
        var (unit, model) = Parse("""
            class Widget { }
            func replace(out target: obj) { target = 1; }
            func main() {
                let mut value: obj = Widget::new();
                if (value is Widget) {
                    replace(target: value);
                    let after = value;
                }
            }
            """);
        var main = unit.Declarations.Children.OfType<FunctionDefinition>().Last();
        var branch = main.Body!.Children.OfType<IfStatement>().Single();
        var after = branch.Body.Children.OfType<VariableStatement>().Single();

        Assert.Equal("obj", model.GetTypeInfo(after.Initializer).Type?.Display);
    }

    [Fact]
    public void AssignmentBeforeRead_PreservesTheDeclaredType()
    {
        var (unit, model) = Parse("""
            class Widget { }
            func main() {
                let mut value: object = Widget::new();
                if (value is Widget) {
                    value = Widget::new();
                    let read = value;
                }
            }
            """);
        var function = unit.Declarations.Children.OfType<FunctionDefinition>().Single();
        var ifStatement = function.Body!.Children.OfType<IfStatement>().Single();
        var read = ifStatement.Body.Children.OfType<VariableStatement>().Single();

        Assert.Equal("object", model.GetTypeInfo(read.Initializer).Type?.Display);
    }

    [Fact]
    public void ReadBeforeAssignment_StillNarrowsBeforeMutation()
    {
        var (unit, model) = Parse("""
            class Widget { }
            func main() {
                let mut value: object = Widget::new();
                if (value is Widget) {
                    let before = value;
                    value = Widget::new();
                    let after = value;
                }
            }
            """);
        var function = unit.Declarations.Children.OfType<FunctionDefinition>().Single();
        var ifStatement = function.Body!.Children.OfType<IfStatement>().Single();
        var variables = ifStatement.Body.Children.OfType<VariableStatement>().ToList();

        Assert.Equal("Widget", model.GetTypeInfo(variables[0].Initializer).Type?.Display);
        Assert.Equal("object", model.GetTypeInfo(variables[1].Initializer).Type?.Display);
    }

    [Fact]
    public void UnsupportedPatterns_DoNotNarrowTheSubject()
    {
        var (unit, model) = Parse("""
            class Widget {
                let Id: i32;
            }
            func main() {
                let value: object = Widget::new(1);
                if (value is { Id: 1 }) {
                    let untyped = value;
                }
                if (value is UnknownType) {
                    let unknown = value;
                }
                if (value is var item) {
                    let binding = value;
                }
            }
            """);
        var function = unit.Declarations.Children.OfType<FunctionDefinition>().Single();
        var ifs = function.Body!.Children.OfType<IfStatement>().ToList();

        Assert.IsType<PropertyPattern>(Assert.IsType<IsPatternExpression>(ifs[0].Condition).Pattern);
        Assert.IsType<NamePattern>(Assert.IsType<IsPatternExpression>(ifs[1].Condition).Pattern);
        Assert.Equal("object", model.GetTypeInfo(ifs[0].Body.Children.OfType<VariableStatement>().Single().Initializer).Type?.Display);
        Assert.Equal("object", model.GetTypeInfo(ifs[1].Body.Children.OfType<VariableStatement>().Single().Initializer).Type?.Display);
        Assert.Equal("object", model.GetTypeInfo(ifs[2].Body.Children.OfType<VariableStatement>().Single().Initializer).Type?.Display);
    }

    [Fact]
    public void ReceiverType_UsesNarrowedSubjectTypeInsidePositiveBranch()
    {
        const string source = """
            class Widget {
                public let Label: string;
            }
            func main() {
                let value: object = Widget::new("ok");
                if (value is Widget) {
                    let narrowed = value;
                }
            }
            """;
        var (unit, model) = Parse(source);
        var function = unit.Declarations.Children.OfType<FunctionDefinition>().Single();
        var ifStatement = function.Body!.Children.OfType<IfStatement>().Single();
        var narrowed = ifStatement.Body.Children.OfType<VariableStatement>().Single();
        var insideOffset = narrowed.Initializer.Span!.Value.Start;
        var insideModel = new SemanticCompilation([unit]).GetModel(unit, [function], insideOffset);

        Assert.Equal("Widget", insideModel.GetReceiverType("value")?.Display);
    }

    [Fact]
    public void FieldSubjectAndLambdaCapture_AreNotNarrowed()
    {
        var (unit, model) = Parse("""
            class Widget { }
            class Holder {
                let value: object;
                func check() {
                    if (value is Widget) {
                        let fieldRead = value;
                    }
                    let local: object = Widget::new();
                    if (local is Widget) {
                        let fn = () => local;
                    }
                }
            }
            """);
        var holder = unit.Declarations.Children.OfType<ClassDeclaration>().Single(c => c.Name == "Holder");
        var method = holder.Children.OfType<FunctionDefinition>().Single();
        var ifs = method.Body!.Children.OfType<IfStatement>().ToList();
        var fieldRead = ifs[0].Body.Children.OfType<VariableStatement>().Single();
        var lambdaVar = ifs[1].Body.Children.OfType<VariableStatement>().Single();
        var lambda = Assert.IsType<LambdaExpression>(lambdaVar.Initializer);

        Assert.Equal("object", model.GetTypeInfo(fieldRead.Initializer).Type?.Display);
        Assert.Equal("object", model.GetTypeInfo(lambda.Body).Type?.Display);
    }

    [Fact]
    public void OrConditionAndNegatedIs_DoNotNarrow()
    {
        var (unit, model) = Parse("""
            class Widget { }
            func main(flag: bool) {
                let value: object = Widget::new();
                if (value is Widget || flag) {
                    let orRead = value;
                }
                if (!(value is Widget)) {
                    let negatedRead = value;
                }
            }
            """);
        var function = unit.Declarations.Children.OfType<FunctionDefinition>().Single();
        var ifs = function.Body!.Children.OfType<IfStatement>().ToList();

        Assert.Equal("object", model.GetTypeInfo(ifs[0].Body.Children.OfType<VariableStatement>().Single().Initializer).Type?.Display);
        Assert.Equal("object", model.GetTypeInfo(ifs[1].Body.Children.OfType<VariableStatement>().Single().Initializer).Type?.Display);
    }
}
