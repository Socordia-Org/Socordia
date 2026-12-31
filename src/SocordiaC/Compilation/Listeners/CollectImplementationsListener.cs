using Cilica.AsmIO;
using Cilica.CodeGen.Cil;
using Cilica.IR;
using Cilica.IR.Utils;
using MrKWatkins.Ast.Listening;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Literals;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.AST.TypeNames;
using Socordia.CodeAnalysis.Macros;
using Socordia.CodeAnalysis.Operators;
using Socordia.Compilation;
using Socordia.Semantics.Binding;
using System.Collections.Immutable;
using MethodBody = Cilica.IR.MethodBody;

namespace SocordiaC.Compilation.Listeners;

// Compiles the functions of an `implement <Target> { ... }` block onto the target type, so an indexer declared
// there becomes a method of that type.
public class CollectImplementationsListener : Listener<Driver, AstNode, ImplementationDeclaration>
{
    // The integer types in the order a range `a..b` runs over, from `a` to `b` inclusive.
    private static readonly string[] IntegerOrder = ["i8", "i16", "i32", "i64", "u8", "u16", "u32", "u64"];

    // Resolves the items of a `with` clause to the type names they stand for, in written order. A range expands to the
    // integer types between its ends.
    private static List<string> ExpandWithTypes(ImplementationDeclaration node)
    {
        var names = new List<string>();

        foreach (var item in node.WithTypes)
        {
            if (item is RangeTypeName range)
            {
                var startName = ((SimpleTypeName)range.Start).Name;
                var endName = ((SimpleTypeName)range.End).Name;
                var start = Array.IndexOf(IntegerOrder, startName);
                var end = Array.IndexOf(IntegerOrder, endName);

                if (start < 0 || end < 0)
                {
                    var unknown = start < 0 ? startName : endName;
                    node.AddError($"'{unknown}' is not an integer type in the range.");
                    continue;
                }

                if (end < start)
                {
                    node.AddError($"Range end '{endName}' comes before '{startName}' in the integer order.");
                    continue;
                }

                names.AddRange(IntegerOrder[start..(end + 1)]);
            }
            else if (item is SimpleTypeName simple)
            {
                names.Add(simple.Name);
            }
        }

        return names;
    }

    protected override void ListenToNode(Driver context, ImplementationDeclaration node)
    {
        // `implement Target with <items> { ... }` is compiled once per type of the items, each copy with `SELF` set to
        // that type. The copies share the target, so each one adds its members to it.
        if (node.WithTypes.Count > 0)
        {
            // The members are the original ones, not clones: each copy registers its own method for the same function
            // node with its own `SELF` type. The original node keeps its parent and scope.
            // Properties and events are not copied yet; a copy would declare them twice.
            foreach (var unsupported in node.Members.Where(member => member is PropertyDeclaration or EventDeclaration))
            {
                unsupported.AddError("Properties and events are not supported in 'implement ... with' yet");
            }

            foreach (var typeName in ExpandWithTypes(node))
            {
                var selfType = Utils.TryGetTypeFromNode(new SimpleTypeName(typeName), context.Compilation.Module,
                    context.GetNamespaceOf(node), node);

                if (selfType is null)
                {
                    node.AddError($"Type '{typeName}' not found");
                    continue;
                }

                var previous = Mappings.CurrentSelf;
                Mappings.CurrentSelf = selfType;
                try
                {
                    EmitBlock(context, node, node.Members.ToList());
                }
                finally
                {
                    Mappings.CurrentSelf = previous;
                }
            }
            return;
        }

        EmitBlock(context, node, node.Members.ToList());
    }

    // A method compiled from a function. Inside a copy of a `with` block it is one of the copies of that function, with
    // the type of the copy recorded for `SELF`; otherwise it is the single method of the function.
    private static void RegisterFunction(FunctionDefinition function, MethodDef method)
    {
        if (Mappings.CurrentSelf is not { } selfType)
        {
            Mappings.Functions.Add(function, method);
            return;
        }

        if (!Mappings.FunctionCopies.TryGetValue(function, out var copies))
        {
            copies = [];
            Mappings.FunctionCopies[function] = copies;
        }

        copies.Add(method);
        Mappings.SelfTypes[method] = selfType;
    }

