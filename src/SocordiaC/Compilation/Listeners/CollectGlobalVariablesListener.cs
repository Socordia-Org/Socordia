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
        var field = type.CreateField(node.Name, varType, FieldAttributes.Public | FieldAttributes.Static | FieldAttributes.InitOnly | FieldAttributes.HasDefault);

        // Initialized static readonly fields only get their value from the type initializer (.cctor),
        // so the value is recorded here and stored there once all globals are known.
        if (node.Initializer is LiteralNode literal)
        {
            var value = Utils.CreateLiteral(literal.Value);
            TagChecks.CheckConstantForTags(value, TagChecks.TagsOf(node.Type, varType, type), varType, node.Type,
                type);
            context.GlobalInitializers.Add((field, value));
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
