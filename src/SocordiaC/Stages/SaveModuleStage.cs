using Flo;
using SocordiaC.Compilation;

namespace SocordiaC.Stages;

public sealed class SaveModuleStage : IHandler<Driver, Driver>
{
    public async Task<Driver> HandleAsync(Driver context, Func<Driver, Task<Driver>> next)
    {
        // Do not write an assembly when errors were recorded; it would be invalid or misleading.
        if (!context.HasErrors)
        {
            context.AddMacroAttribute();
            context.Compilation.Module.Save(context.Settings.OutputPath, context.Settings.DebugSymbols);

            if (context.Settings.DebugSymbols)
            {
                PortablePdbLocals.Extend(context, context.Settings.OutputPath);
            }
        }

        return await next.Invoke(context);
    }
}