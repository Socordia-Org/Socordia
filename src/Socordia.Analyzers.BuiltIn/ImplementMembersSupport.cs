using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.TypeNames;

namespace Socordia.LSP.Analysis;

// Shared by the interface and base-class implementation rules.
public static class ImplementMembersSupport
{
    public static TypeContract? Resolve(AnalysisContext context, TypeName typeName) =>
        context.Types?.Resolve(typeName, context.Unit)
        ?? SourceContracts.Resolve(typeName, context.Unit, context.Units);

    public static IEnumerable<FunctionDefinition> CollectMethods(ClassDeclaration type,
        IReadOnlyList<CompilationUnit> units)
    {
        foreach (var function in type.Children.OfType<FunctionDefinition>())
            yield return function;

        foreach (var unit in units)
        {
            foreach (var implementation in unit.Declarations.Children.OfType<ImplementationDeclaration>())
            {
                if (TypeNameText.SimpleNameOrText(implementation.Target) != type.Name)
                    continue;

                foreach (var function in implementation.Members.OfType<FunctionDefinition>())
                    yield return function;
            }
        }
    }

    public static bool IsImplemented(ContractMember member, IReadOnlyList<FunctionDefinition> methods)
    {
        var key = ContractSignature.Key(member);
        return methods.Any(method => KeyOf(method) == key);
    }

    public static ImplementMember ToPlanMember(ContractMember member, bool requiresOverride) =>
        new(member.Name, member.Parameters, member.ReturnType, requiresOverride, member.Access);

    public static (int Start, int End)? NameSpan(CompilationUnit unit, ClassDeclaration type)
    {
        if (type.Span is not { } span)
            return null;

        var text = unit.Document.Text;
        var start = Math.Clamp(span.Start, 0, text.Length);
        var end = Math.Clamp(span.End, start, text.Length);
        var name = type.Name;

        for (var index = text.IndexOf(name, start, StringComparison.Ordinal);
             index >= 0 && index + name.Length <= end;
             index = text.IndexOf(name, index + 1, StringComparison.Ordinal))
        {
            var before = index == 0 || !IsIdentifierChar(text[index - 1]);
            var after = index + name.Length >= text.Length || !IsIdentifierChar(text[index + name.Length]);
            if (before && after)
                return (index, index + name.Length);
        }

        return (start, end);
    }

    private static string KeyOf(FunctionDefinition function)
    {
        var parameters = string.Join(",", function.Signature.Parameters.Select(parameter =>
            (parameter.IsOut ? "out " : string.Empty) + ContractSignature.Normalize(parameter.Type.ToString())));
        return $"{function.Signature.Name.Name}({parameters})";
    }

    private static bool IsIdentifierChar(char value) => char.IsLetterOrDigit(value) || value == '_';
}
