using Cilica.AsmIO;
using MrKWatkins.Ast.Listening;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Literals;
using System.Reflection;

namespace SocordiaC.Compilation.Listeners;

// `bitfield Flags { Read = 1, Write = 2 }` is an enum of integer flags: the members are literal constants of the type,
// and the type is marked [Flags] so it composes with `|` like an enum does in C#.
public class CollectBitFieldListener : Listener<Driver, AstNode, BitFieldDeclaration>
{
    protected override void ListenToNode(Driver context, BitFieldDeclaration node)
    {
        var ns = context.GetNamespaceOf(node);
        var baseType = context.Compilation.Module.Resolver.Import(typeof(Enum));
        var type = context.Compilation.Module.CreateType(ns, node.Name, TypeAttributes.Public | TypeAttributes.Sealed,
            baseType);

        Mappings.BitFields.Add(type);

        type.GetCustomAttribs(false).Add(new CustomAttrib(
            context.Compilation.Module.Resolver.Import(typeof(FlagsAttribute)).FindMethod(".ctor",
                new MethodSig(PrimType.Void, [])), []));

        // The underlying integer is i32, the same as an enum without a base type.
        type.CreateField("value__", new TypeSig(PrimType.Int32),
            FieldAttributes.Public | FieldAttributes.SpecialName | FieldAttributes.RTSpecialName);

        foreach (var member in node.Members.OfType<BitFieldMemberDeclaration>())
        {
            if (member.Value is not LiteralNode literal)
            {
                member.AddError("Bitfield values must be literals");
                continue;
            }

            type.CreateField(member.Name, new TypeSig(type),
                FieldAttributes.Public | FieldAttributes.Literal | FieldAttributes.Static | FieldAttributes.HasDefault,
                Utils.EnumMemberValue(context, literal, type));
        }
    }

    protected override bool ShouldListenToChildren(Driver context, BitFieldDeclaration node)
    {
        return false;
    }
}
