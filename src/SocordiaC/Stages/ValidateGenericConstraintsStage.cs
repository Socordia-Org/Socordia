using Flo;
using SocordiaC.Compilation;

namespace SocordiaC.Stages;

// Checks the type arguments of generic instantiations after all types, fields and constructors exist, so a
// `new()` constraint can see the generated or written parameterless constructor of a type.
public sealed class ValidateGenericConstraintsStage : IHandler<Driver, Driver>
{
    public async Task<Driver> HandleAsync(Driver context, Func<Driver, Task<Driver>> next)
    {
        Utils.ValidatePendingGenericConstraints();
        return await next.Invoke(context);
    }
}
