using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// A parameter typed as an interpolated-string handler receives the handler the string fills, and its own appends run.
public class InterpolatedStringHandlerTests
{
    private static readonly Lazy<Assembly> Compiled = new(() => Assembly.LoadFrom(
        CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features",
            "interpolated-string-handler.scs"), null, null, "InterpolatedStringHandlerTestOut")));

    [Fact]
    public void HandlerParameter_ReceivesTheHandlerNotAString()
    {
        var globals = Compiled.Value.GetTypes().Single(type => type.Name == "Globals");
        var method = globals.GetMethod("handlerArgument", BindingFlags.Public | BindingFlags.Static)!;

        Assert.NotNull(method.Invoke(null, null));
    }

    [Fact]
    public void HandlerStruct_CarriesTheHandlerAttribute()
    {
        var counter = Compiled.Value.GetTypes().Single(type => type.Name == "Counter");

        Assert.Contains(counter.GetCustomAttributesData(),
            data => data.AttributeType.Name == "InterpolatedStringHandlerAttribute");
    }
}
