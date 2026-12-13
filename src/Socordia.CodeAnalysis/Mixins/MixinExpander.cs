using System.Text.RegularExpressions;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.Parsing;

namespace Socordia.CodeAnalysis.Mixins;

// Applies the mixins of an `includes` clause. The declaration of a mixin is parsed again for every type that uses it,
// with `SELF` replaced by that type and the arguments pasted in, so every generated member has its own parent.
public sealed class MixinExpander(List<Message> messages)
{
    private readonly Dictionary<string, MixinSource> _mixins = new(StringComparer.Ordinal);

    // The mixins a unit declares, each with the text this expander needs to reuse it.
    public void Collect(CompilationUnit unit)
    {
        var documentText = unit.Document.Text.ToString();

        foreach (var mixin in unit.Declarations.Children.OfType<MixinDeclaration>())
        {
            if (mixin.Span is not { } span || span.Start < 0 || span.End > documentText.Length)
                continue;

            _mixins[mixin.Name] = new MixinSource(mixin, documentText[span.Start..span.End], documentText);
        }
    }

    // Applies every `includes` clause of the unit, so the generated members are part of the tree afterwards. A mixin
    // declaration is a template for the compiler, so it leaves the tree unless the caller keeps it, as an editor does
    // to show where a member came from.
    public void Expand(CompilationUnit unit, bool keepDeclarations = false)
    {
        var documentText = unit.Document.Text.ToString();

        foreach (var type in unit.Declarations.Children.OfType<ClassDeclaration>().ToList())
        {
            foreach (var reference in type.Includes.ToList())
                Apply(unit, type, reference, documentText);
        }

        if (keepDeclarations)
            return;

        foreach (var mixin in unit.Declarations.Children.OfType<MixinDeclaration>().ToList())
            unit.Declarations.Children.Remove(mixin);
    }

    private void Apply(CompilationUnit unit, ClassDeclaration type, MixinReference reference, string documentText)
    {
        if (!_mixins.TryGetValue(reference.Name, out var mixin))
        {
            messages.Add(Message.Error($"Mixin '{reference.Name}' is not known."));
            return;
        }

        var kind = type is StructDeclaration ? "struct" : "class";

        if (mixin.Declaration.TargetKinds.Count > 0 && !mixin.Declaration.TargetKinds.Contains(kind))
        {
            messages.Add(Message.Error($"Mixin '{reference.Name}' cannot be used on {kind} '{type.Name}', "
                                       + $"it fits {string.Join(" and ", mixin.Declaration.TargetKinds)}."));
            return;
        }

        if (ApplySource(mixin, reference, type, documentText) is not { } generated)
            return;

        // An annotation written before the `mixin` keyword is not part of the declaration's source text, so it is
        // taken from the original declaration. Annotations in the body are part of the parsed result below.
        type.Annotations.AddRange(mixin.Declaration.Annotations);
        type.Implementations.AddRange(generated.Implementations);

        foreach (var member in generated.Members.ToList())
        {
            // A node can only belong to one parent, so it is released from the mixin declaration first.
            generated.Children.Remove(member);

            // `implement SELF` names the target, so the block already belongs to the type.
            if (member is ImplementationDeclaration implementation)
                unit.Declarations.Children.Add(implementation);
            else
                type.Children.Add(member);
        }
    }

    // Parses the mixin declaration with `SELF` and the `$`-placeholders of the parameters replaced, so the result is
    // the code the type asked for.
    private MixinDeclaration? ApplySource(MixinSource mixin, MixinReference reference, ClassDeclaration type,
        string documentText)
    {
        var source = Regex.Replace(mixin.Source, @"\bSELF\b", type.Name);
        var parameters = mixin.Declaration.Parameters.ToList();

        for (var index = 0; index < parameters.Count; index++)
        {
            var parameter = parameters[index];
            var value = ArgumentText(reference, index, parameter, mixin, documentText);

            if (value is null)
            {
                messages.Add(Message.Error(
                    $"Mixin '{reference.Name}' needs an argument for parameter '{parameter.Name}'."));
                return null;
            }

            source = source.Replace("$" + parameter.Name, value);
        }

        var unit = CompilationUnit.FromText("mixin.scs", source);
        var declaration = unit.Declarations.Children.OfType<MixinDeclaration>().SingleOrDefault();

        if (unit.Messages.Count > 0)
            messages.AddRange(unit.Messages);

        if (declaration is not null)
            return declaration;

        messages.Add(Message.Error($"The declaration of mixin '{reference.Name}' could not be read."));

        return null;
    }

    // The source text of the argument for a parameter: by name, by position when no argument is named, or the
    // parameter's own default.
    private static string? ArgumentText(MixinReference reference, int index, ParameterDeclaration parameter,
        MixinSource mixin, string documentText)
    {
        var arguments = reference.Arguments.ToList();

        var named = arguments.FirstOrDefault(argument => argument.Name == parameter.Name);
        if (named is not null)
            return SourceOf(named.Value, documentText);

        if (arguments.All(argument => argument.Name is null) && index < arguments.Count)
            return SourceOf(arguments[index].Value, documentText);

        // A default is written in the mixin's own document, so its span belongs to that text.
        return parameter.DefaultValue is { } fallback ? SourceOf(fallback, mixin.DocumentText) : null;
    }

    // The text a node was written as, or null when it carries no position.
    private static string? SourceOf(AstNode node, string documentText)
    {
        if (node.Span is not { } span || span.Start < 0 || span.End > documentText.Length)
            return null;

        return documentText[span.Start..span.End];
    }

    private sealed record MixinSource(MixinDeclaration Declaration, string Source, string DocumentText);
}