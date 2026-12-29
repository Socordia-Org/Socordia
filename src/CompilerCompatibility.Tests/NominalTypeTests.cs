using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// `nominal type` wraps one value of a number, decimal, Half or Guid in its own type, read through `Value`.
public class NominalTypeTests
{
    private static Type Globals(string definitions)
    {
        var source = Path.Combine(Path.GetTempPath(), $"nominal_{Guid.NewGuid():N}.scs");
        File.WriteAllText(source, definitions);

        return CompilerRunner.ProgramGlobals(Assembly.LoadFrom(CompilerRunner.CompileWith([source])));
    }

    [Fact]
    public void Construction_StoresTheValueReadableThroughValue()
    {
        var globals = Globals("""
            module App;

            public nominal type CustomerId = i64;

            public func make() -> i64 {
                let customer: CustomerId = CustomerId::new(42);
                return customer.Value;
            }

            func main() { }
            """);

        var result = globals.GetMethod("make", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null);

        Assert.Equal(42L, result);
    }

    [Fact]
    public void StringBase_IsRejectedAtTheBaseType()
    {
        var source = Path.Combine(Path.GetTempPath(), $"nominal_bad_{Guid.NewGuid():N}.scs");
        File.WriteAllText(source, """
            module App;

            public nominal type Label = string;

            func main() { }
            """);

        var ex = Assert.ThrowsAny<Exception>(() => CompilerRunner.CompileWith([source]));

        Assert.Contains("can only wrap a number, decimal, Half or Guid", ex.Message);
    }
}
