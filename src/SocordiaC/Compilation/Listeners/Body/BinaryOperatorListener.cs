using Cilica.AsmIO;
using Cilica.IR;
using MrKWatkins.Ast.Listening;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.Macros;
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

        // `name += value` on a variable or parameter whose type declares a compound operator calls that overload and
        // stores the result back. Any other target is rewritten by the lowerer and never reaches this point.
        if (IsCompoundOperator(node.Operator) && node.Left is Identifier)
        {
            if (LocalCompoundOverloadOf(context, node) is { } local)
            {
                EmitLocalCompound(context, node, local);
                return;
            }

            // Without an overload the target is read and written, as `name = name op value`, the form the lowerer
            // used to produce for every target.
            EmitAssignment(context, new BinaryOperatorExpression("=", AstCloner.Clone(node.Left),
                new BinaryOperatorExpression(node.Operator.Replace("=", ""), AstCloner.Clone(node.Left),
                    AstCloner.Clone(node.Right))), node.Left);
            return;
        }

        // `instance.Member op= value` is left unrewritten by the lowerer. An event is subscribed through its accessors;
        // any other member is read, combined with the value and stored back, as `instance.Member = instance.Member op value`.
        // `Type::Event += handler` subscribes to a static event, through its static accessor, which takes no instance.
        if (IsCompoundOperator(node.Operator) && node.Left is BinaryOperatorExpression { Operator: "::" } staticMember)
        {
            if (StaticEventOf(context, staticMember) is { } staticEvent)
            {
                var accessor = node.Operator == "+=" ? staticEvent.Adder : staticEvent.Remover;
                var handler = Utils.CreateValue(node.Right, context, expected: staticEvent.Type);
                context.Builder.CreateCall(accessor, Utils.ConvertTo(handler, staticEvent.Type, context));
                return;
            }

            // A static field or property is read, combined with the value and stored back.
            var combined = new BinaryOperatorExpression(node.Operator.Replace("=", ""),
                AstCloner.Clone(staticMember), AstCloner.Clone(node.Right));
            EmitAssignment(context, new BinaryOperatorExpression("=", AstCloner.Clone(staticMember), combined),
                staticMember);
            return;
        }

        if (IsCompoundOperator(node.Operator) && node.Left is BinaryOperatorExpression { Operator: "." } member)
        {
            if (EventOf(context, member) is { } evt)
            {
                EmitEventSubscription(context, member, evt, node.Operator == "+=" ? "add_" : "remove_", node.Right);
                return;
            }

            // A compound-assignment overload of the member's type takes precedence over the operator it shortens.
            if (CompoundOverloadOf(context, member, node.Operator) is { } overload)
            {
                EmitCompoundOverload(context, member, overload, node.Right);
                return;
            }

            var combined = new BinaryOperatorExpression(node.Operator.Replace("=", ""),
                AstCloner.Clone(member), AstCloner.Clone(node.Right));
            EmitMemberStore(context, member, combined);
            return;
        }

        // `instance.Member(...)` or `Type::Member(...)` used as a statement: compiling the value emits the call.
        if (node.Operator is "." or "::" && node.Right is CallExpression)
        {
            Utils.CreateValue(node, context);
        }
    }

    // `errorNode` is the node in the tree that a diagnostic is attached to when `node` is a synthesized rewrite.
    private void EmitAssignment(BodyCompilation context, BinaryOperatorExpression node, AstNode? errorNode = null)
    {
        errorNode ??= node.Left;
        // `_ = value;` evaluates the value for its effects and drops the result. No variable is stored, so the value
        // is not reported as unused.
        if (node.Left is Identifier { Name: "_" })
        {
            Utils.CreateValue(node.Right, context);
            return;
        }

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

        if (node.Left is BinaryOperatorExpression { Operator: "::" } staticMember)
        {
            EmitStaticMemberStore(context, staticMember, node.Right);
            return;
        }

        // A bare property name of `self` is stored through its setter, because a property has no field to write.
        if (node.Left is Identifier bare && !context.Scope.TryGet<ScopeItem>(bare.Name, out _))
        {
            if (context.CanUseSelf
                && context.ContainingType is { } selfType
                && Utils.InstanceMethods(selfType).FirstOrDefault(m =>
                    m.Name == "set_" + bare.Name && m.ParamSig.Count == 2 && !m.IsStatic) is { } setter)
            {
                if (!Mutability.EnsureSelfReceiver(context, node.Left))
                {
                    return;
                }

                var value = Utils.CreateValue(node.Right, context, expected: setter.ParamSig[1].Type);
                context.Builder.CreateCall(setter, context.SelfValue,
                    Utils.ConvertTo(value, setter.ParamSig[1].Type, context));
                return;
            }

            if (context.ContainingType is { } containing
                && Utils.FindStaticSetter(containing, bare.Name, node) is { } staticSetter)
            {
                var value = Utils.CreateValue(node.Right, context, expected: staticSetter.ParamSig[0].Type);
                context.Builder.CreateCall(staticSetter,
                    Utils.ConvertTo(value, staticSetter.ParamSig[0].Type, context));
                return;
            }
        }

        var lvalue = context.Scope.GetFromNode(node.Left) as ScopeItem;
        var rvalue = Utils.CreateValue(node.Right, context, expected: lvalue?.Type);

        if (lvalue is FieldScopeItem field)
        {
            if (!Mutability.EnsureFieldWritable(field.Field, field.Field.DeclaringType, null, context, node.Left))
            {
                return;
            }

            var fieldValue = Utils.ConvertTo(rvalue, field.Field.Type, context);
            TagChecks.Validate(fieldValue, field.Tags, field.Field.Type, node.Right, context,
                isParameter: false, field.Name, null);

            context.Builder.CreateFieldStore(field.Field,
                field.IsStatic ? null! : context.SelfValue,
                fieldValue);
            return;
        }

        if (lvalue is VariableScopeItem { IsMutable: false } si)
        {
            errorNode.AddError("Variable '" + si.Name + "' is not mutable");
            return;
        }

        if (lvalue is VariableScopeItem vsi)
        {
            //Todo: add System.Runtime.CompilerServices.IsConst as modreq if it's available in Cilica
            var variableValue = Utils.ConvertTo(rvalue, vsi.Type, context);
            TagChecks.Validate(variableValue, vsi.Tags, vsi.Type, node.Right, context,
                isParameter: false, vsi.Name, null);

            StoreVariable(context, vsi, variableValue);
        }

        if (lvalue is ParameterScopeItem psi)
        {
            if (!psi.IsMutable && !psi.IsOut)
            {
                errorNode.AddError("Parameter '" + psi.Name + "' is not mutable");
                return;
            }

            var parameterValue = Utils.ConvertTo(rvalue, psi.Arg.ResultType, context);
            TagChecks.Validate(parameterValue, psi.Tags, psi.Arg.ResultType, node.Right, context,
                isParameter: false, psi.Name, null);

            context.Builder.CreateStore(psi.Arg, parameterValue);
        }
    }

    // The event the member names on the type of its instance, or null when the member is not an event.
    private static EventDef? EventOf(BodyCompilation context, BinaryOperatorExpression member)
    {
        if (member.Right is not Identifier name)
        {
            return null;
        }

        var type = Utils.CreateValue(member.Left, context).ResultType;
        if (type is ByrefType byRef)
        {
            type = byRef.ElemType;
        }

        return type is TypeDef typeDef
            ? typeDef.Events.FirstOrDefault(evt => evt.Name == name.Name)
            : null;
    }

    // The static event a `Type::Member` access names, or null when the left side is not a type or has no such event.
    private static EventDef? StaticEventOf(BodyCompilation context, BinaryOperatorExpression member)
    {
        if (member.Right is not Identifier name || Utils.ResolveTypeName(member.Left, context) is not TypeDef typeDef)
        {
            return null;
        }

        return typeDef.Events.FirstOrDefault(evt => evt.Name == name.Name && evt.Adder.IsStatic);
    }

    // Resolves a static field or property on the type on the left of `::` and stores the value into it.
    private static void EmitStaticMemberStore(BodyCompilation context, BinaryOperatorExpression member, AstNode valueNode)
    {
        if (member.Right is not Identifier name)
        {
            member.AddError("Expected a member name after '::'");
            return;
        }

        if (Utils.ResolveTypeName(member.Left, context) is not TypeDefOrSpec type)
        {
            if (!member.Left.Errors.Any())
            {
                member.Left.AddError($"'{member.Left}' is not a type");
            }

            return;
        }

        if (type.Fields.FirstOrDefault(field => field.IsStatic && field.Name == name.Name) is { } staticField)
        {
            if (!Mutability.EnsureFieldWritable(staticField, type, null, context, member))
            {
                return;
            }

            var fieldValue = Utils.CreateValue(valueNode, context, expected: staticField.Type);
            context.Builder.CreateFieldStore(staticField, null!, Utils.ConvertTo(fieldValue, staticField.Type, context));
            return;
        }

        if (Utils.FindStaticSetter(type, name.Name, member) is { } setter)
        {
            var value = Utils.CreateValue(valueNode, context, expected: setter.ParamSig[0].Type);
            context.Builder.CreateCall(setter, Utils.ConvertTo(value, setter.ParamSig[0].Type, context));
            return;
        }

        member.AddError($"Type '{type.Name}' has no static field or property '{name.Name}'");
    }

    // The operators that may have a compound overload: the ones the lowerer would otherwise shorten.
    private static bool IsCompoundOperator(string op) => op is "+=" or "-=" or "*=" or "/=";

    // The CIL name of the compound overload for an operator, such as op_MultiplyAssignment for `*=`.
    private static string CompoundCilName(string op) => op switch
    {
        "+=" => "op_AdditionAssignment",
        "-=" => "op_SubtractionAssignment",
        "*=" => "op_MultiplyAssignment",
        _ => "op_DivisionAssignment"
    };

    // The compound-assignment operator of the member's type for `+=` or `-=`, or null when the type declares none.
    private static MethodDef? CompoundOverloadOf(BodyCompilation context, BinaryOperatorExpression member, string op)
    {
        var cilName = CompoundCilName(op);

        // The overload belongs to the type of the member, which is the type the operator is declared on.
        if (member.Right is not Identifier name)
        {
            return null;
        }

        var owner = Utils.CreateValue(member.Left, context).ResultType;
        if (owner is ByrefType byRef)
        {
            owner = byRef.ElemType;
        }

        if (owner is not TypeDefOrSpec ownerType)
        {
            return null;
        }

        var field = Utils.FindFieldInHierarchy(ownerType, name.Name);
        if (field?.Type is not TypeDef memberType)
        {
            return null;
        }

        return memberType.Methods.FirstOrDefault(method => method.Name == cilName && method.IsStatic);
    }

    // The compound-assignment operator of the type of a variable or parameter for `+=` or `-=`, or null when there is none.
    private static MethodDef? LocalCompoundOverloadOf(BodyCompilation context, BinaryOperatorExpression node)
    {
        var cilName = CompoundCilName(node.Operator);

        if (node.Left is not Identifier identifier || !context.Scope.TryGet<ScopeItem>(identifier.Name, out var item))
        {
            return null;
        }

        var type = item switch
        {
            VariableScopeItem variable => variable.Type,
            ParameterScopeItem parameter => parameter.Type,
            _ => null
        };

        return type is TypeDef typeDef
            ? typeDef.Methods.FirstOrDefault(method => method.Name == cilName && method.IsStatic)
            : null;
    }

    // Writes a value into a local variable. A boxed variable stores into the field of its box, the way every reader sees it.
    private static void StoreVariable(BodyCompilation context, VariableScopeItem variable, Value value)
    {
        if (variable.BoxField is { } boxed)
        {
            context.Builder.CreateFieldStore(boxed, context.Builder.CreateLoad(variable.Slot), value);
            return;
        }

        context.Builder.CreateStore(variable.Slot, value);
    }

    // Calls the overload with the variable's value and the operand, and stores the result back into the variable. A
    // variable that is not mutable cannot take the result, as for a plain assignment.
    private static void EmitLocalCompound(BodyCompilation context, BinaryOperatorExpression node, MethodDef overload)
    {
        var item = context.Scope.GetFromNode(node.Left);
        var current = Utils.CreateValue(node.Left, context);
        var value = Utils.CreateValue(node.Right, context, expected: overload.ParamSig[1].Type);
        var result = context.Builder.CreateCall(overload,
            [Utils.ConvertTo(current, overload.ParamSig[0].Type, context),
             Utils.ConvertTo(value, overload.ParamSig[1].Type, context)]);

        if (item is VariableScopeItem { IsMutable: false } immutable)
        {
            node.Left.AddError("Variable '" + immutable.Name + "' is not mutable");
            return;
        }

        if (item is VariableScopeItem variable)
        {
            StoreVariable(context, variable, Utils.ConvertTo(result, variable.Type, context));
            return;
        }

        if (item is ParameterScopeItem parameter)
        {
            if (!parameter.IsOut && !parameter.IsMutable)
            {
                node.Left.AddError("Parameter '" + parameter.Name + "' is not mutable");
                return;
            }

            context.Builder.CreateStore(parameter.Arg, Utils.ConvertTo(result, parameter.Arg.ResultType, context));
        }
    }

    // Calls the compound operator with the member and the value, and stores its result back into the member, since
    // the operator returns the new value of the target.
    private static void EmitCompoundOverload(BodyCompilation context, BinaryOperatorExpression member, MethodDef overload,
        AstNode valueNode)
    {
        var instance = Utils.CreateValue(member.Left, context);

        if (member.Right is not Identifier name || instance.ResultType is not TypeDefOrSpec type)
        {
            member.AddError("Compound assignment needs a named member");
            return;
        }

        // A member of a value type is reached through a pointer to the value, as the member reads do.
        if (type.IsValueType && instance.ResultType is not ByrefType)
        {
            instance = Utils.ReceiverStorage(instance, member.Left, context);
        }

        var field = Utils.FindFieldInHierarchy(type, name.Name);
        if (field is not null)
        {
            if (!Mutability.EnsureFieldWritable(field, type, member.Left, context, member))
            {
                return;
            }

            // The current value is read from the field itself, so the operator gets the value and not a pointer to it.
            var current = context.Builder.CreateFieldLoad(field, instance);
            var value = Utils.CreateValue(valueNode, context, expected: overload.ParamSig[1].Type);
            var result = context.Builder.CreateCall(overload, current, value);

            // The result goes through a local first, so the store takes a value of the field's own type.
            var resultLocal = context.Method.Body!.CreateVar(field.Type, Utils.GenerateIdentifier());
            context.Builder.CreateStore(resultLocal, Utils.ConvertTo(result, field.Type, context));
            context.Builder.CreateFieldStore(field, instance, context.Builder.CreateLoad(resultLocal));
            return;
        }

        // A property has no field to read, so its current value comes from the getter, and the result goes to the setter.
        var getter = Utils.InstanceMethods(type).FirstOrDefault(m =>
            m.Name == "get_" + name.Name && m.ParamSig.Count == 1 && !m.IsStatic);
        var setter = Utils.InstanceMethods(type).FirstOrDefault(m =>
            m.Name == "set_" + name.Name && m.ParamSig.Count == 2 && !m.IsStatic);

        if (getter is not null && setter is not null)
        {
            if (!Mutability.EnsureMutatingReceiver(member.Left, type, setter, context, member)
                || !Mutability.EnsureMutatingReceiver(member.Left, type, getter, context, member))
            {
                return;
            }

            var current = CallAccessor(context, getter, instance);
            var value = Utils.CreateValue(valueNode, context, expected: overload.ParamSig[1].Type);
            var result = context.Builder.CreateCall(overload,
                [Utils.ConvertTo(current, overload.ParamSig[0].Type, context),
                 Utils.ConvertTo(value, overload.ParamSig[1].Type, context)]);

            CallAccessor(context, setter, instance, Utils.ConvertTo(result, setter.ParamSig[1].Type, context));
            return;
        }

        member.AddError($"Type '{type.Name}' has no field or property '{name.Name}'");
    }

    // The accessors of an interface property are abstract, so they can only be dispatched virtually.
    private static Value CallAccessor(BodyCompilation context, MethodDesc accessor, params Value[] arguments) =>
        accessor.DeclaringType.IsInterface || accessor.Attribs.HasFlag(System.Reflection.MethodAttributes.Virtual)
            ? context.Builder.CreateCallVirt(accessor, arguments)
            : context.Builder.CreateCall(accessor, arguments);

    // Calls the event's accessor, `add_X` or `remove_X`, with the instance and the handler.
    private static void EmitEventSubscription(BodyCompilation context, BinaryOperatorExpression member, EventDef evt,
        string prefix, AstNode handlerNode)
    {
        var instance = Utils.CreateValue(member.Left, context);
        var accessor = prefix == "add_" ? evt.Adder : evt.Remover;
        var handler = Utils.CreateValue(handlerNode, context, expected: evt.Type);

        // A handler that does not resolve to a value was already reported, so no call is emitted for it.
        if (handlerNode.HasErrors)
        {
            return;
        }

        if (!Mutability.EnsureMutatingReceiver(member.Left, instance.ResultType, null, context, member))
        {
            return;
        }

        context.Builder.CreateCall(accessor, instance, Utils.ConvertTo(handler, evt.Type, context));
    }

    // Resolves the field on the type of the instance on the left and stores the value into it.
    private static void EmitMemberStore(BodyCompilation context, BinaryOperatorExpression member, AstNode valueNode)
    {
        // `instance.Member[i] = value`: the index belongs to the member's value, so its element or indexer is written.
        if (member.Right is IndexExpression element)
        {
            Utils.EmitMemberElementStore(member, element, valueNode, context);
            return;
        }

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
            instance = context.SelfValue;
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
            var receiver = member.Left is SuperExpression ? null : member.Left;
            if (!Mutability.EnsureFieldWritable(field, type, receiver, context, member))
            {
                return;
            }

            var value = Utils.CreateValue(valueNode, context, expected: field.Type);
            context.Builder.CreateFieldStore(field, instance, Utils.ConvertTo(value, field.Type, context));
            return;
        }

        // A property is written through its setter, which takes the receiver and the value.
        var setter = Utils.InstanceMethods(type).FirstOrDefault(m =>
            m.Name == "set_" + name.Name && m.ParamSig.Count == 2 && !m.IsStatic);

        if (setter is not null)
        {
            if (!Mutability.EnsureMutatingReceiver(member.Left, type, setter, context, member))
            {
                return;
            }

            var value = Utils.CreateValue(valueNode, context, expected: setter.ParamSig[1].Type);
            CallAccessor(context, setter, instance, Utils.ConvertTo(value, setter.ParamSig[1].Type, context));
            return;
        }

        // A property that an `implement` block added to a type of another assembly or to an enum is written through its
        // extension setter, which takes the receiver and the value as a static method.
        var extensionSetter = ExtensionMethods.NamedInScope("set_" + name.Name, member)
            .Where(method => method.ParamSig.Count == 2)
            .Select(method => ExtensionMethods.SpecializeFor(method, type))
            .FirstOrDefault(method => method is not null);

        if (extensionSetter is not null)
        {
            var value = Utils.CreateValue(valueNode, context, expected: extensionSetter.ParamSig[1].Type);
            context.Builder.CreateCall(extensionSetter, instance, Utils.ConvertTo(value, extensionSetter.ParamSig[1].Type, context));
            return;
        }

        member.AddError($"Type '{type.Name}' has no field or property '{name.Name}'");
    }

    protected override bool ShouldListenToChildren(BodyCompilation context, BinaryOperatorExpression node)
    {
        return false;
    }
}