using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.Semantics.Types;

namespace SocordiaC.Documentation;

// The MSBuild member id of a declaration, as the XML documentation file names it: T: for a type, M: for a function.
// The id joins the namespace and the names with dots, and lists the parameter types in parentheses.
public static class MemberId
{
    // `owner` is the dotted name of the enclosing type for a member, and null for a top-level declaration.
    public static string? Of(Declaration declaration, string ns, string? owner = null)
    {
        var scope = owner is null ? ns : Qualified(ns, owner);
        return declaration switch
        {
            ClassDeclaration cls when owner is null => $"T:{Qualified(ns, cls.Name)}",
            FunctionDefinition function => $"M:{Qualified(scope, function.Signature.Name.Name)}({ParameterList(function)})",
            _ => null
        };
    }

    private static string Qualified(string ns, string name) =>
        string.IsNullOrEmpty(ns) ? name : $"{ns}.{name}";

    // The id lists the parameter types by their .NET names, as the C# compiler writes them. Other types keep their name.
    private static string ParameterList(FunctionDefinition function) =>
        string.Join(",", function.Signature.Parameters.Select(parameter => DotNetName(parameter.Type.ToString() ?? string.Empty)));

    // The .NET name of a Socordia primitive, from the shared primitive table.
    private static string DotNetName(string name) =>
        PrimitiveTypeNames.TryGetClrType(name, out var type) ? type.FullName ?? name : name;
}