    // Emits one block whose members are given explicitly. The target is resolved from the original node, which keeps its
    // place in the document.
    private static void EmitBlock(Driver context, ImplementationDeclaration node, List<AstNode> members)
    {
        // A primitive such as `i32` is not a type definition, so its extension methods get a holder named after it.
        if (node.Target is SimpleTypeName primitiveName && TypeDeducer.TryGetPrimType(primitiveName.Name, out var primitive))
        {
            EmitPrimitiveExtensions(context, node, primitive, primitiveName.Name);
            return;
        }

        // A written type argument list names the arity, so `ValueTuple<T1, T2>` does not find `ValueTuple<T>` first.
        int? arity = node.Target is GenericTypeName written ? written.GenericArguments.Count : null;
        var target = Utils.FindGenericTypeDefinitions(context.Compilation.Module, node.Target, node.Target, arity)
            .FirstOrDefault();

        if (target is null)
        {
            target = Utils.TryGetTypeFromNode(node.Target, context.Compilation.Module,
                context.GetNamespaceOf(node), node.Target) as TypeDef;
        }

        if (target is null)
        {
            node.Target.AddError($"Type '{node.Target}' not found");
            return;
        }

        // A type of another assembly cannot get members, so the members become extension methods of this one. An enum
        // cannot have methods in the runtime either, so it is handled the same way, also when it is declared here.
        if (!ReferenceEquals(target.Module, context.Compilation.Module) || target.IsEnum)
        {
            EmitExtensions(context, node, target, members);
            return;
        }

        EmitMembers(context, target, members, context.Compilation);
    }

    // `implement Foreign { func Name(...) }` declares static methods in a holder class of this assembly. The target is
    // the first parameter, so a call `value.Name(...)` reaches them as in C#. A name in the written type arguments that
    // is not a type (`T1` in `ValueTuple<T1, T2>`) becomes a type parameter of the method.
    private static void EmitExtensions(Driver context, ImplementationDeclaration node, TypeDef target,
        List<AstNode> members)
    {
        var targetArguments = node.Target is GenericTypeName generic ? generic.GenericArguments : [];

        if (targetArguments.Count != target.GenericParams.Length)
        {
            node.Target.AddError($"'{target.Name}' takes {target.GenericParams.Length} type argument(s)");
            return;
        }

        if (!MixinKindsFit(node, target))
            return;

        var holder = ExtensionHolder(context, node, target);

        // The names are looked up from the holder: the target has type parameters of its own with the same names.
        var introduced = new List<string>();

        foreach (var argument in targetArguments)
        {
            CollectTypeParameterNames(argument, holder, node, introduced);
        }

        EmitExtensionFunctions(context, node, holder, target, targetArguments, introduced, members);
    }

    // A mixin applied to a type of another assembly must name the kind of that type in its `for` clause. A union is a
    // struct marked with `UnionAttribute`, so it is told apart by that attribute.
    private static bool MixinKindsFit(ImplementationDeclaration node, TypeDef target)
    {
        var kind = target.IsInterface ? "interface"
            : target.IsEnum ? "enum"
            : target.GetCustomAttribs().Any(a => a.Type.Name == "UnionAttribute") ? "union"
            : target.IsValueType ? "struct"
            : "class";

        foreach (var targetKinds in node.MixinTargets)
        {
            if (targetKinds.Kinds.Count == 0 || targetKinds.Kinds.Contains(kind))
                continue;

            node.Target.AddError($"Mixin '{targetKinds.MixinName}' cannot be used on {kind} '{target.Name}', "
                                 + $"it fits {string.Join(" and ", targetKinds.Kinds)}.");
            return false;
        }

        return true;
    }

    // `implement i32 { func Name(...) }`: a primitive has no type definition and no type arguments, so its functions go
    // into a holder named after the primitive, `i32Extensions`, in the namespace of the document.
    private static void EmitPrimitiveExtensions(Driver context, ImplementationDeclaration node, PrimType primitive,
        string written)
    {
        var holder = PrimitiveHolder(context, node, written);

        EmitExtensionFunctions(context, node, holder, primitive, [], [], node.Members.ToList());
    }

    private static TypeDef PrimitiveHolder(Driver context, ImplementationDeclaration node, string written)
    {
        var module = context.Compilation.Module;
        var ns = context.GetNamespaceOf(node);
        var name = written + "Extensions";

        var existing = module.TypeDefs.FirstOrDefault(type => type.Namespace == ns && type.Name == name);
        if (existing is not null)
        {
            return existing;
        }

        var holder = module.CreateType(ns, name,
            System.Reflection.TypeAttributes.Public | System.Reflection.TypeAttributes.Abstract
            | System.Reflection.TypeAttributes.Sealed);
        holder.AddExtensionAttribute(context.Compilation);

        return holder;
    }

