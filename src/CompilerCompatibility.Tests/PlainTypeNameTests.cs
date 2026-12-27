using Xunit;

namespace CompilerCompatibility.Tests;

// A plain name in a type position only names a .NET type. A unit or a unit group is named with `unit`, and a tag is
// written in front of a type.
public class PlainTypeNameTests
{
    [Theory]
    [InlineData("func f(value: A) { }", "A")]
    [InlineData("unit_group weight of f64 { kg; }\nunit kg of f64;\nfunc f(value: weight) { }", "weight")]
    [InlineData("tag even(value: i32) where value % 2 == 0;\nfunc f(value: even) { }", "even")]
    public void UnitGroupOrTag_IsNotATypeWithoutItsKeyword(string code, string name)
    {
        var source = Path.Combine(Path.GetTempPath(), $"scs_{Guid.NewGuid():N}.scs");
        File.WriteAllText(source, $"{code}\nfunc main() {{ }}\n");

        var error = Assert.Throws<InvalidOperationException>(
            () => CompilerRunner.CompileWith([source, .. CompilerRunner.BaseLibrarySources]));

        Assert.Contains($"Type '{name}' not found", error.Message);
    }
}
