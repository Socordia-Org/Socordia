using Flo;
using SocordiaC.Compilation;

namespace SocordiaC.Stages;

// Checks the type arguments of applied generic mixins right after the types and their constructors exist, while the
// declaration mappings are still available. `new()` constraints need the generated parameterless constructor.
public sealed class ValidateMixinConstraintsStage : IHandler<Driver, Driver>
{
    public async Task<Driver> HandleAsync(Driver context, Func<Driver, Task<Driver>> next)
    {
        Utils.ValidatePendingMixinConstraints();
        return await next.Invoke(context);
    }
}