    // The functions of an `implement` block on a foreign type or a primitive, each as a static method of the holder.
    // `receiver` is the type the first parameter takes; `introduced` are the names that are type parameters of the methods.
    private static void EmitExtensionFunctions(Driver context, ImplementationDeclaration node, TypeDef holder,
        TypeDesc receiver, IReadOnlyList<TypeName> targetArguments, List<string> introduced, List<AstNode> members)
    {
        foreach (var member in members)
        {
            // A property of a foreign type is a pair of extension methods named like the accessors of a real property, so
            // `value.Name` finds the getter and `value.Name = x` the setter.
            if (member is PropertyDeclaration property)
            {
                EmitExtensionProperty(context, holder, receiver, targetArguments, introduced, property);
                continue;
            }

            if (member is not FunctionDefinition function)
            {
                member.AddError("Only functions and properties can be added to a type of another assembly");
                continue;
            }

            Utils.RejectVariance(function, function.Signature.TypeParameterVariances);
            var names = introduced.Concat(function.Signature.TypeParameters).ToList();
            var generics = Utils.CreateGenericParameters(names, function.Signature.GenericConstraints,
                isMethodParam: true);

            // An operator is static and takes its operands as parameters, so it has no receiver of its own.
            var isOperator = function.HasModifier(Modifier.Operator);
            var isStaticMember = !isOperator && function.HasModifier(Modifier.Static);
            var name = function.Signature.Name.Name;
            string? cilName = null;
            var parameters = new List<ParamDef>();

            if (isOperator)
            {
                OperatorNames.TryGetCilName(name, out cilName);
            }
            else if (!isStaticMember)
            {
                var selfType = receiver is TypeDef definition
                    ? SelfTypeOf(definition, targetArguments, generics, holder, node)
                    : receiver;
                parameters.Add(new ParamDef(new TypeSig(selfType), "self"));
            }

            foreach (var param in function.Signature.Parameters)
            {
                var paramType = Utils.GetTypeFromNode(param.Type, holder, param.Type, generics);
                System.Reflection.ParameterAttributes attributes = 0;

                if (param.IsOut)
                {
                    paramType = paramType.CreateByref();
                    attributes |= System.Reflection.ParameterAttributes.Out;
                }

                if (param.DefaultValue != null)
                {
                    attributes |= System.Reflection.ParameterAttributes.HasDefault
                                  | System.Reflection.ParameterAttributes.Optional;
                }

                var paramDef = new ParamDef(new TypeSig(paramType), param.Name, attributes)
                {
                    DefaultValue = Utils.GetLiteralValue(param.DefaultValue)
                };

                if (param.IsParams)
                {
                    paramDef.AddParamArrayAttribute(context.Compilation);
                }

                if (param.Type is TupleTypeName { ElementNames.Count: > 0 } tupleType)
                {
                    paramDef.AddTupleElementNamesAttribute(tupleType.ElementNames, context.Compilation);
                }

                parameters.Add(paramDef);
            }

            var returnType = Utils.GetTypeFromNode(function.Signature.ReturnType, holder,
                function.Signature.ReturnType, generics);
            var methodAttributes = AccessOf(function) | System.Reflection.MethodAttributes.Static
                                                      | System.Reflection.MethodAttributes.HideBySig;

            // Only a name from the table is a real operator; the runtime finds it by its CIL name.
            if (cilName is not null)
            {
                name = cilName;
                methodAttributes |= System.Reflection.MethodAttributes.SpecialName;
            }

            var method = holder.CreateMethod(name, returnType, [.. parameters], methodAttributes,
                generics.Length == 0 ? null! : generics);

            if (!isOperator && !isStaticMember)
            {
                method.AddExtensionAttribute(context.Compilation);
            }

            method.Body = new MethodBody(method);

            RegisterFunction(function, method);

            if (isOperator)
            {
                ExtensionMethods.RegisterOperator(method);
            }
            else if (isStaticMember)
            {
                ExtensionMethods.RegisterStatic(receiver, method);
            }
            else
            {
                ExtensionMethods.Register(method);
            }

            Utils.EmitAttributes(context, function, method);

            if (generics.Length > 0)
            {
                Utils.ApplyMethodGenericConstraints(function, holder, method.GenericParams);
            }
        }
    }

