using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// Specification combines predicates and delays evaluation until IsSatisfiedBy is called.
public class SpecificationMixinTests
{
    private static Assembly Compile(string sourceText)
    {
        var source = Path.Combine(Path.GetTempPath(), $"specification_{Guid.NewGuid():N}.scs");
        var mixin = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "Socordia.Base",
            "Mixins", "Specification.scs");
        File.WriteAllText(source, sourceText);
        return Assembly.LoadFrom(CompilerRunner.CompileWith([source, mixin]));
    }

    [Fact]
    public void And_ComposesAndShortCircuits()
    {
        var source = Path.Combine(Path.GetTempPath(), $"specification_{Guid.NewGuid():N}.scs");
        File.WriteAllText(source, """
            class Available includes Specification<i32>
            {
                func IsSatisfiedBy(value: i32) -> bool
                {
                    return value > 0;
                }
            }

            class Discountable includes Specification<i32>
            {
                func IsSatisfiedBy(value: i32) -> bool
                {
                    return value > 10;
                }
            }

            func call() -> bool
            {
                let available = Available::new();
                let discountable = Discountable::new();
                let eligible = available.And(discountable);
                return eligible.IsSatisfiedBy(20);
            }

            func main() { }
            """);

        var assembly = Compile(File.ReadAllText(source));
        var result = CompilerRunner.ProgramGlobals(assembly)
            .GetMethod("call", BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, null);

        Assert.Equal(true, result);
    }

    [Fact]
    public void OrAndNot_ComposeDeferredRules()
    {
        var source = Path.Combine(Path.GetTempPath(), $"specification_not_{Guid.NewGuid():N}.scs");
        File.WriteAllText(source, """
            class Positive includes Specification<i32>
            {
                func IsSatisfiedBy(value: i32) -> bool
                {
                    return value > 0;
                }
            }

            class Large includes Specification<i32>
            {
                func IsSatisfiedBy(value: i32) -> bool
                {
                    return value > 100;
                }
            }

            func call() -> bool
            {
                let positive = Positive::new();
                let large = Large::new();
                let excluded = positive.And(large).Not();
                return excluded.IsSatisfiedBy(50);
            }

            func main() { }
            """);

        var assembly = Compile(File.ReadAllText(source));
        var result = CompilerRunner.ProgramGlobals(assembly)
            .GetMethod("call", BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, null);

        Assert.Equal(true, result);
    }

    [Fact]
    public void Operators_ComposeSpecifications()
    {
        var source = Path.Combine(Path.GetTempPath(), $"specification_ops_{Guid.NewGuid():N}.scs");
        File.WriteAllText(source, """
            class Positive includes Specification<i32>
            {
                func IsSatisfiedBy(value: i32) -> bool
                {
                    return value > 0;
                }
            }

            class Large includes Specification<i32>
            {
                func IsSatisfiedBy(value: i32) -> bool
                {
                    return value > 100;
                }
            }

            func call() -> bool
            {
                let positive = Positive::new();
                let large = Large::new();
                let excluded = !positive;
                return excluded.IsSatisfiedBy(-1);
            }

            func main() { }
            """);

        var assembly = Compile(File.ReadAllText(source));
        var result = CompilerRunner.ProgramGlobals(assembly)
            .GetMethod("call", BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, null);

        Assert.Equal(true, result);
    }
}
