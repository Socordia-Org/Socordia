using Flo;
using Socordia.CodeAnalysis.Macros;

namespace SocordiaC.Stages;

// Runs after parsing and before lowering, so no later stage sees a macro call.
public sealed class MacroExpansionStage : IHandler<Driver, Driver>
{
    public async Task<Driver> HandleAsync(Driver context, Func<Driver, Task<Driver>> next)
    {
        var expander = new MacroExpander(context.Messages, context.Settings.IsDebug);

        // Macro references are parsed only to register their macros. Their trees are never added to the output.
        foreach (var reference in context.Settings.MacroReferences ?? [])
        {
            if (!File.Exists(reference))
            {
                context.Messages.Add(Socordia.CodeAnalysis.Parsing.Message.Error($"Macro reference '{reference}' does not exist."));
                continue;
            }

            var referenced = Socordia.CodeAnalysis.AST.CompilationUnit.FromFile(reference);
            context.Messages.AddRange(referenced.Messages);
            expander.Collect(referenced.Declarations);
        }

        // Macros are collected from all files first, so a call can use a macro defined in another file.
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
