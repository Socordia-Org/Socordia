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
            expander.Collect(tree.Declarations, document: tree.Document);
        }

        // Macros from referenced assemblies are read from their MacroLibAttribute and collected as well.
        foreach (var source in context.ReferencedMacroSources())
        {
            var referenced = Socordia.CodeAnalysis.AST.CompilationUnit.FromText(source);
            context.Messages.AddRange(referenced.Messages);
            expander.Collect(referenced.Declarations, fromReference: true, document: referenced.Document);
        }

        foreach (var tree in context.Trees)
        {
            expander.Expand(tree.Declarations, tree.Document);
        }

        // A library that declares macros carries their source, so a program referencing it can use them. Only the
        // macro declarations are stored, so the library's other code is not compiled again by the program.
        var macroSource = string.Join(Environment.NewLine, context.Trees.SelectMany(MacroSources));
        if (macroSource.Length > 0)
        {
            context.AddLibrarySource(macroSource);
        }

        return await next.Invoke(context);
    }

    // The source text of each macro declaration in a unit, with its annotations, which precede the declaration's span.
    private static IEnumerable<string> MacroSources(Socordia.CodeAnalysis.AST.CompilationUnit tree)
    {
        var text = tree.Document.Text.ToString();
        foreach (var macro in tree.Declarations.Children.OfType<MacroDeclaration>())
        {
            if (macro.Span is not { } span || span.Start < 0 || span.End > text.Length)
            {
                continue;
            }

            var annotations = string.Concat(macro.Annotations.Select(a => AnnotationSource(a) + Environment.NewLine));
            yield return annotations + text[span.Start..span.End];
        }
    }

    private static string AnnotationSource(Socordia.CodeAnalysis.AST.Annotation annotation)
    {
        var arguments = annotation.Children
            .OfType<Socordia.CodeAnalysis.AST.Literals.LiteralNode>()
            .Select(l => l.Value is string s ? $"\"{s}\"" : l.Value?.ToString())
            .ToList();
        return "@" + annotation.Name + (arguments.Count > 0 ? "(" + string.Join(", ", arguments) + ")" : string.Empty);
    }
}
