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

        if (node.Left is SelfExpression)
        {
            node.Left.AddError("'self' cannot be assigned");
            return;
        }

        // `instance.Field = value` stores into the field of that instance.
        if (node.Left is BinaryOperatorExpression { Operator: "." } member)
        {
            EmitMemberStore(context, member, node.Right);
            return;
        }

        var lvalue = context.Scope.GetFromNode(node.Left) as ScopeItem;
        var rvalue = Utils.CreateValue(node.Right, context, expected: lvalue?.Type);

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
    private static void EmitMemberStore(BodyCompilation context, BinaryOperatorExpression member, AstNode valueNode)
    {
        if (member.Right is not Identifier name)
        {
            member.AddError("Expected a field name after '.'");
            return;
        }

        TypeDefOrSpec type;
        Value instance;

        if (member.Left is SuperExpression)
        {
            var baseType = Utils.BaseTypeForSuper(member.Left, context);
            if (baseType is null)
            {
                return;
            }

            type = baseType;
            instance = context.Method.Body!.Args[0];
        }
        else
        {
            instance = Utils.CreateValue(member.Left, context);

            if (instance.ResultType is ByrefType byRef)
            {
                if (byRef.ElemType is not TypeDefOrSpec byRefType)
                {
                    member.AddError($"'{member.Left}' has no field '{name}'");
                    return;
                }

                // A byref receiver already is the pointer to the value, so the store reaches the original.
                type = byRefType;
            }
            else
            {
                if (instance.ResultType is not TypeDefOrSpec instanceType)
                {
                    member.AddError($"'{member.Left}' has no field '{name}'");
                    return;
                }

                type = instanceType;

                // A member of a value type is written through a pointer to the value; the value itself is only a copy.
                // Only a variable or a parameter has storage such a pointer can refer to.
                if (type.IsValueType)
                {
                    if (Utils.StorageOf(member.Left, context) is not { } storage)
                    {
                        member.AddError(
                            $"Cannot write to a member of '{type.Name}' here; store the value in a variable first");
                        return;
                    }

                    instance = storage;
                }
            }
        }

        // A missing field is the normal case here: the member may be a property, so no exception is wanted.
        var field = Utils.FindFieldInHierarchy(type, name.Name);

        if (field is not null)
        {
            var value = Utils.CreateValue(valueNode, context, expected: field.Type);
            context.Builder.CreateFieldStore(field, instance, Utils.ConvertTo(value, field.Type, context));
            return;
        }

        // A property is written through its setter, which takes the receiver and the value.
        var setter = Utils.InstanceMethods(type).FirstOrDefault(m =>
            m.Name == "set_" + name.Name && m.ParamSig.Count == 2 && !m.IsStatic);

        if (setter is not null)
        {
            var value = Utils.CreateValue(valueNode, context, expected: setter.ParamSig[1].Type);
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