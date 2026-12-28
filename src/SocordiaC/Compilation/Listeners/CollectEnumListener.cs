using Cilica.AsmIO;
using MrKWatkins.Ast.Listening;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Literals;
using Socordia.CodeAnalysis.AST.TypeNames;
using System.Reflection;

namespace SocordiaC.Compilation.Listeners;

public class CollectEnumListener : Listener<Driver, AstNode, EnumDeclaration>
{
    protected override void ListenToNode(Driver context, EnumDeclaration node)
    {
        var ns = context.GetNamespaceOf(node);
        var baseType = context.Compilation.Module.Resolver.Import(typeof(Enum));

        // An enum declared inside a class or struct is a nested type of it, as a nested class is.
        var type = node.Parent is ClassDeclaration outer && Mappings.Types.TryGetValue(outer, out var outerType)
            ? outerType.CreateNestedType(node.Name, GetModifiers(node), null!, baseType)
            : context.Compilation.Module.CreateType(ns, node.Name, GetModifiers(node), baseType);
        Mappings.Enums[node] = type;

        // `@Flags` marks the enum as a flags enum for every consumer, as `FlagsAttribute` does in C#.
        if (node.Attributes.Any(attribute => attribute.Name is SimpleTypeName { Name: "Flags" or "FlagsAttribute" }))
        {
            type.GetCustomAttribs(false).Add(new CustomAttrib(
                context.Compilation.Module.Resolver.Import(typeof(FlagsAttribute)).FindMethod(".ctor",
                    new MethodSig(PrimType.Void, [])), []));
        }


        var valueType = Utils.GetTypeFromNode(node.BaseType, type);
        if (!valueType.IsInt())
        {
            node.BaseType.AddError("Enum base type must be an integer or char type");
            return;
        }

        type.CreateField("value__", new TypeSig(valueType),
            FieldAttributes.Public | FieldAttributes.SpecialName | FieldAttributes.RTSpecialName);

        if (!ValidateEnumMembers(node))
        {
            return;
        }

        // .field public static literal valuetype Color R = int32(0)
        // Unspecified values count members from 0. Node indices would include non-member children.
        var memberOrdinal = 0;
        foreach (var child in node.Children)
        {
            if (child is not EnumMemberDeclaration member)
            {
                continue;
            }

            if (member.Value is EmptyNode)
            {
                member.Value.ReplaceWith(new LiteralNode(memberOrdinal));
            }

            memberOrdinal++;

            type.CreateField(member.Name.Name, new TypeSig(type),
                FieldAttributes.Public | FieldAttributes.Literal | FieldAttributes.Static | FieldAttributes.HasDefault,
                Utils.EnumMemberValue(context, member.Value, type));
        }

        Utils.EmitAttributesLater(context, node, type);
    }

    private bool ValidateEnumMembers(EnumDeclaration node)
    {
        var hasSpecifiedValues = false;
        var hasUnspecifiedValues = false;

        foreach (var child in node.Children)
        {
            if (child is EnumMemberDeclaration member)
            {
                if (member.Value is EmptyNode)
                {
                    hasUnspecifiedValues = true;
                }
                else
                {
                    hasSpecifiedValues = true;
                }
            }

            if (hasSpecifiedValues && hasUnspecifiedValues)
            {
                node.AddError("Cannot mix specified and unspecified enum values");
                return false;
            }
        }

        return true;
    }

    private TypeAttributes GetModifiers(Declaration node)
    {
        var attrs = TypeAttributes.Public;

        foreach (var modifier in node.Modifiers)
        {
            attrs |= modifier switch
            {
                Modifier.Static => TypeAttributes.Sealed | TypeAttributes.Abstract,
                Modifier.Internal => TypeAttributes.NotPublic,
                Modifier.Public => TypeAttributes.Public,
                _ => throw new NotImplementedException()
            };
        }

        if (node.Modifiers.Contains(Modifier.Private) || node.Modifiers.Contains(Modifier.Internal))
        {
            attrs &= ~TypeAttributes.Public;
        }

        return attrs | TypeAttributes.Sealed;
    }

    protected override bool ShouldListenToChildren(Driver context, EnumDeclaration node)
    {
        return false;
    }
}