    private static void EmitExtensionProperty(Driver context, TypeDef holder, TypeDesc receiver,
        IReadOnlyList<TypeName> targetArguments, List<string> introduced, PropertyDeclaration property)
    {
        if (property.Type is null || (property.Getter?.Body is null && property.Setter?.Body is null))
        {
            property.AddError($"The property '{property.Name}' needs accessors with a body: "
                              + "a type of another assembly has no field to store a value in");
            return;
        }

        var generics = Utils.CreateGenericParameters(introduced, [], isMethodParam: true);
        var selfType = receiver is TypeDef definition
            ? SelfTypeOf(definition, targetArguments, generics, holder, property)
            : receiver;
        var propertyType = Utils.GetTypeFromNode(property.Type, holder, property.Type, generics);
        var isStaticMember = property.HasModifier(Modifier.Static);

        foreach (var (accessor, isGetter) in new[] { (property.Getter, true), (property.Setter, false) })
        {
            if (accessor is null)
                continue;

            var parameters = new List<ParamDef>();

            if (!isStaticMember)
                parameters.Add(new ParamDef(new TypeSig(selfType), "self"));

            if (!isGetter)
                parameters.Add(new ParamDef(new TypeSig(propertyType), "value"));

            var method = holder.CreateMethod((isGetter ? "get_" : "set_") + property.Name,
                isGetter ? propertyType : PrimType.Void, [.. parameters],
                System.Reflection.MethodAttributes.Public | System.Reflection.MethodAttributes.Static
                | System.Reflection.MethodAttributes.HideBySig,
                generics.Length == 0 ? null! : generics);
            if (!isStaticMember)
                method.AddExtensionAttribute(context.Compilation);
            method.Body = new MethodBody(method);

            Mappings.Functions.Add(accessor, method);
            if (isStaticMember)
                ExtensionMethods.RegisterStatic(receiver, method);
            else
                ExtensionMethods.Register(method);
        }
    }

    // The static class that holds the extension methods for one target, one per document namespace.
    private static TypeDef ExtensionHolder(Driver context, ImplementationDeclaration node, TypeDef target)
    {
        var module = context.Compilation.Module;
        var ns = context.GetNamespaceOf(node);
        var arity = target.GenericParams.Length;
        var name = TypeNameSyntax.StripArity(target.Name) + (arity == 0 ? "" : arity.ToString()) + "Extensions";

        var existing = module.TypeDefs.FirstOrDefault(type => type.Namespace == ns && type.Name == name);
        if (existing is not null)
        {
            return existing;
        }

        var holder = module.CreateType(ns, name,
            System.Reflection.TypeAttributes.Public | System.Reflection.TypeAttributes.Abstract
            | System.Reflection.TypeAttributes.Sealed);
        holder.AddExtensionAttribute(context.Compilation);

        return holder;
    }

    // The names in a written type argument that are not a type. They are looked up through nested arguments too, so
    // `T8` of `ValueTuple<T8>` in `ValueTuple<T1, ValueTuple<T8>>` becomes a type parameter as well.
    private static void CollectTypeParameterNames(TypeName argument, TypeDef holder, AstNode node, List<string> names)
    {
        if (argument is GenericTypeName generic)
        {
            foreach (var inner in generic.GenericArguments)
            {
                CollectTypeParameterNames(inner, holder, node, names);
            }

            return;
        }

        if (argument is SimpleTypeName simple && Utils.TryGetTypeFromNode(argument, holder, node) is null
            && !names.Contains(simple.Name))
        {
            names.Add(simple.Name);
        }
    }

    // The receiver type: the target, specialized with the written type arguments. A written name that is a type
    // parameter of the method stands for that parameter.
    private static TypeDesc SelfTypeOf(TypeDef target, IReadOnlyList<TypeName> arguments,
        IReadOnlyList<GenericParamType> generics, TypeDef holder, AstNode node)
    {
        if (arguments.Count == 0)
        {
            return target;
        }

        var resolved = ImmutableArray.CreateBuilder<TypeDesc>(arguments.Count);

        foreach (var argument in arguments)
        {
            var parameter = argument is SimpleTypeName { } simple and not GenericTypeName
                ? generics.FirstOrDefault(candidate => candidate.Name == simple.Name)
                : null;

            resolved.Add(parameter ?? Utils.GetTypeFromNode(argument, holder, node, generics)!);
        }

        return target.GetSpec(resolved.ToImmutable());
    }

