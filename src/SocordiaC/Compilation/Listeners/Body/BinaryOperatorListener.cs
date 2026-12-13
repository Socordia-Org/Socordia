using Cilica.AsmIO;
using Cilica.IR;
using MrKWatkins.Ast.Listening;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Expressions;
using SocordiaC.Compilation.Scoping;
using SocordiaC.Compilation.Scoping.Items;

namespace SocordiaC.Compilation.Listeners.Body;

public class BinaryOperatorListener : Listener<BodyCompilation, AstNode, BinaryOperatorExpression>
{
    protected override void ListenToNode(BodyCompilation context, BinaryOperatorExpression node)
    {
        if (node.Operator is "=")
        {
            EmitAssignment(context, node);
            return;
        }

        // `instance.Member(...)` or `Type::Member(...)` used as a statement: compiling the value emits the call.
        if (node.Operator is "." or "::" && node.Right is CallExpression)
        {
            Utils.CreateValue(node, context);
        }
    }

    private void EmitAssignment(BodyCompilation context, BinaryOperatorExpression node)
    {
        if (node.Left is IndexExpression index)
        {
            Utils.EmitArrayElementStore(index, Utils.CreateValue(node.Right, context), context);
            return;
        }

        // `instance.Field = value` stores into the field of that instance.
        if (node.Left is BinaryOperatorExpression { Operator: "." } member)
        {
            EmitMemberStore(context, member, Utils.CreateValue(node.Right, context));
            return;
        }

        var lvalue = context.Scope.GetFromNode(node.Left);
        var rvalue = Utils.CreateValue(node.Right, context);

        if (lvalue is FieldScopeItem field)
        {
            context.Builder.CreateFieldStore(field.Field,
                field.IsStatic ? null! : context.Method.Body!.Args[0], rvalue);
            return;
        }

        if (lvalue is VariableScopeItem { IsMutable: false } si)
        {
            node.Left.AddError("Variable '" + si.Name + "' is not mutable");
            return;
        }

        if (lvalue is VariableScopeItem vsi)
        {
            //Todo: add System.Runtime.CompilerServices.IsConst as modreq if it's available in Cilica
            context.Builder.CreateStore(vsi.Slot, rvalue);
        }

        if (lvalue is ParameterScopeItem psi)
        {
            context.Builder.CreateStore(psi.Arg, rvalue);
        }
    }

    // Resolves the field on the type of the instance on the left and stores the value into it.
    private static void EmitMemberStore(BodyCompilation context, BinaryOperatorExpression member, Value value)
    {
        if (member.Right is not Identifier name)
        {
            member.AddError("Expected a field name after '.'");
            return;
        }

        var instance = Utils.CreateValue(member.Left, context);

        if (instance.ResultType is not TypeDef type)
        {
            member.AddError($"'{member.Left}' has no field '{name}'");
            return;
        }

        var field = type.FindField(name.Name);

        if (field is null)
        {
            member.AddError($"Type '{type.Name}' has no field '{name.Name}'");
            return;
        }

        context.Builder.CreateFieldStore(field, instance, value);
    }

    protected override bool ShouldListenToChildren(BodyCompilation context, BinaryOperatorExpression node)
    {
        return false;
    }
}