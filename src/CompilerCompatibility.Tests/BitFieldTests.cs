using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// A `bitfield` combines its members with `|` into a value of its own type. A plain enum keeps rejecting `|`.
public class BitFieldTests
{
    private static Type Globals(string definitions)
    {
        var source = Path.Combine(Path.GetTempPath(), $"bitfield_{Guid.NewGuid():N}.scs");
        File.WriteAllText(source, definitions);

        return CompilerRunner.ProgramGlobals(Assembly.LoadFrom(CompilerRunner.CompileWith([source])));
    }

    [Fact]
    public void CombinedMembers_GiveTheirBitwiseOr()
    {
        var globals = Globals("""
            module App;

            bitfield Flags {
                Read = 1,
                Write = 2,
                Execute = 4
            }

            func combined() -> i32 {
                let flags = Flags::Read | Flags::Write;
                return flags;
            }

            func main() { }
            """);

        var result = globals.GetMethod("combined", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null);

        Assert.Equal(3, result);
    }

    [Fact]
    public void PlainEnum_RejectsBitwiseOr()
    {
        var source = Path.Combine(Path.GetTempPath(), $"enum_or_{Guid.NewGuid():N}.scs");
        File.WriteAllText(source, """
            module App;

            enum Color : i32 {
                Red = 1,
                Green = 2
            }

            func combined() -> i32 {
                let c = Color::Red | Color::Green;
                return 0;
            }

            func main() { }
            """);

        var ex = Assert.ThrowsAny<Exception>(() => CompilerRunner.CompileWith([source]));

        Assert.Contains("No operator", ex.Message);
    }
}
