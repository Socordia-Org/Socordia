using Flo;

namespace SocordiaC.Stages;

// Rewrites each enum with `string` as its base type into a class, once the mixins are expanded and before the macros
// and the lowering read the tree. Runs before PrimaryConstructorStage, so the generated class goes through the same
// stages as a written one.
public sealed class StringEnumStage : IHandler<Driver, Driver>
{
    public async Task<Driver> HandleAsync(Driver context, Func<Driver, Task<Driver>> next)
    {
        foreach (var tree in context.Trees)
        {
            StringEnumRewriter.Rewrite(tree, context.Messages);
        }

        return await next.Invoke(context);
    }
}
