using Socordia.CodeAnalysis.AST;
using SocordiaC.Analysis;
using Xunit;

namespace CompilerCompatibility.Tests;

// SOC042: a `$rule` whose side no `$code` in the same mixin asks for can never be selected.
public class UnusedMixinRuleTests
{
    private static CompilationUnit Parse(string text) => CompilationUnit.FromText("mixin.scs", text);

    [Fact]
    public void RuleWithoutCode_IsReported()
    {
        var unit = Parse("public mixin Texted for class {\n    implement SELF {\n"
                         + "        $rule(text, i32) { \"number\" }\n"
                         + "        $rule(other, i32) { \"other\" }\n"
                         + "        func Describe() -> string { return $fields { $code(text, $field) }; }\n"
                         + "    }\n}\n");

        var messages = AnalyzerRunner.Run([unit], []);

        Assert.Contains(messages, message => message.Text.StartsWith("SOC042", StringComparison.Ordinal)
                                             && message.Text.Contains("'other'", StringComparison.Ordinal));
        Assert.DoesNotContain(messages, message => message.Text.StartsWith("SOC042", StringComparison.Ordinal)
                                                   && message.Text.Contains("'text'", StringComparison.Ordinal));
    }

    [Fact]
    public void CodeInsideRule_CountsAsUsage()
    {
        var unit = Parse("public mixin Texted for class {\n    implement SELF {\n"
                         + "        $rule(text, *[]) { $code(text, $value) }\n"
                         + "        $rule(text, i32) { \"number\" }\n"
                         + "        func Describe() -> string { return $fields { $code(text, $field) }; }\n"
                         + "    }\n}\n");

        var messages = AnalyzerRunner.Run([unit], []);

        Assert.DoesNotContain(messages, message => message.Text.StartsWith("SOC042", StringComparison.Ordinal));
    }

    [Fact]
    public void CodeInStringOrComment_DoesNotCount()
    {
        var unit = Parse("public mixin Texted for class {\n    implement SELF {\n"
                         + "        $rule(text, i32) { \"number\" }\n"
                         + "        // $code(text, $field)\n"
                         + "        func Describe() -> string { return \"$code(text, $field)\"; }\n"
                         + "    }\n}\n");

        var messages = AnalyzerRunner.Run([unit], []);

        Assert.Contains(messages, message => message.Text.StartsWith("SOC042", StringComparison.Ordinal));
    }
}
