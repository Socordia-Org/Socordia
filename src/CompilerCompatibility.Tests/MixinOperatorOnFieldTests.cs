using Socordia.CodeAnalysis.AST;
using SocordiaC.Analysis;
using Xunit;

namespace CompilerCompatibility.Tests;

// SOC034: a mixin that applies an operator to a field is reported, because the field type may not have the operator.
public class MixinOperatorOnFieldTests
{
    private static CompilationUnit Parse(string text) => CompilationUnit.FromText("mixin.scs", text);

    [Fact]
    public void OperatorOnField_IsReported()
    {
        var unit = Parse("public mixin Less for class {\n    implement SELF {\n"
                         + "        func IsLess(other: SELF) -> bool { return $field < other.$field; }\n    }\n}\n");

        var messages = AnalyzerRunner.Run([unit], []);

        Assert.Contains(messages, message => message.Text.StartsWith("SOC034", StringComparison.Ordinal));
    }

    // An operator on a plain value, with no field placeholder, is not a mixin field and is not reported.
    [Fact]
    public void OperatorWithoutFieldPlaceholder_IsNotReported()
    {
        var unit = Parse("public mixin Plain for class {\n    implement SELF {\n"
                         + "        func IsSmall(limit: i32) -> bool { return limit < 10; }\n    }\n}\n");

        var messages = AnalyzerRunner.Run([unit], []);

        Assert.DoesNotContain(messages, message => message.Text.StartsWith("SOC034", StringComparison.Ordinal));
    }

    [Fact]
    public void CompareToOnField_IsNotReported()
    {
        var unit = Parse("public mixin Compare for class {\n    implement SELF {\n"
                         + "        func Same(other: SELF) -> i32 { return $field.CompareTo(other.$field); }\n    }\n}\n");

        var messages = AnalyzerRunner.Run([unit], []);

        Assert.DoesNotContain(messages, message => message.Text.StartsWith("SOC034", StringComparison.Ordinal));
    }
}

