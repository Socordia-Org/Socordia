using Cilica.AsmIO;
using Cilica.IR;
using MrKWatkins.Ast.Listening;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Literals;
using Socordia.CodeAnalysis.AST.Statements;
using SocordiaC.Compilation.Scoping;
using SocordiaC.Compilation.Scoping.Items;
using System.Reflection;

namespace SocordiaC.Compilation.Listeners.Body;

// `let (x, y) = p;` declares one variable per name and calls `Deconstruct` on the instance, which fills them through
// its `out` parameters in declaration order - the counterpart of C#'s `var (x, y) = p;`. The mixin brings the method,
// so a type has to include it.
public class DeconstructionListener : Listener<BodyCompilation, AstNode, DeconstructionStatement>
{
    protected override void ListenToNode(BodyCompilation context, DeconstructionStatement node)
    {
        if (node.Initializer is EmptyNode)
        {
            node.AddError("A destructuring declaration needs an initializer");
            return;
        }

        // A tuple literal gives each name its own element, so the elements are taken in order instead of being
        // deconstructed from one value.
        if (node.Initializer is TupleLiteral tuple)
        {
            DeclareFromTuple(context, node, tuple);
            return;
        }

        var value = Utils.CreateValue(node.Initializer, context);

        if (value is Instruction { Block: null } instruction)
        {
            context.Builder.Emit(instruction);
        }

        var type = value.ResultType is TypeDefOrSpec
            ? value.ResultType
            : Utils.ImportRuntimeType(value.ResultType, context);

        if (type is null)
        {
            node.AddError($"A value of type '{value.ResultType.Name}' cannot be destructured");
            return;
        }

        // A tuple value gives each name its element by position, the same as a tuple literal does: the fields Item1,
        // Item2, ... hold the elements in order.
        if (type is TypeSpec { Definition.Namespace: "System", Definition.Name: var tupleName } tupleSpec
            && tupleName.StartsWith("ValueTuple`", StringComparison.Ordinal))
        {
            DeclareFromTupleValue(context, node, value, tupleSpec);
            return;
        }

        var method = FindDeconstruct(type, node.Names.Count);

        // A type of another assembly gets its Deconstruct from an extension method, which takes the value itself.
        if (method is null && FindExtensionDeconstruct(type, node.Names.Count, node) is { } extension)
        {
            DeconstructWith(context, node, extension, value);
            return;
        }

        // A value without a Deconstruct method hands the same value to every name, as `let (x, y) = 42;` gives both
        // names 42.
        if (method is null)
        {
            CopyToEachName(context, node, value);
            return;
        }

        var instance = InstanceOf(context, node, type, value);

        var targets = DeclareTargets(context, node, method);

        if (targets is null)
        {
            return;
        }

        // A member of an interface has no body, so the call goes through the runtime type; a virtual member of a class
        // has to reach the override. Everything else keeps the direct call.
        var dispatched = type.IsInterface
            || (!type.IsValueType && method.Attribs.HasFlag(MethodAttributes.Virtual));

        var converted = Utils.ConvertArguments(method, targets, 1, context);

        var call = dispatched
            ? context.Builder.CreateCallVirt(method, [instance, .. converted])
            : context.Builder.CreateCall(method, [instance, .. converted]);

        if (call is Instruction { Block: null } emitted)
        {
            context.Builder.Emit(emitted);
        }
    }

    // The method that hands out as many values as the declaration has names. Each of them is an `out` parameter, so
    // the call fills the variables instead of returning a value.
    private static MethodDesc? FindDeconstruct(TypeDesc type, int count) =>
        type.Methods.FirstOrDefault(method => method.Name == "Deconstruct"
            && !method.IsStatic
            && !method.IsConstructor
            && method.ParamSig.Count == count + 1
            && method.ParamSig.Skip(1).All(parameter => parameter.Type is ByrefType));

    // The extension `Deconstruct` for the type, with its type parameters bound from the value. Its first parameter is
    // the value; the rest are the `out` parameters.
    private static MethodDesc? FindExtensionDeconstruct(TypeDesc type, int count, AstNode node) =>
        ExtensionMethods.NamedInScope("Deconstruct", node)
            .Where(method => method.ParamSig.Count == count + 1
                             && method.ParamSig.Skip(1).All(parameter => parameter.Type is ByrefType))
            .Select(method => ExtensionMethods.SpecializeFor(method, type))
            .FirstOrDefault(method => method is not null);

    private static void DeconstructWith(BodyCompilation context, DeconstructionStatement node, MethodDesc method,
        Value value)
    {
        var targets = DeclareTargets(context, node, method);

        if (targets is null)
        {
            return;
        }

        var converted = Utils.ConvertArguments(method, [value, .. targets], 0, context);
        var call = context.Builder.CreateCall(method, converted);

        if (call is Instruction { Block: null } emitted)
        {
            context.Builder.Emit(emitted);
        }
    }

