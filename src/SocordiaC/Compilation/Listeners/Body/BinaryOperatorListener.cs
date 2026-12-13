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
                field.IsStatic ? null! : context.Method.Body!.Args[0],
                Utils.ConvertTo(rvalue, field.Field.Type, context));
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
            context.Builder.CreateStore(vsi.Slot, Utils.ConvertTo(rvalue, vsi.Slot.Type, context));
        }

        if (lvalue is ParameterScopeItem psi)
        {
            context.Builder.CreateStore(psi.Arg, Utils.ConvertTo(rvalue, psi.Arg.ResultType, context));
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

        // A member of a value type is written through a pointer to the value; the value itself is only a copy. Only a
        // variable or a parameter has storage such a pointer can refer to.
        if (type.IsValueType)
        {
            if (Utils.StorageOf(member.Left, context) is not { } storage)
            {
                member.AddError($"Cannot write to a member of '{type.Name}' here; store the value in a variable first");
                return;
            }

            instance = storage;
        }

        // A missing field is the normal case here: the member may be a property, so no exception is wanted.
        var field = type.FindField(name.Name, false);

        if (field is not null)
        {
            context.Builder.CreateFieldStore(field, instance, Utils.ConvertTo(value, field.Type, context));
            return;
        }

        // A property is written through its setter, which takes the receiver and the value.
        var setter = type.Methods.FirstOrDefault(m => m.Name == "set_" + name.Name && m.ParamSig.Count == 2);

        if (setter is not null)
        {
            context.Builder.CreateCall(setter, instance, Utils.ConvertTo(value, setter.ParamSig[1].Type, context));
            return;
        }

        member.AddError($"Type '{type.Name}' has no field or property '{name.Name}'");
    }

    protected override bool ShouldListenToChildren(BodyCompilation context, BinaryOperatorExpression node)
    {
        return false;
    }
}