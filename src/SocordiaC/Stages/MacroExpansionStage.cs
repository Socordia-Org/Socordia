using Flo;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.Macros;

namespace SocordiaC.Stages;

// Runs after parsing and before lowering, so no later stage sees a macro call.
public sealed class MacroExpansionStage : IHandler<Driver, Driver>
{
    public async Task<Driver> HandleAsync(Driver context, Func<Driver, Task<Driver>> next)
    {
        var expander = new MacroExpander(context.Messages, context.Settings.IsDebug);
        context.Macros = expander;

        // Macros are collected from all files first, so a call can use a macro defined in another file.
        foreach (var tree in context.Trees)
        {
            expander.Collect(tree.Declarations);
        }

        // Macros from referenced assemblies are read from their MacroLibAttribute and collected as well.
        foreach (var source in context.ReferencedMacroSources())
        {
            var referenced = Socordia.CodeAnalysis.AST.CompilationUnit.FromText(source);
            context.Messages.AddRange(referenced.Messages);
            expander.Collect(referenced.Declarations, fromReference: true);
        }

        foreach (var tree in context.Trees)
        {
            expander.Expand(tree.Declarations, tree.Document);
        }

        // A library that declares macros carries their source, so a program referencing it can use them.
        var macroSource = string.Join(Environment.NewLine, context.Trees
            .Where(tree => tree.Declarations.Children.OfType<MacroDeclaration>().Any())
            .Select(tree => tree.Document.Text));
        if (macroSource.Length > 0)
        {
            context.SetMacroSource(macroSource);
        }

        return await next.Invoke(context);
    }
}
