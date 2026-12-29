using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// A parameter marked `@ConstantExpected` takes only a value known at compile time. The marker is emitted as the
// ConstantExpectedAttribute of the runtime, as C# does.
public class ConstantExpectedTests
{
    private static string Source(string text)
    {
        var path = Path.Combine(Path.GetTempPath(), $"constexp_{Guid.NewGuid():N}.scs");
        File.WriteAllText(path, text);

        return path;
    }

    [Fact]
    public void LiteralAndConstantArguments_AreAccepted()
    {
        var dll = CompilerRunner.CompileWith([Source("""
            func format(value: i32, @ConstantExpected radix: i32) -> i32 {
                return value + radix;
            }

            let Base: i32 = 16;

            func literal() -> i32 {
                return format(1, 16);
            }

            func named() -> i32 {
                return format(1, Base);
            }

            func main() { }
            """)], "--root-namespace", "ConstantOkOut");

        var globals = CompilerRunner.ProgramGlobals(Assembly.LoadFrom(dll));

        Assert.Equal(17, globals.GetMethod("literal", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null));
        Assert.Equal(17, globals.GetMethod("named", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null));
    }

    // A constant of a user type, here an enum member, is accepted as a constant argument.
    [Fact]
    public void UserTypeConstant_IsAccepted()
    {
        var dll = CompilerRunner.CompileWith([Source("""
            enum Access { Read = 1, Write = 2, Execute = 4 }

            let DefaultAccess: Access = Access::Write;

            func check(@ConstantExpected access: Access) -> i32 {
                return 1;
            }

            func literal() -> i32 {
                return check(Access::Read);
            }

            func named() -> i32 {
                return check(DefaultAccess);
            }

            func main() { }
            """)], "--root-namespace", "UserTypeConstantOut");

        var globals = CompilerRunner.ProgramGlobals(Assembly.LoadFrom(dll));

        Assert.Equal(1, globals.GetMethod("literal", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null));
        Assert.Equal(1, globals.GetMethod("named", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null));
    }

    [Fact]
    public void StructConstruction_IsNotAConstant()
    {
        var error = Assert.ThrowsAny<Exception>(() => CompilerRunner.CompileWith([Source("""
            class Point {
                let X: i32;
                let Y: i32;
                constructor(x: i32, y: i32) { self.X = x; self.Y = y; }
            }

            func check(@ConstantExpected point: Point) -> i32 {
                return 1;
            }

            func caller() -> i32 {
                return check(Point::new(1, 2));
            }

            func main() { }
            """)], "--root-namespace", "StructConstructionOut"));

        Assert.Contains("'point' must be a compile-time constant", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void RunTimeArgument_IsAnErrorAtTheArgument()
    {
        var error = Assert.ThrowsAny<Exception>(() => CompilerRunner.CompileWith([Source("""
            func format(value: i32, @ConstantExpected radix: i32) -> i32 {
                return value + radix;
            }

            func input() -> i32 {
                return 16;
            }

            func caller() -> i32 {
                return format(1, input());
            }

            func main() { }
            """)], "--root-namespace", "ConstantErrorOut"));

        Assert.Contains("'radix' must be a compile-time constant", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ConstantExpectedAttribute_IsEmittedOnTheParameter()
    {
        var dll = CompilerRunner.CompileWith([Source("""
            func format(value: i32, @ConstantExpected radix: i32) -> i32 {
                return value + radix;
            }

            func main() { }
            """)], "--root-namespace", "ConstantEmitOut");

        var globals = CompilerRunner.ProgramGlobals(Assembly.LoadFrom(dll));
        var parameter = globals.GetMethod("format", BindingFlags.Public | BindingFlags.Static)!.GetParameters()[1];

        Assert.Contains(parameter.GetCustomAttributesData(),
            data => data.AttributeType == typeof(System.Diagnostics.CodeAnalysis.ConstantExpectedAttribute));
    }
}
