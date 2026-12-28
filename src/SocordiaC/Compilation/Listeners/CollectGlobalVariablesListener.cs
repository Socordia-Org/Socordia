using Cilica.AsmIO;
using Cilica.IR;
using MrKWatkins.Ast.Listening;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Literals;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.AST.TypeNames;
using System.Reflection;

namespace SocordiaC.Compilation.Listeners;

public class CollectGlobalVariablesListener : Listener<Driver, AstNode, VariableStatement>
{
    protected override void ListenToNode(Driver context, VariableStatement node)
    {
        // A variable inside a type body is a field of that type, which the type listeners create.
        if (node.Parent is not RootBlock)
        {
            return;
        }

        var type = context.GetGlobalsType(context.GetNamespaceOf(node));
        var varType = Utils.GetTypeFromNode(node.Type, type);
        var attributes = FieldAttributes.Public | FieldAttributes.Static | FieldAttributes.HasDefault;
        if (!node.IsMutable)
        {
            attributes |= FieldAttributes.InitOnly;
        }

        var field = type.CreateField(node.Name, varType, attributes);

        if (!node.IsMutable && node.Initializer is not EmptyNode)
        {
            context.ConstantInitializers[(context.GetNamespaceOf(node), node.Name)] = node.Initializer;
        }

        // Initialized immutable static fields only get their value from the type initializer (.cctor),
        // so the value is recorded here and stored there once all globals are known.
        if (node.Initializer is LiteralNode literal && Utils.TryCreateLiteral(literal.Value, out var value))
        {
            context.GlobalInitializers.Add((field, value!));
        }
        else if (node.Initializer is not EmptyNode)
        {
            context.GlobalInitializerNodes.Add((field, node));
        }
    }

    protected override bool ShouldListenToChildren(Driver context, VariableStatement node)
    {
        return false;
    }
}
