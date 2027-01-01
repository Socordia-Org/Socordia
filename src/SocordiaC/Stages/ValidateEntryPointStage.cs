using Flo;
using Socordia.CodeAnalysis.Parsing;

namespace SocordiaC.Stages;

// A project that is not a library must provide a free function `main` as its entry point.
public sealed class ValidateEntryPointStage : IHandler<Driver, Driver>
{
    public async Task<Driver> HandleAsync(Driver context, Func<Driver, Task<Driver>> next)
    {
        if (!context.Settings.IsLibrary && !context.Settings.PrintOnly && context.Compilation.Module.EntryPoint is null)
        {
            context.Messages.Add(Message.Error(
                "Missing entry point: a project that is not a library must declare a free function 'main'."));
        }

        return await next.Invoke(context);
    }
}