    // Declares the members written in an `implement` block or directly in a class/struct body on the target type.
    internal static void EmitMembers(Driver driver, TypeDef target, IEnumerable<AstNode> members,
        Cilica.Compilation compilation)
    {
        foreach (var member in members)
        {
            if (member is FunctionDefinition function)
            {
                CreateMethod(driver, target, function, function.Signature.Name.Name, compilation);
            }
            else if (member is IndexerDeclaration indexer)
            {
                // Accessors are already named get_Item and set_Item and carry their index parameters.
                if (indexer.Getter is not null)
                {
                    CreateMethod(driver, target, indexer.Getter, "get_Item", compilation);
                }

                if (indexer.Setter is not null)
                {
                    // The setter takes the element as a trailing `value` parameter, typed like the getter's result.
                    var elementType = indexer.Getter is not null
                        ? Utils.GetTypeFromNode(indexer.Getter.Signature.ReturnType, target)
                        : Utils.GetTypeFromNode(indexer.Setter.Signature.ReturnType, target);
                    CreateSetter(target, indexer.Setter, indexer.Getter, elementType);
                }
            }
            else if (member is EventDeclaration eventDeclaration)
            {
                CreateEvent(target, eventDeclaration, compilation);
            }
            else if (member is PropertyDeclaration property)
            {
                // A property is read and written through its accessors, which are named get_X and set_X.
                var propertyType = Utils.GetTypeFromNode(property.Type!, target);

                var getter = property.Getter is null
                    ? null
                    : CreateAccessor(target, property, property.Getter, "get_" + property.Name, propertyType,
                        isGetter: true, compilation);
                var setter = property.Setter is null
                    ? null
                    : CreateAccessor(target, property, property.Setter, "set_" + property.Name, propertyType,
                        isGetter: false, compilation);

                // Reflection finds a property by its own metadata entry, not by the names of its accessors.
                var signature = new MethodSig(new TypeSig(propertyType), [],
                    !property.HasModifier(Modifier.Static), 0);
                var created = target.CreateProperty(property.Name, signature, getter!, setter!, [], null!,
                    System.Reflection.PropertyAttributes.None);
                Utils.EmitAttributesLater(driver, property, created);
            }
        }
    }

    // A property accessor carries no parameters of its own: the getter takes the receiver and returns the value, the
    // setter takes the receiver and the value. Both are special names, as the runtime expects for an accessor.
    //
    // An accessor without a body (`get;` or `set;`) owns a field the property stores its value in. The field is
    // created on the type and the accessor gets a body that reads or writes it, so an auto-property is compiled like
    // a property written out by hand.
    private static MethodDef CreateAccessor(TypeDef target, PropertyDeclaration property, FunctionDefinition function,
        string name, TypeDesc propertyType, bool isGetter, Cilica.Compilation compilation)
    {
        // A static property is shared by the type, so its accessors and backing field are static and take no receiver.
        var isStatic = property.HasModifier(Modifier.Static);
        var parameters = new List<ParamDef>();

        if (!isStatic)
        {
            parameters.Add(new ParamDef(ReceiverOf(target), "self"));
        }

        if (!isGetter)
        {
            parameters.Add(new ParamDef(new TypeSig(propertyType), "value"));
        }

        var attributes = System.Reflection.MethodAttributes.Public
                         | System.Reflection.MethodAttributes.HideBySig
                         | System.Reflection.MethodAttributes.SpecialName;

        if (isStatic)
        {
            attributes |= System.Reflection.MethodAttributes.Static;
        }

        var method = target.CreateMethod(name, isGetter ? propertyType : PrimType.Void, [.. parameters], attributes);
        method.Body = new MethodBody(method);

        if (function.Body is null)
        {
            var field = BackingFieldOf(target, property.Name, propertyType,
                initOnly: isGetter && property.Setter is null, isStatic: isStatic);
            var access = new Identifier(field.Name);

            function.Children.Add(new Block([isGetter
                ? new ReturnStatement(access)
                : new BinaryOperatorExpression("=", access, new Identifier("value"))]));
        }

        if (isGetter && !isStatic && target.IsValueType && !target.HasIsReadOnlyAttribute()
            && !function.HasModifier(Modifier.Mutable))
        {
            method.AddIsReadOnlyAttribute(compilation);
        }

        Mappings.Functions.Add(function, method);

        return method;
    }

