using Flo;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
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

        // The mixins of a referenced library travel as source in its MacroLibAttribute, the same way macros do.
        foreach (var source in context.ReferencedMacroSources())
        {
            var referenced = CompilationUnit.FromText(source);
            context.Messages.AddRange(referenced.Messages);
            expander.Collect(referenced);
        }

        // A library that declares mixins carries their source, so a program referencing it can use them. The source is
        // read before the expansion, because the expansion removes the declarations from the tree.
        var mixinSource = string.Join(Environment.NewLine, context.Trees.SelectMany(MixinSources));
        if (mixinSource.Length > 0)
        {
            context.AddLibrarySource(mixinSource);
        }

        foreach (var tree in context.Trees)
        {
            expander.Expand(tree);
        }

        return await next.Invoke(context);
    }

    // The source text of each mixin declaration in a unit, with its annotations, which precede the declaration's span.
    private static IEnumerable<string> MixinSources(CompilationUnit tree)
    {
        var text = tree.Document.Text.ToString();

        foreach (var mixin in tree.Declarations.Children.OfType<MixinDeclaration>())
        {
            if (mixin.Span is not { } span || span.Start < 0 || span.End > text.Length)
            {
                continue;
            }

            var annotations = string.Concat(mixin.Annotations.Select(a => AnnotationSource(a) + Environment.NewLine));
            yield return annotations + text[span.Start..span.End];
        }
    }

    private static string AnnotationSource(Annotation annotation)
    {
        var arguments = annotation.Children
            .OfType<Socordia.CodeAnalysis.AST.Literals.LiteralNode>()
            .Select(l => l.Value is string s ? "\"" + s + "\"" : l.Value?.ToString())
            .ToList();

        return "@" + annotation.Name + (arguments.Count > 0 ? "(" + string.Join(", ", arguments) + ")" : string.Empty);
    }
}