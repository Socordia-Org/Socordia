using MrKWatkins.Ast.Listening;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using System.Reflection;

namespace SocordiaC.Compilation.Listeners;

public class CollectInterfacesListener : Listener<Driver, AstNode, InterfaceDeclaration>
{
    protected override void ListenToNode(Driver context, InterfaceDeclaration node)
    {
        var ns = context.GetNamespaceOf(node);
        // An interface has no base type and no `BeforeFieldInit`: both make the emitted type unloadable, so the
        // flags of a class are reduced to the ones an interface may carry.
        var type = context.Compilation.Module.CreateType(ns, node.Name,
            Utils.GetTypeModifiers(node) & ~TypeAttributes.BeforeFieldInit
            | TypeAttributes.Interface | TypeAttributes.Abstract);

        // An interface must not name a base type. Creating a type fills in Object, so the base type is cleared.
        type.SetBaseType(null!);

        Utils.EmitAnnotations(node, type);
    }
}