    // A field-backed event: a private field holds the delegate, `add_X` combines a handler into it and `remove_X`
    // removes one. Both accessors are special names and the event points at them, so C# sees a real event.
    private static void CreateEvent(TypeDef target, EventDeclaration declaration, Cilica.Compilation compilation)
    {
        var handlerType = Utils.GetTypeFromNode(declaration.HandlerType, target);

        // An event is subscribed to with delegates, so its type must be one. A delegate has an Invoke method.
        if (handlerType is not TypeDefOrSpec || handlerType.FindMethod("Invoke") is null)
        {
            declaration.AddError($"Event '{declaration.Name}' must have a delegate type, not '{handlerType.Name}'");
            return;
        }
        // A static event is shared by the type, so its field and accessors are static and take no receiver.
        var isStatic = declaration.HasModifier(Modifier.Static);
        var attributes = System.Reflection.MethodAttributes.Public
                         | System.Reflection.MethodAttributes.HideBySig
                         | System.Reflection.MethodAttributes.SpecialName;
        var fieldAttributes = System.Reflection.FieldAttributes.Private;

        if (isStatic)
        {
            attributes |= System.Reflection.MethodAttributes.Static;
            fieldAttributes |= System.Reflection.FieldAttributes.Static;
        }

        var field = target.CreateField("<" + declaration.Name + ">k__BackingField", new TypeSig(handlerType),
            fieldAttributes);

        // The accessors take the value, and the receiver first unless the event is static.
        var handler = new ParamDef(new TypeSig(handlerType), "value");
        List<ParamDef> accessorParameters = isStatic
            ? [handler]
            : [new ParamDef(ReceiverOf(target), "self"), handler];

        var adder = target.CreateMethod("add_" + declaration.Name, PrimType.Void, [.. accessorParameters], attributes);
        adder.Body = new MethodBody(adder);
        WriteHandlerAccessor(adder, field, handlerType, "Combine", compilation, isStatic);

        var remover = target.CreateMethod("remove_" + declaration.Name, PrimType.Void, [.. accessorParameters], attributes);
        remover.Body = new MethodBody(remover);
        WriteHandlerAccessor(remover, field, handlerType, "Remove", compilation, isStatic);

        target.Events.Add(new EventDef(target, declaration.Name, handlerType, adder, remover, null!, [],
            System.Reflection.EventAttributes.None));

        if (declaration.HasModifier(Modifier.Private))
        {
            Mappings.PrivateMembers.Add(adder);
            Mappings.PrivateMembers.Add(remover);
        }
    }

    // The body of an accessor calls `EventHandlers.Add` or `Remove` with the address of the field and the handler. The
    // helper updates the field under a lock, so concurrent subscriptions keep every update.
    private static void WriteHandlerAccessor(MethodDef accessor, FieldDef field, TypeDesc handlerType, string operation,
        Cilica.Compilation compilation, bool isStatic)
    {
        var helpers = compilation.Module.Resolver.Import(typeof(Socordia.Core.CompilerService.EventHandlers));
        var delegateType = compilation.Module.Resolver.SysTypes.Delegate;
        var helper = helpers.FindMethod(operation == "Combine" ? "Add" : "Remove",
            new MethodSig(new TypeSig(delegateType), [new TypeSig(delegateType.CreateByref()), new TypeSig(delegateType)]));
        var irBuilder = new IRBuilder(accessor.Body!.CreateBlock());

        // A static accessor has no receiver, so the handler is the first argument, and the field has no instance.
        var receiver = isStatic ? null! : accessor.Body.Args[0];
        var handler = isStatic ? accessor.Body.Args[0] : accessor.Body.Args[1];

        var address = irBuilder.CreateFieldAddr(field, receiver, false);
        irBuilder.CreateCall(helper, [address, handler]);
        irBuilder.Emit(new ReturnInst());

        accessor.ILBody = ILGenerator.GenerateCode(accessor.Body);
    }

    // The field behind an auto-property, named the way the runtime names one, so it cannot clash with a field the
    // type declares. It is private, because the property is how the value is read and written.
    private static FieldDef BackingFieldOf(TypeDef target, string propertyName, TypeDesc propertyType,
        bool initOnly = false, bool isStatic = false)
    {
        var name = "<" + propertyName + ">k__BackingField";
        var attributes = System.Reflection.FieldAttributes.Private
                         | (initOnly ? System.Reflection.FieldAttributes.InitOnly : 0)
                         | (isStatic ? System.Reflection.FieldAttributes.Static : 0);

        return target.Fields.FirstOrDefault(field => field.Name == name)
               ?? target.CreateField(name, new TypeSig(propertyType), attributes);
    }

