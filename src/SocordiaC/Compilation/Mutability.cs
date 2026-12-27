using Cilica.AsmIO;
using Cilica.IR;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.Compilation;
using SocordiaC.Compilation.Listeners.Body;
using SocordiaC.Compilation.Scoping;
using SocordiaC.Compilation.Scoping.Items;
using System.Reflection;

namespace SocordiaC.Compilation;

// Everything is immutable by default: `mut` marks the places that may be written or used as a mutable receiver.
// This maps the declared rules to the places the body compiler emits stores and calls.
public static class Mutability
{
    public static bool IsMutatingMember(BodyCompilation context)
    {
        if (context.Method.IsConstructor)
        {
            return true;
        }

        var node = context.MemberNode
            ?? (Mappings.FunctionNodes.TryGetValue(context.Method, out var mapped) ? mapped : null);
        return node is not null && IsMutatingNode(node);
    }

    private static bool IsMutatingNode(FunctionDefinition node)
    {
        if (node.HasModifier(Modifier.Mutable))
        {
            return true;
        }

        return IsSetter(node);
    }

    public static bool IsSetter(FunctionDefinition node) =>
        (node.Parent is PropertyDeclaration property && ReferenceEquals(property.Setter, node))
        || (node.Parent is IndexerDeclaration indexer && ReferenceEquals(indexer.Setter, node));

    public static TypeDesc UnwrapType(TypeDesc type) =>
        type is ByrefType byRef ? UnwrapType(byRef.ElemType) : type;

    public static TypeDef? DefinitionOf(TypeDesc type)
    {
        type = UnwrapType(type);
        return type is TypeSpec spec ? spec.Definition : type as TypeDef;
    }

    public static bool IsReadOnlyStruct(TypeDesc type) =>
        DefinitionOf(type) is { IsValueType: true } definition && definition.HasIsReadOnlyAttribute();

    public static bool IsMutatingMethod(MethodDesc method, TypeDesc receiverType)
    {
        var type = UnwrapType(receiverType);

        if (!TagRules.IsValueType(type) || IsReadOnlyStruct(type))
        {
            return false;
        }

        var definition = method switch
        {
            MethodDef def => def,
            MethodSpec spec => spec.Definition,
            _ => null
        };

        if (definition is not null)
        {
            if (Mappings.FunctionNodes.TryGetValue(definition, out var node))
            {
                return IsMutatingNode(node);
            }

            return !definition.HasIsReadOnlyAttribute();
        }

        return true;
    }

    // Whether an expression names storage that may be mutated: a mutable variable, parameter or field, a mutable
    // receiver of `self`, or a reference (a class instance is reachable through any binding).
    public static bool IsMutableStorage(AstNode node, BodyCompilation context)
    {
        switch (node)
        {
            case SelfExpression or SuperExpression:
                return !TagRules.IsValueType(TypeOfNode(node, context)) || IsMutatingMember(context);

            case Identifier id:
                if (!TagRules.IsValueType(TypeOfNode(node, context)))
                {
                    return true;
                }

                if (context.Scope.TryGet<ScopeItem>(id.Name, out var item))
                {
                    return item switch
                    {
                        VariableScopeItem variable => variable.IsMutable,
                        ParameterScopeItem parameter => parameter.IsMutable || parameter.IsOut,
                        FieldScopeItem field => field.IsMutable && (field.IsStatic
                            || !TagRules.IsValueType(context.ContainingType)
                            || IsMutatingMember(context)),
                        _ => false
                    };
                }

                // A bare property name of `self` is stored through its setter on `self`.
                return IsMutatingMember(context);

            case BinaryOperatorExpression { Operator: ".", Right: Identifier member } access:
                return !TagRules.IsValueType(TypeOfNode(access, context))
                    || IsMutableMemberStorage(access, member, context);

            case BinaryOperatorExpression
            {
                Operator: ".", Right: IndexExpression { Array: Identifier indexedMember }
            } access:
                // Computing the type of this node would compile the indexer access again, which re-enters this check.
                return IsMutableMemberStorage(access, indexedMember, context);

            case IndexExpression index:
                var array = TypeOfNode(index.Array, context);
                if (array is ArrayType or MDArrayType)
                {
                    return true;
                }

                return IsMutableStorage(index.Array, context);

            default:
                return false;
        }
    }

    private static bool IsMutableMemberStorage(BinaryOperatorExpression access, Identifier member,
        BodyCompilation context)
    {
        var owner = TypeOfNode(access.Left, context);
        if (owner is not TypeDefOrSpec declared)
        {
            return false;
        }

        var field = Utils.FindFieldInHierarchy(declared, member.Name);
        return field is not null
            && !field.Attribs.HasFlag(FieldAttributes.InitOnly)
            && IsMutableStorage(access.Left, context);
    }