    // A member of a struct takes a pointer to the value. A variable provides it directly; any other value is copied
    // into a local the call can take the pointer of.
    private static Value InstanceOf(BodyCompilation context, DeconstructionStatement node, TypeDesc type, Value value)
    {
        if (!type.IsValueType)
        {
            return value;
        }

        if (node.Initializer is Identifier receiver
            && context.Scope.TryGet<ScopeItem>(receiver.Name, out var item)
            && item is VariableScopeItem variable)
        {
            return variable.Slot;
        }

        var storage = context.Method.Body!.CreateVar(type, Utils.GenerateIdentifier());
        context.Builder.CreateStore(storage, value);

        return storage;
    }

    // Each name gets its own variable holding the value. Only a primitive value is copied this way; a type without a
    // Deconstruct method is still reported, since its names have no value to take.
    private static void CopyToEachName(BodyCompilation context, DeconstructionStatement node, Value value)
    {
        // The value keeps its own type, as a plain declaration does; converting it would make the names unusable with
        // operators.
        var type = value.ResultType;

        if (!IsScalar(type))
        {
            node.AddError(
                $"'{type.Name}' has no Deconstruct with {node.Names.Count} out parameters; include the Deconstruct mixin");
            return;
        }

        foreach (var name in node.Names)
        {
            var item = CapturedBoxes.Declare(context, name.Name, type, value, node.IsMutable);

            if (!context.Scope.Add(item))
            {
                node.AddError($"The name '{name.Name}' is already declared");
                return;
            }
        }
    }

    // Each name takes the element at its position. The element is evaluated once and stored in a variable of its own type.
    // A tuple value gives its names its elements in order. The arity is the number of type arguments of the ValueTuple.
    private static void DeclareFromTupleValue(BodyCompilation context, DeconstructionStatement node, Value value,
        TypeSpec tuple)
    {
        var arity = tuple.GenericParams.Count;

        if (arity != node.Names.Count)
        {
            node.AddError($"A tuple with {arity} elements cannot fill {node.Names.Count} names");
            return;
        }

        var elements = node.Names
            .Select((name, index) => (name, element: Utils.TupleItemOf(value, index, tuple.GenericParams[index], context.Builder)))
            .ToList();

        foreach (var (name, element) in elements)
        {
            var slot = context.Method.Body!.CreateVar(element.ResultType, name.Name);
            if (!context.Scope.Add(new VariableScopeItem
                {
                    Slot = slot, Name = name.Name, IsMutable = node.IsMutable
                }))
            {
                node.AddError($"The name '{name.Name}' is already declared");
                return;
            }

            context.Builder.CreateStore(slot, element);
        }
    }

    private static void DeclareFromTuple(BodyCompilation context, DeconstructionStatement node, TupleLiteral tuple)
    {
        var elements = tuple.Elements.ToList();

        if (elements.Count != node.Names.Count)
        {
            node.AddError($"A tuple with {elements.Count} elements cannot fill {node.Names.Count} names");
            return;
        }

        foreach (var (name, element) in node.Names.Zip(elements))
        {
            var value = Utils.CreateValue(element, context);

            if (value is Instruction { Block: null } instruction)
            {
                context.Builder.Emit(instruction);
            }

            var item = CapturedBoxes.Declare(context, name.Name, value.ResultType, value, node.IsMutable);

            if (!context.Scope.Add(item))
            {
                node.AddError($"The name '{name.Name}' is already declared");
                return;
            }
        }
    }

    // The numeric kinds, which are the scalars a value can be copied from.
    private static bool IsScalar(TypeDesc type) => type.Kind is TypeKind.SByte or TypeKind.Byte or TypeKind.Int16
        or TypeKind.UInt16 or TypeKind.Int32 or TypeKind.UInt32 or TypeKind.Int64 or TypeKind.UInt64
        or TypeKind.Single or TypeKind.Double;

    // One variable per name, of the type the matching `out` parameter hands out. The call fills them, so no value is
    // stored here. Null when a name is already declared.
    private static Value[]? DeclareTargets(BodyCompilation context, DeconstructionStatement node, MethodDesc method)
    {
        List<Value> targets = [];

        foreach (var (name, parameter) in node.Names.Zip(method.ParamSig.Skip(1)))
        {
            var type = ((ByrefType)parameter.Type).ElemType;
            var slot = context.Method.Body!.CreateVar(type, name.Name);

            if (!context.Scope.Add(new VariableScopeItem { Slot = slot, Name = name.Name, IsMutable = node.IsMutable }))
            {
                node.AddError($"The name '{name.Name}' is already declared");
                return null;
            }

            // The address of the variable is what an `out` parameter takes; a load gives it, and has to be attached to
            // the block the way a plain call attaches the loads of its arguments.
            var load = context.Builder.CreateLoad(slot);

            if (load is Instruction { Block: null } instruction)
            {
                context.Builder.Emit(instruction);
            }

            targets.Add(load);
        }

        return [.. targets];
    }

    protected override bool ShouldListenToChildren(BodyCompilation context, DeconstructionStatement node) => false;
}