    // A setter returns void and takes the index parameters followed by `value`.
    private static void CreateSetter(TypeDef target, FunctionDefinition function, FunctionDefinition? indexSource, TypeDesc elementType)
    {
        var parameters = new List<ParamDef> { new(ReceiverOf(target), "self") };

        // The index parameters live on the getter when there is one; the setter's own signature is empty then.
        var indexParams = (indexSource ?? function).Signature.Parameters;
        foreach (var param in indexParams)
        {
            parameters.Add(new ParamDef(new TypeSig(Utils.GetTypeFromNode(param.Type, target)), param.Name));
        }

        parameters.Add(new ParamDef(new TypeSig(elementType), "value"));
        var method = target.CreateMethod("set_Item", PrimType.Void, [.. parameters], System.Reflection.MethodAttributes.Public);
        method.Body = new MethodBody(method);

        Mappings.Functions.Add(function, method);
    }

    // Declares one member on the target. Its receiver is the first parameter, as the unit members do. An operator is
    // static and takes its operands as parameters; a constructor, destructor and finalizer get their runtime shape.
    private static void CreateMethod(Driver driver, TypeDef target, FunctionDefinition function, string name,
        Cilica.Compilation compilation)
    {
        var isOperator = function.HasModifier(Modifier.Operator);
        var isStatic = function.HasModifier(Modifier.Static);
        string? cilName = null;

        if (isOperator)
        {
            OperatorNames.TryGetCilName(name, out cilName);
        }

        Utils.RejectVariance(function, function.Signature.TypeParameterVariances);
        var genericParams = Utils.CreateGenericParameters(function.Signature.TypeParameters,
            function.Signature.GenericConstraints, isMethodParam: true);
        var parameters = new List<ParamDef>();

        // A static member has no receiver, so its declared parameters are the whole signature.
        if (!isOperator && !isStatic)
        {
            parameters.Add(new ParamDef(ReceiverOf(target), "self"));
        }

        foreach (var param in function.Signature.Parameters)
        {
            var paramType = Utils.GetTypeFromNode(param.Type, target, param.Type, genericParams);
            System.Reflection.ParameterAttributes paramAttribs = 0;

            // An `out` parameter hands an address to the caller, like the one of a free function.
            if (param.IsOut)
            {
                paramType = paramType.CreateByref();
                paramAttribs |= System.Reflection.ParameterAttributes.Out;
            }

            // A default makes the parameter optional, as for a free function: the flags and the value go into the metadata,
            // so a call that leaves it out is found.
            if (param.DefaultValue != null)
            {
                paramAttribs |= System.Reflection.ParameterAttributes.HasDefault | System.Reflection.ParameterAttributes.Optional;
            }

            var paramDef = new ParamDef(new TypeSig(paramType), param.Name, paramAttribs)
            {
                DefaultValue = Utils.GetLiteralValue(param.DefaultValue)
            };

            if (param.IsParams)
            {
                paramDef.AddParamArrayAttribute(compilation);
            }

            if (param.Type is TupleTypeName { ElementNames.Count: > 0 } tupleType)
            {
                paramDef.AddTupleElementNamesAttribute(tupleType.ElementNames, compilation);
            }

            // The marker is what a call reads to fill the omitted argument; see CollectFunctionsListener.
            if (param.Attributes.FirstOrDefault(attribute => attribute.Is("CallerArgumentExpression"))
                is { Children.Count: > 0 } callerAttribute && callerAttribute.Children[0] is LiteralNode { Value: string argumentName })
            {
                paramDef.AddCallerArgumentExpressionAttribute(argumentName, compilation);
            }

            parameters.Add(paramDef);
        }

        var returnType = Utils.GetTypeFromNode(function.Signature.ReturnType, target,
            function.Signature.ReturnType, genericParams);
        if (isStatic && function.HasModifier(Modifier.Abstract))
        {
            function.AddError("A static abstract member can only be declared in an interface");
        }

        var isAbstract = !isStatic && !isOperator && function.HasModifier(Modifier.Abstract);
        var attributes = AccessOf(function);

        if (isStatic)
        {
            attributes |= System.Reflection.MethodAttributes.Static
                          | System.Reflection.MethodAttributes.HideBySig;
        }

        if (isOperator)
        {
            name = cilName ?? name;
            attributes |= System.Reflection.MethodAttributes.Static;

            // Only a name from the table is a real operator; an unknown name stays an ordinary static method.
            if (cilName is not null)
                attributes |= System.Reflection.MethodAttributes.SpecialName;
        }

        if (function is ConstructorDefinition)
        {
            name = ".ctor";
            attributes = AccessOf(function) | System.Reflection.MethodAttributes.HideBySig
                         | System.Reflection.MethodAttributes.SpecialName
                         | System.Reflection.MethodAttributes.RTSpecialName;
        }
        else if (function is FinalizerDefinition)
        {
            // The collector calls this one, so it overrides the runtime's Finalize instead of being a method of its own.
            name = "Finalize";
            attributes = System.Reflection.MethodAttributes.Family | System.Reflection.MethodAttributes.Virtual
                         | System.Reflection.MethodAttributes.HideBySig;
        }
        else if (function is DestructorDefinition)
        {
            // A real destructor is called by generated scope cleanup, not by source code. The name is not a valid
            // C# or Socordia identifier and the method is marked compiler-generated, so only the compiler calls it.
            name = "<dtor>";
            attributes = System.Reflection.MethodAttributes.Public;
        }

        // An abstract member has no body and gives a slot that a derived override fills. A virtual member declares a
        // new slot of its own. An override reuses the slot of the member it replaces, which is what leaving out
        // NewSlot means: the runtime looks for a virtual member of the base type with the same name and signature and
        // overrides that one. A static member has no slot to reuse, so override and virtual only apply to an instance
        // member.
        if (isAbstract)
        {
            attributes |= System.Reflection.MethodAttributes.Abstract | System.Reflection.MethodAttributes.Virtual
                          | System.Reflection.MethodAttributes.HideBySig | System.Reflection.MethodAttributes.NewSlot;
        }
        else if (!isStatic && function.HasModifier(Modifier.Virtual))
        {
            attributes |= System.Reflection.MethodAttributes.Virtual
                          | System.Reflection.MethodAttributes.HideBySig | System.Reflection.MethodAttributes.NewSlot;
        }
        else if (!isStatic && function.HasModifier(Modifier.Override))
        {
            attributes |= System.Reflection.MethodAttributes.Virtual
                          | System.Reflection.MethodAttributes.HideBySig;
        }

        var method = target.CreateMethod(name, returnType, [.. parameters], attributes,
            genericParams.Length == 0 ? null! : genericParams);
        if (function is DestructorDefinition)
        {
            method.AddCompilerGeneratedAttribute(compilation);
        }

        if (!isStatic && !isOperator && function is not ConstructorDefinition and not DestructorDefinition
            and not FinalizerDefinition && target.IsValueType && !target.HasIsReadOnlyAttribute()
            && !function.HasModifier(Modifier.Mutable))
        {
            method.AddIsReadOnlyAttribute(compilation);
        }

        // An abstract or extern member is only a signature: Cilica writes no body for it. As for a free function, an
        // extern member has no body, and a body on it is an error.
        var isExtern = function.HasModifier(Modifier.Extern);
        if (isExtern && function.Body is not null)
        {
            function.AddError("An extern function cannot have a body.");
        }

        if (!isAbstract && !isExtern)
        {
            method.Body = new MethodBody(method);
        }

        Mappings.Functions.Add(function, method);

        // An attribute on a member method, such as `@TestMethod` of MSTest or `@TestInitialize`, has to reach the
        // emitted method. A free function gets its attributes from CollectFunctionsListener.
        Utils.EmitAttributes(driver, function, method);

        if (genericParams.Length > 0)
        {
            Utils.ApplyMethodGenericConstraints(function, target, method.GenericParams);
        }
    }

    private static System.Reflection.MethodAttributes AccessOf(FunctionDefinition function)
    {
        if (function.HasModifier(Modifier.Private))
            return System.Reflection.MethodAttributes.Private;

        if (function.HasModifier(Modifier.Protected))
            return System.Reflection.MethodAttributes.Family;

        if (function.HasModifier(Modifier.Internal))
            return System.Reflection.MethodAttributes.Assembly;

        return System.Reflection.MethodAttributes.Public;
    }

    protected override bool ShouldListenToChildren(Driver context, ImplementationDeclaration node)
    {
        return false;
    }

    // A value type is reached through a managed pointer to `this`, a class through its reference. A field store is only
    // valid through a pointer, so a member of a struct has to take the pointer as its receiver. A generic type uses
    // the spec with its own parameters as the type of `this`.
    private static TypeSig ReceiverOf(TypeDef target)
    {
        var self = target.SelfType();
        return new TypeSig(target.IsValueType ? self.CreateByref() : self);
    }
}