    private static TypeDesc TypeOfNode(AstNode node, BodyCompilation context)
    {
        switch (node)
        {
            case SelfExpression:
                return context.CanUseSelf ? UnwrapType(context.SelfValue.ResultType) : PrimType.Void;
            case SuperExpression:
                return Utils.BaseTypeForSuper(node, context, reportError: false) is { } baseType
                    ? UnwrapType(baseType)
                    : PrimType.Void;
            case Identifier id when context.Scope.TryGet<ScopeItem>(id.Name, out var item):
                return UnwrapType(item.Type);
            default:
                return UnwrapType(Utils.TypeOf(node, context));
        }
    }

    public static bool EnsureSelfReceiver(BodyCompilation context, AstNode errorNode)
    {
        if (!TagRules.IsValueType(context.ContainingType) || IsMutatingMember(context))
        {
            return true;
        }

        errorNode.AddError(
            $"Cannot mutate 'self' in a non-mutating member of '{context.ContainingType.Name}'; mark the member 'mut'");
        return false;
    }

    public static bool EnsureSelfMethod(MethodDesc method, BodyCompilation context, AstNode errorNode)
    {
        if (!TagRules.IsValueType(context.ContainingType)
            || !IsMutatingMethod(method, context.ContainingType)
            || IsMutatingMember(context))
        {
            return true;
        }

        errorNode.AddError(
            $"Cannot mutate 'self' in a non-mutating member of '{context.ContainingType.Name}'; mark the member 'mut'");
        return false;
    }

    // A mutating member of a value type may only be called on mutable storage; on a temporary or an immutable
    // binding it would modify a copy or something that is not supposed to change.
    public static bool EnsureMutatingReceiver(AstNode receiver, TypeDesc receiverType, MethodDesc? method,
        BodyCompilation context, AstNode errorNode)
    {
        var type = UnwrapType(receiverType);

        if (!TagRules.IsValueType(type))
        {
            return true;
        }

        if (method is not null && !IsMutatingMethod(method, type))
        {
            return true;
        }

        if (IsMutableStorage(receiver, context))
        {
            return true;
        }

        errorNode.AddError(ReceiverError(receiver, type, context));
        return false;
    }

    // A field without `let mut` is read-only after construction; a mutable field of a value type still needs a
    // mutable receiver. During construction the constructor may set the fields of its own type.
    public static bool EnsureFieldWritable(FieldDesc field, TypeDesc ownerType, AstNode? receiver,
        BodyCompilation context, AstNode errorNode)
    {
        var mutable = !field.Attribs.HasFlag(FieldAttributes.InitOnly);

        if (!mutable)
        {
            if (context.Method.IsConstructor && IsOwnField(field, context)
                && (receiver is null || receiver is SelfExpression))
            {
                return true;
            }

            errorNode.AddError($"Field '{field.Name}' is not mutable");
            return false;
        }

        if (field.IsStatic || !TagRules.IsValueType(ownerType))
        {
            return true;
        }

        if (receiver is null)
        {
            if (IsMutatingMember(context))
            {
                return true;
            }

            errorNode.AddError($"Cannot modify a field of 'self' in a non-mutating member; mark the member 'mut'");
            return false;
        }

        if (IsMutableStorage(receiver, context))
        {
            return true;
        }

        errorNode.AddError(ReceiverError(receiver, UnwrapType(ownerType), context));
        return false;
    }

    private static bool IsOwnField(FieldDesc field, BodyCompilation context) =>
        DefinitionOf(context.ContainingType) is { } current && ReferenceEquals(DefinitionOf(field.DeclaringType), current);

    private static string ReceiverError(AstNode receiver, TypeDesc type, BodyCompilation context)
    {
        if (receiver is SelfExpression)
        {
            return $"Cannot mutate 'self' in a non-mutating member of '{type.Name}'; mark the member 'mut'";
        }

        if (receiver is Identifier id)
        {
            if (context.Scope.TryGet<ScopeItem>(id.Name, out var item) && item is FieldScopeItem
                && TagRules.IsValueType(context.ContainingType) && !IsMutatingMember(context))
            {
                return $"Cannot modify a field of 'self' in a non-mutating member; mark the member 'mut'";
            }

            return $"Cannot mutate '{id.Name}'; it is not mutable";
        }

        return $"Cannot mutate an immutable value of '{type.Name}'; store it in a mutable variable first";
    }
}
