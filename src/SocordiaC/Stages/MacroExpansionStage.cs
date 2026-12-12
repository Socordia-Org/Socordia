using Flo;
using Socordia.CodeAnalysis.Macros;

namespace SocordiaC.Stages;

// Runs after parsing and before lowering, so no later stage sees a macro call.
public sealed class MacroExpansionStage : IHandler<Driver, Driver>
{
    public async Task<Driver> HandleAsync(Driver context, Func<Driver, Task<Driver>> next)
    {
        // Macros are collected from all files first, so a call can use a macro defined in another file.
        var expander = new MacroExpander(context.Messages, context.Settings.IsDebug);
        foreach (var tree in context.Trees)
        {
            expander.Collect(tree.Declarations);
        }

        foreach (var tree in context.Trees)
        {
            expander.Expand(tree.Declarations);
        }

        return await next.Invoke(context);
    }
}
