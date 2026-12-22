using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.TypeNames;
using Socordia.Semantics.Symbols;

namespace Socordia.Semantics.Binding;

internal static class AstShapes
{
    public static string? MemberNameOf(AstNode node) => node switch
    {
        Identifier identifier => identifier.Name,
        CallExpression call => call.Callee.Name,
        _ => null
    };

    // The type name text of a dotted or static access: `System.Console`, `Lib.Box`.
    public static string? TypeNameText(AstNode node) => node switch
    {
        Identifier identifier => identifier.Name,
        BinaryOperatorExpression { Operator: "." or "::" } binary =>
            Join(TypeNameText(binary.Left), TypeNameText(binary.Right)),
        _ => null
    };

    // The type name text of a dotted access only: `Lib.Box`. A static access on the left gives no name.
    public static string? DottedTypeNameText(AstNode node) => node switch
    {
        Identifier identifier => identifier.Name,
        BinaryOperatorExpression { Operator: "." } binary =>
            Join(DottedTypeNameText(binary.Left), DottedTypeNameText(binary.Right)),
        _ => null
    };

    public static string? Join(string? left, string? right) =>
        left is null || right is null ? null : $"{left}.{right}";

    public static string LastSegment(string name) => name[(name.LastIndexOf('.') + 1)..];

    public static string WithoutTypeArguments(string typeName)
    {
        var open = typeName.IndexOf('<');
        return open < 0 ? typeName : typeName[..open].TrimEnd();
    }

    public static string SimpleTypeNameOf(string typeName) => LastSegment(WithoutTypeArguments(typeName));

    // `unit mA` and `Lib.Box` both name the last part for the lookup, which is the type name itself.
    public static string? SimpleName(TypeName? type) => type switch
    {
        null or NoTypeName => null,
        UnitTypeName unit => unit.Unit.Name,
        SimpleTypeName simple => simple.Name,
        QualifiedTypeName qualified => qualified.Type.ToString(),
        _ => type.ToString()
    };

    // A no-type name stands for a binding without an explicit type, so it is shown as unknown rather than by its
    // internal class name. Unit types are spelled as they are written, `unit A`.
    public static string? TypeDisplay(TypeName? type) => type switch
    {
        null => null,
        NoTypeName => null,
        UnitTypeName unit => "unit " + unit.Unit.Name,
        _ => type.ToString()
    };

    public static string? PrimitiveTypeOf(object? value) => value switch
    {
        true or false => "bool",
        byte => "u8",
        sbyte => "i8",
        short => "i16",
        ushort => "u16",
        int => "i32",
        uint => "u32",
        long => "i64",
        ulong => "u64",
        float => "f32",
        double => "f64",
        string => "string",
        char => "char",
        _ => null
    };

    public static bool IsPrimitiveTypeName(string name) => name switch
    {
        "bool" or "u8" or "i8" or "i16" or "u16" or "i32" or "u32" or "i64" or "u64" or "f16" or "f32" or "f64"
            or "string" or "char" or "obj" or "none" => true,
        _ => false
    };

    // The type of a for-loop variable is the element type: an array's element type or the single type argument of a
    // generic sequence such as IAsyncEnumerable<T>, IEnumerable<T> or List<T>.
    public static string? ElementType(string? type)
    {
        if (type is null)
            return null;

        var trimmed = type.Trim();

        if (trimmed.EndsWith("[]", StringComparison.Ordinal))
            return trimmed[..^2];

        var open = trimmed.IndexOf('<');
        if (open < 0 || !trimmed.EndsWith('>'))
            return trimmed;

        var arguments = SplitTypeArguments(trimmed[(open + 1)..^1]);
        return arguments.Count == 1 ? arguments[0].Trim() : trimmed;
    }

    public static List<string> SplitTypeArguments(string text)
    {
        var arguments = new List<string>();
        var depth = 0;
        var start = 0;

        for (var i = 0; i < text.Length; i++)
        {
            switch (text[i])
            {
                case '<':
                    depth++;
                    break;
                case '>':
                    depth--;
                    break;
                case ',' when depth == 0:
                    arguments.Add(text[start..i]);
                    start = i + 1;
                    break;
            }
        }

        arguments.Add(text[start..]);
        return arguments;
    }

    public static bool IsSimpleIdentifier(string text)
    {
        if (text.Length == 0 || !(char.IsLetter(text[0]) || text[0] == '_'))
            return false;

        return text.All(c => char.IsLetterOrDigit(c) || c == '_');
    }

    // The mixin a generated member came from. A member written in the document itself has a position, so it is not
    // reported as generated even when it stands beside a generated one.
    public static MixinDeclaration? MixinOf(AstNode node)
    {
        if (node.Span is not null || node.Origin is not { } origin)
            return null;

        for (var current = origin; current is not null; current = current.HasParent ? current.Parent : null)
        {
            if (current is MixinDeclaration mixin)
                return mixin;
        }

        return null;
    }

    public static bool IsTypeDeclaration(Declaration declaration) => declaration
        is ClassDeclaration or EnumDeclaration or UnionDeclaration
        or BitFieldDeclaration or UnitDeclaration or UnitGroupDeclaration or DelegateDeclaration or TypeAliasDeclaration
        or MixinDeclaration;

    // The nearest node that carries a span, which is where resolution starts for a node without one.
    public static AstNode? CursorOf(AstNode node)
    {
        for (var current = node; current is not null; current = current.HasParent ? current.Parent : null)
        {
            if (current.Span is not null)
                return current;
        }

        return null;
    }

}
