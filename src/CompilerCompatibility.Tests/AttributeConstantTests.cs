using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

public class AttributeConstantTests
{
    private static readonly Lazy<Assembly> Constants = new(() => Assembly.LoadFrom(CompilerRunner.CompileLibrary(
        Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "attribute-constants.scs"))));

    private static object? PermissionValueOf(string typeName)
    {
        var type = Constants.Value.GetTypes().Single(candidate => candidate.Name == typeName);
        var attribute = type.GetCustomAttributesData().Single(data => data.AttributeType.Name == "PermissionAttribute");

        return attribute.ConstructorArguments[0].Value;
    }

    [Fact]
    public void Attribute_WithEnumFlags_FoldsTheCombinedValue()
    {
        Assert.Equal(3, PermissionValueOf("FlagsEnum"));
    }

    // `|` combines enum members only for an enum marked `@Flags`, so a plain enum is rejected at the attribute.
    [Fact]
    public void Attribute_OrOfMembersOfAnEnumWithoutFlags_IsRejected()
    {
        var path = Path.Combine(Path.GetTempPath(), $"flags_{Guid.NewGuid():N}.scs");
        File.WriteAllText(path, """
            import System;

            enum Plain { A = 1, B = 2 }

            class PermissionAttribute : Attribute includes Constructor {
                let mut Value: i32;

                func new(value: i32) {
                    self.Value = value;
                }
            }

            @Permission(Plain::A | Plain::B)
            class Marked {}

            func main() {
            }
            """);

        try
        {
            var error = Assert.Throws<InvalidOperationException>(() => CompilerRunner.CompileLibrary(path));
            Assert.Contains("Only values of an enum marked `@Flags` can be combined with `|`.", error.Message);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Attribute_WithArithmeticOnAConstant_FoldsTheResult()
    {
        Assert.Equal(21, PermissionValueOf("Arithmetic"));
    }

    [Fact]
    public void Attribute_WithBitwiseOperators_FoldsTheResult()
    {
        Assert.Equal(0xF0, PermissionValueOf("Bitwise"));
    }

    [Fact]
    public void Attribute_WithAConditional_FoldsTheChosenBranch()
    {
        Assert.Equal(7, PermissionValueOf("Conditional"));
    }

    [Fact]
    public void Attribute_WithAShiftOfAnEnumMember_FoldsTheResult()
    {
        Assert.Equal(8, PermissionValueOf("Shifted"));
    }

    [Fact]
    public void Attribute_WithARightShiftOfLiterals_FoldsTheResult()
    {
        Assert.Equal(0, PermissionValueOf("RightShifted"));
    }

    [Fact]
    public void Attribute_WithALeftShiftOfAConstant_FoldsTheResult()
    {
        Assert.Equal(160, PermissionValueOf("ConstantShifted"));
    }

    [Fact]
    public void Enum_MemberWithAnExpression_FoldsTheValue()
    {
        var shifts = Constants.Value.GetTypes().Single(type => type.Name == "Shifts");

        Assert.Equal(0, shifts.GetField("Small")!.GetRawConstantValue());
        Assert.Equal(16, shifts.GetField("Big")!.GetRawConstantValue());
        Assert.Equal(7, shifts.GetField("Mixed")!.GetRawConstantValue());
    }

    // A shifted enum value keeps its enum, so it can still be combined with `|` for a `@Flags` enum.
    [Fact]
    public void Attribute_OrOfAShiftedEnumConstant_FoldsTheResult()
    {
        Assert.Equal(16 | 2, PermissionValueOf("ShiftedFlags"));
    }
}
