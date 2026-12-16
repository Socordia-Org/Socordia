using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;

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

    // The .NET name of a Socordia primitive, following the table the compiler uses to deduce types.
    private static readonly Dictionary<string, string> Primitives = new()
    {
        ["none"] = "System.Void",
        ["bool"] = "System.Boolean",
        ["u8"] = "System.Byte",
        ["u16"] = "System.UInt16",
        ["u32"] = "System.UInt32",
        ["u64"] = "System.UInt64",
        ["i8"] = "System.SByte",
        ["i16"] = "System.Int16",
        ["i32"] = "System.Int32",
        ["i64"] = "System.Int64",
        ["f32"] = "System.Single",
        ["f64"] = "System.Double",
        ["char"] = "System.Char",
        ["string"] = "System.String"
    };

    private static string DotNetName(string name) => Primitives.TryGetValue(name, out var dotNet) ? dotNet : name;
}
