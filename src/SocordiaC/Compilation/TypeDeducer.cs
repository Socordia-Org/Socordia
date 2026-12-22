using Cilica.AsmIO;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Literals;
using Socordia.CodeAnalysis.AST.TypeNames;
using Socordia.Semantics.Types;

namespace SocordiaC.Compilation;

public static class TypeDeducer
{
    public static bool TryGetPrimType(string name, out PrimType type)
    {
        if (!PrimitiveTypeNames.TryGetKind(name, out var kind))
        {
            type = default;
            return false;
        }

        switch (kind)
        {
            case PrimitiveTypeKind.Object:
                type = PrimType.Object;
                return true;
            case PrimitiveTypeKind.None:
                type = PrimType.Void;
                return true;
            case PrimitiveTypeKind.Bool:
                type = PrimType.Bool;
                return true;
            case PrimitiveTypeKind.U8:
                type = PrimType.Byte;
                return true;
            case PrimitiveTypeKind.U16:
                type = PrimType.UInt16;
                return true;
            case PrimitiveTypeKind.U32:
                type = PrimType.UInt32;
                return true;
            case PrimitiveTypeKind.U64:
                type = PrimType.UInt64;
                return true;
            case PrimitiveTypeKind.I8:
                type = PrimType.SByte;
                return true;
            case PrimitiveTypeKind.I16:
                type = PrimType.Int16;
                return true;
            case PrimitiveTypeKind.I32:
                type = PrimType.Int32;
                return true;
            case PrimitiveTypeKind.I64:
                type = PrimType.Int64;
                return true;
            case PrimitiveTypeKind.F32:
                type = PrimType.Single;
                return true;
            case PrimitiveTypeKind.F64:
                type = PrimType.Double;
                return true;
            case PrimitiveTypeKind.Char:
                type = PrimType.Char;
                return true;
            case PrimitiveTypeKind.String:
                type = PrimType.String;
                return true;
            default:
                type = default;
                return false;
        }
    }

    public static bool TryGetRuntimePrimitiveTypeName(string name, out string typeName)
    {
        if (PrimitiveTypeNames.TryGetKind(name, out var kind) && kind == PrimitiveTypeKind.Decimal
            && PrimitiveTypeNames.TryGetClrType(name, out var clr) && clr.FullName is { } fullName)
        {
            typeName = fullName;
            return true;
        }

        typeName = "";
        return false;
    }

    public static bool TryGetPrimitiveType(string name, ModuleResolver resolver, out TypeDesc? type)
    {
        if (TryGetPrimType(name, out var primitive))
        {
            type = primitive;
            return true;
        }

        if (TryGetRuntimePrimitiveTypeName(name, out var runtimeName))
        {
            type = resolver.FindType(runtimeName);
            return true;
        }

        type = null;
        return false;
    }

    public static TypeDesc? Deduce(AstNode node, ModuleResolver resolver)
    {
        if (node is SimpleTypeName simpleTypeName)
        {
            if (TryGetPrimType(simpleTypeName.Name, out var deduce))
            {
                return deduce;
            }
        }

        if (node is LiteralNode literal)
        {
            return resolver.Import(literal.Value.GetType());
        }

        if (node is UnaryOperatorExpression unary)
        {
            return DeduceUnary(unary, resolver);
        }

        if (node is TypeOfExpression)
        {
            return resolver.SysTypes.Type;
        }

        if (node is DefaultLiteral defaultLiteral)
        {
            // `default` without a type takes the type of the place it is stored in, which is not known here.
            return defaultLiteral.Type is null ? null
                : TryGetPrimType(defaultLiteral.Type.ToString(), out var defaultType) ? defaultType : null;
        }

        node.AddError("Cannot deduce type");
        return null;
    }

    private static TypeDesc? DeduceUnary(UnaryOperatorExpression unary, ModuleResolver resolver)
    {
        var left = Deduce(unary.Operand, resolver);

        if (left.TryGetOperator(unary.Operator, out var opMethod, left))
        {
            return opMethod.ReturnType;
        }

        if (unary.Operator == "&")
        {
            return left.CreatePointer();
        }

        if (unary.Operator == "*")
        {
            return left.ElemType;
        }

        if (unary.Operator == "!")
        {
            return PrimType.Bool;
        }

        if (unary.Operator == "-")
        {
            return left.ElemType;
        }

        return null;
    }
}