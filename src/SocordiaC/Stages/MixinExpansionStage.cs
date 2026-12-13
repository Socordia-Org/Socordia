using Flo;
using Socordia.CodeAnalysis.Mixins;

namespace SocordiaC.Stages;

// Applies the `includes` clauses of every type. Runs before the macro expansion, so the generated members can use
// macros themselves, and before lowering, so the later stages only see ordinary declarations.
public sealed class MixinExpansionStage : IHandler<Driver, Driver>
{
    public async Task<Driver> HandleAsync(Driver context, Func<Driver, Task<Driver>> next)
    {
        var expander = new MixinExpander(context.Messages);

        // A type can include a mixin declared in another file, so all mixins are collected first.
        foreach (var tree in context.Trees)
        {
            expander.Collect(tree);
        }

        foreach (var tree in context.Trees)
        {
            expander.Expand(tree);
        }

        return await next.Invoke(context);
    }
}