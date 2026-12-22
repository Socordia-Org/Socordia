using System.Reflection;
using Socordia.Semantics.Binding;
using Socordia.Semantics.Symbols;

namespace Socordia.Semantics.Library;

// The print and println aliases the language makes available everywhere. They stand for the Console methods, so
// their overloads are the console's overloads and a call resolves by argument count like any other function.
public static class PrintAliases
{
    public static readonly IReadOnlyList<(string Alias, string Type, string Method)> Entries =
    [
        ("print", "System.Console", "Write"),
        ("println", "System.Console", "WriteLine")
    ];

    public static bool Is(string? name) => Entries.Any(entry => string.Equals(entry.Alias, name, StringComparison.Ordinal));

    public static bool TryGetTarget(string? alias, out string type, out string method)
    {
        foreach (var entry in Entries)
        {
            if (string.Equals(entry.Alias, alias, StringComparison.Ordinal))
            {
                type = entry.Type;
                method = entry.Method;
                return true;
            }
        }

        type = string.Empty;
        method = string.Empty;
        return false;
    }

    // One symbol per overload, named after the alias. The reflected method is kept, so a hover or a signature help
    // can show the console signature.
    public static IReadOnlyList<Symbol> Symbols(string alias)
    {
        var entry = Entries.FirstOrDefault(candidate => string.Equals(candidate.Alias, alias, StringComparison.Ordinal));
        if (entry.Alias is null)
            return [];

        return LibraryIndex.MethodsOf(entry.Type, entry.Method, isStatic: true)
            .Where(method => !method.IsSpecialName && !method.IsGenericMethodDefinition)
            .OrderBy(method => method.GetParameters().Length)
            .DistinctBy(method => SignatureKey(method))
            .Select(method => (Symbol)new MemberSymbol(alias, SymbolKind.Alias, MemberAccessKind.Static,
                new TypeSymbol(entry.Type, TypeSymbolKind.LibraryType), clrMember: method,
                parameters: ParametersOf(method)))
            .ToList();
    }

    private static string SignatureKey(MethodInfo method) =>
        string.Join(",", method.GetParameters().Select(parameter => parameter.ParameterType.FullName));

    internal static IReadOnlyList<ParameterSymbol> ParametersOf(MethodBase method) => ParametersOf(method.GetParameters());

    internal static IReadOnlyList<ParameterSymbol> ParametersOf(ParameterInfo[] parameters)
    {
        var symbols = new List<ParameterSymbol>(parameters.Length);

        for (var i = 0; i < parameters.Length; i++)
        {
            var parameter = parameters[i];
            var type = parameter.ParameterType;
            var elementType = type.IsByRef ? type.GetElementType()! : type;
            symbols.Add(new ParameterSymbol(parameter.Name ?? $"arg{i}", TypeResolver.FromClrType(elementType), i,
                parameter.IsOptional, type.IsByRef && parameter.IsOut,
                parameter.IsDefined(typeof(ParamArrayAttribute))));
        }

        return symbols;
    }
}
