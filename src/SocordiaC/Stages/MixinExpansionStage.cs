using Flo;
using Socordia.CodeAnalysis.Mixins;
using SocordiaC.Compilation;
using SocordiaC.Compilation.Mixins;

namespace SocordiaC.Stages;

// Applies the `includes` clauses of every type. Runs before the macro expansion, so the generated members can use
// macros themselves, and before lowering, so the later stages only see ordinary declarations.
public sealed class MixinExpansionStage : IHandler<Driver, Driver>
{
    public async Task<Driver> HandleAsync(Driver context, Func<Driver, Task<Driver>> next)
    {
        // The framework types a mixin can be applied to, such as ValueTuple, live in the runtime's core library, which
        // is not one of the referenced assemblies. It is added here so the same lookup finds them.
        var references = Utils.ReferenceAssemblies.ToList();
        var core = Path.Combine(System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory(), "System.Private.CoreLib.dll");
        if (File.Exists(core) && !references.Contains(core))
            references.Add(core);

        var expander = new MixinExpander(context.Messages)
        {
            ReferenceAssemblies = references
        };
        context.MixinExpander = expander;

        // A library's mixins travel as templates in the types their declarations compile to, so a program that
        // references it can apply them without their source. They are collected first, because a mixin of the
        // compilation itself wins over one of a library with the same name.
        foreach (var template in MixinTemplateReader.Read(Utils.ReferenceAssemblies, context.Messages))
            expander.Collect(template);

        // A type can include a mixin declared in another file, so all mixins are collected first.
        foreach (var tree in context.Trees)
            expander.Collect(tree);

        foreach (var tree in context.Trees)
            expander.Expand(tree);

        // The `where` clauses of a generic mixin are checked after the types exist, because they need the resolved
        // type arguments and the members of the types.
        foreach (var application in expander.Applications)
            Utils.ScheduleMixinConstraintCheck(application.Target, application.Reference, application.Mixin);

        return await next.Invoke(context);
    }
}