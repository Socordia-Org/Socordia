using Cilica.AsmIO;
using Cilica.CodeGen.Cil;
using Cilica.IR;
using Cilica.IR.Utils;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Literals;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.AST.TypeNames;
using Socordia.CodeAnalysis.Macros;
using Socordia.CodeAnalysis.Parsing;
using Socordia.Semantics.Binding;
using Socordia.Semantics.Types;
using SocordiaC.Compilation.Listeners.Body;
using SocordiaC.Compilation.Scoping;
using SocordiaC.Compilation.Scoping.Items;
using System.Collections.Immutable;
using System.Reflection;
using System.Threading;
using System.Reflection;

namespace SocordiaC.Compilation;

public partial class Utils
{
    // Whether a type implements the interface, directly or through a base class. The base types are followed up to the
    // top of the hierarchy, so an interface inherited from a base class counts as implemented.
    private static bool ImplementsInterface(TypeDef type, TypeDesc interfaceType)
    {
        for (TypeDef? current = type; current is not null; current = current.BaseType as TypeDef)
        {
            if (current.Interfaces.Any(i => i.Name == interfaceType.Name && i.Namespace == interfaceType.Namespace))
            {
                return true;
            }
        }

        return false;
    }

    // Whether a type derives from the class, directly or through a base class. The type itself does not count.
    private static bool DerivesFrom(TypeDef type, TypeDesc baseType)
    {
        for (TypeDesc? current = type.BaseType; current is not null; current = current is TypeDef next ? next.BaseType : null)
        {
            if (current.Name == baseType.Name && current.Namespace == baseType.Namespace)
            {
                return true;
            }
        }

        return false;
    }

    // Remembers a class or struct under each marker attribute it carries. The listeners call it while the declarations
    // are collected, so the order is declaration order and the entry survives the clearing of Mappings.Types.
    public static void RecordMarkedType(Driver driver, Declaration declaration, TypeDef type)
    {
        foreach (var attribute in declaration.Attributes)
        {
            var name = attribute.SimpleName;
            if (name is null)
            {
                continue;
            }

            var key = name.EndsWith("Attribute", StringComparison.Ordinal)
                ? name[..^"Attribute".Length]
                : name;
            if (!driver.MarkedTypes.TryGetValue(key, out var list))
            {
                driver.MarkedTypes[key] = list = [];
            }

            list.Add(type);

            // The namespace of the attribute's declaration is recorded, so a short name shared by two namespaces is seen.
            if (!driver.MarkerNamespaces.TryGetValue(key, out var namespaces))
            {
                driver.MarkerNamespaces[key] = namespaces = new HashSet<string>(StringComparer.Ordinal);
            }

            namespaces.Add(type.Namespace);

            // The first argument of the marker is kept as text, so `arg:` can compare it. A literal string is its value.
            // The attribute's children are its arguments, as the attribute emitter reads them, so the first child is the
            // first argument.
            var firstArgument = attribute.Children.FirstOrDefault();
            if (firstArgument is LiteralNode { Value: string text })
            {
                driver.MarkedArguments[(type, key)] = text;
            }
        }
    }

    // `#typesWithAttribute(Marker)`: the classes of the compilation that carry `@Marker`, in declaration order, as an
    // ImmutableArray<Type>. Each entry is the Type of one such class.
    private static Value CreateTypesWithAttribute(MacroCallExpression call, BodyCompilation compilation)
    {
        var arguments = call.Arguments.ToList();
        if (arguments.Count == 0 || arguments[0] is not Identifier marker)
        {
            call.AddError("typesWithAttribute expects the name of one marker attribute as its first argument");
            return new Undef(PrimType.Void);
        }

        var types = compilation.Driver.MarkedTypes.TryGetValue(marker.Name, out var collected)
            ? collected.AsEnumerable()
            : [];

        // A marker name that two namespaces declare is ambiguous, so it is an error at the name. The declared classes of
        // the compilation decide it, since a short name is not resolved to one class here.
        var attributeNamespaces = compilation.Driver.Trees
            .SelectMany(tree => tree.Declarations.Children.OfType<ClassDeclaration>())
            .Where(declaration => declaration.Name == marker.Name + "Attribute" || declaration.Name == marker.Name)
            .Select(declaration => compilation.Driver.GetNamespaceOf(declaration))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        if (attributeNamespaces.Count > 1)
        {
            call.AddError($"The attribute name '{marker.Name}' is ambiguous: it is declared in {string.Join(", ", attributeNamespaces)}");
            return new Undef(PrimType.Void);
        }

        // No declaration of the compilation uses this marker, so the result is always empty. That is reported at the call.
        if (!compilation.Driver.MarkedTypes.ContainsKey(marker.Name))
        {
            compilation.Driver.Messages.Add(Message.Warning(
                $"SOC060: No type carries the marker '{marker.Name}', so the result of typesWithAttribute is always empty."));
        }

        // A named condition narrows the result. `inNamespace` keeps the types of the namespace it names, and
        // `implements` keeps the types that implement the interface it names.
        foreach (var condition in arguments.OfType<NamedArgument>())
        {
            if (condition.Name == "inNamespace" && condition.Value is LiteralNode { Value: string ns })
            {
                types = types.Where(type => type.Namespace == ns);
            }
            else if (condition.Name == "implements" && condition.Value is Identifier interfaceName)
            {
                var interfaceType = TryGetTypeFromNode(new SimpleTypeName(interfaceName.Name), compilation.Method.Definition.DeclaringType, call);
                if (interfaceType is null)
                {
                    // A condition that names no known type cannot select anything, so it is reported at the condition.
                    condition.AddError($"Unknown interface '{interfaceName.Name}' in typesWithAttribute");
                    return new Undef(PrimType.Void);
                }

                types = types.Where(type => ImplementsInterface(type, interfaceType));
            }
            else if (condition.Name == "derives" && condition.Value is Identifier baseName)
            {
                var baseType = TryGetTypeFromNode(new SimpleTypeName(baseName.Name), compilation.Method.Definition.DeclaringType, call);
                if (baseType is null)
                {
                    condition.AddError($"Unknown class '{baseName.Name}' in typesWithAttribute");
                    return new Undef(PrimType.Void);
                }

                types = types.Where(type => DerivesFrom(type, baseType));
            }
            else if (condition.Name == "arg" && condition.Value is LiteralNode { Value: string argument })
            {
                types = types.Where(type => compilation.Driver.MarkedArguments.TryGetValue((type, marker.Name), out var value)
                    && value == argument);
            }
        }

        // `references: true` adds the marked types of the referenced assemblies after those of the program. Without it
        // only the program's own types are collected.
        var includesReferences = arguments.OfType<NamedArgument>()
            .Any(condition => condition.Name == "references" && condition.Value is LiteralNode { Value: true });
        if (includesReferences)
        {
            types = types.Concat(MarkedTypeMetadataReader.Read(compilation.Driver,
                Utils.ReferenceAssemblies, marker.Name));
        }

        types = types.ToList();

        var typeType = compilation.Builder.Resolver.Import(typeof(Type));
        var fromTokenMethod = typeType.FindMethod("GetTypeFromHandle")!;
        var elements = types.Select(type =>
            (Value)Emitted(new CallInst(fromTokenMethod,
                [compilation.Builder.Emit(new CilIntrinsic.LoadHandle(compilation.Method.Module.Resolver, type))]),
                compilation)).ToList();

        var array = compilation.Builder.CreateNewArray(typeType, ConstInt.CreateI(elements.Count));
        for (var index = 0; index < elements.Count; index++)
        {
            compilation.Builder.CreateArrayStore(array, ConstInt.CreateI(index), elements[index]);
        }

        return array;

        static IEnumerable<Declaration> Descendants(Declaration node)
        {
            yield return node;

            foreach (var nested in node.Children.OfType<Declaration>())
            {
                foreach (var inner in Descendants(nested))
                {
                    yield return inner;
                }
            }
        }
    }

    private static Value CreateTypeOf(TypeOfExpression typeOf, BodyCompilation compilation)
    {
        var type = GetTypeFromNode(typeOf.Type, compilation.Method.Definition.DeclaringType, typeOf.Type,
            compilation.Method.GenericParams)!;

        var ldToken = compilation.Builder.Emit(new CilIntrinsic.LoadHandle(compilation.Method.Module.Resolver, type));

        var typeType = compilation.Builder.Resolver.Import(typeof(Type));
        var fromTokenMethod = typeType.FindMethod("GetTypeFromHandle")!;

        return Emitted(new CallInst(fromTokenMethod, [ldToken]), compilation);
    }

    private static Value ReportNamedArgument(NamedArgument named, BodyCompilation compilation)
    {
        named.AddError($"Named argument '{named.Name}' can only be used in a call to a function of this program");
        return new Undef(PrimType.Void);
    }

    // `(a, b)` is a ValueTuple built from its elements, each one keeping the type its value has. A declared tuple type
    // converts the result through the normal assignment check.
    private static Value CreateTuple(TupleLiteral tuple, BodyCompilation compilation)
    {
        var elements = tuple.Elements.ToList();
        var values = elements.Select(element => CreateValue(element, compilation)).ToList();

        var type = GetTupleType(values.Select(value => value.ResultType).ToList(), compilation);
        if (type is null)
        {
            tuple.AddError($"A tuple can hold between 2 and 8 values, but this one has {elements.Count}");
            return new Undef(PrimType.Void);
        }

        var constructor = type.FindMethod(".ctor");
        return compilation.Builder.CreateNewObj(constructor!, [.. values]);
    }

    // The ValueTuple type with the given element types, or null when the count has no ValueTuple.
    private static TypeDefOrSpec? GetTupleType(IReadOnlyList<TypeDesc> elementTypes, BodyCompilation compilation)
    {
        if (elementTypes.Count < 2 || elementTypes.Count > 8)
        {
            return null;
        }

        var module = compilation.Driver.Compilation.Module;
        var definition = FindGenericTypeDefinition(module, null!, "System", $"ValueTuple`{elementTypes.Count}");
        return definition?.GetSpec([.. elementTypes]);
    }

    // `sizeof(T)` is the size of an unmanaged type, the same rule as C#. A managed type has no fixed size, so it is an
    // error at the type name instead of a value.
    // The address of `pointer[index]`: the pointer moved forward by `index` elements, computed in bytes as in C#.
    private static Value PointerElementAddress(Value pointer, Value index, PointerType pointerType,
        BodyCompilation compilation)
    {
        var elementSize = Emitted(new CilIntrinsic.SizeOf(pointerType.ElemType), compilation);
        var offset = compilation.Builder.CreateMul(
            Emitted(compilation.Builder.CreateConvert(index, PrimType.IntPtr, false, false), compilation), elementSize);
        var basePointer = Emitted(compilation.Builder.CreateConvert(pointer, PrimType.IntPtr, false, false), compilation);
        var address = compilation.Builder.CreateAdd(basePointer, offset);

        return Emitted(compilation.Builder.CreateConvert(address, pointerType, false, false), compilation);
    }

    // `stackalloc T[count]`: a block of `count` elements on the stack, returned as a pointer to its first element. The
    // block is reserved with the Alloca intrinsic and lives until the method returns, as in C#.
    private static Value CreateStackAlloc(StackAllocExpression stackAlloc, BodyCompilation compilation,
        TypeDesc? expected)
    {
        var elementType = GetTypeFromNode(stackAlloc.ElementType, compilation.Method.Definition.DeclaringType,
            stackAlloc.ElementType, compilation.Method.GenericParams);
        if (elementType is null)
        {
            return new Undef(PrimType.Void);
        }

        if (!IsUnmanagedTypeArgument(elementType))
        {
            stackAlloc.ElementType.AddError($"stackalloc needs an unmanaged element type, but '{elementType}' is managed");
            return new Undef(PrimType.Void);
        }

        // The size in bytes is the size of one element times the count.
        var elementSize = Emitted(new CilIntrinsic.SizeOf(elementType), compilation);
        var count = CreateValue(stackAlloc.Count, compilation, shouldLoad: true, PrimType.Int32);
        var bytes = compilation.Builder.CreateMul(elementSize, count);

        // Alloca yields an untyped void*; it is retyped to a pointer to the element so it can be used as `T*`.
        var block = Emitted(new CilIntrinsic.Alloca(bytes), compilation);
        var pointer = Emitted(compilation.Builder.CreateConvert(block, elementType.CreatePointer(), false, false),
            compilation);

        // A declared pointer type keeps the pointer. Otherwise the result is a span: `stackalloc mut T[n]` gives a
        // writable `Span<T>`, and without `mut` a read-only `ReadOnlySpan<T>`. That is also the type inferred when no
        // type is declared. A declared type that is neither a pointer nor the matching span is left to the type check.
        if (expected is PointerType)
        {
            return pointer;
        }

        var spanDefinition = compilation.Driver.Compilation.Module.Resolver.Import(
            stackAlloc.Mutable ? typeof(Span<>) : typeof(ReadOnlySpan<>));
        if (expected is not null && !(expected is TypeDefOrSpec declared && declared.Definition == spanDefinition))
        {
            return pointer;
        }

        var spanType = spanDefinition.GetSpec([elementType]);
        var constructor = spanType.Methods.FirstOrDefault(m => m.Name == ".ctor" && m.ParamSig.Count == 3
            && m.ParamSig[1] is { } pointerParam && pointerParam.Type is PointerType);

        return Emitted(compilation.Builder.CreateNewObj(constructor, pointer, count), compilation);
    }

    private static Value CreateSizeOf(SizeOfExpression sizeOf, BodyCompilation compilation)
    {
        var type = GetTypeFromNode(sizeOf.Type, compilation.Method.Definition.DeclaringType, sizeOf.Type,
            compilation.Method.GenericParams);

        if (type is null)
        {
            return new Undef(PrimType.Void);
        }

        if (!IsUnmanagedTypeArgument(type))
        {
            sizeOf.Type.AddError($"sizeof needs an unmanaged type, but '{type}' is managed");
            return new Undef(PrimType.Void);
        }

        return Emitted(new CilIntrinsic.SizeOf(type), compilation);
    }

    // A call of a delegate held in a variable or parameter, such as `add(2, 3)`, invokes the delegate's Invoke. Null
    // when the callee is not such a value, so the call is resolved as a function.
    public static Value? TryInvokeDelegateByName(CallExpression call, BodyCompilation compilation) =>
        DelegateOfName(call.Callee, compilation) is { } delegateValue
            ? CreateDelegateInvoke(delegateValue, call, compilation)
            : null;

    private static Value CreateCall(CallExpression call, BodyCompilation compilation, TypeDesc? expected = null)
    {
        if (TryInvokeDelegateByName(call, compilation) is { } invoked)
        {
            return invoked;
        }

        var listener = new CallExpressionListener(false, expected);
        listener.Listen(compilation, call);

        // An unknown function or a mismatched overload is reported at the call itself. The call has no value then, so
        // `none` stands in and the statements around it keep compiling instead of failing on a missing value.
        return listener.CallInstruction ?? new Undef(PrimType.Void);
    }

    // The value of a variable or parameter named by the callee, when its type is a delegate; otherwise null.
    private static Value? DelegateOfName(Identifier callee, BodyCompilation compilation)
    {
        if (!compilation.Scope.TryGet<ScopeItem>(callee.Name, out var item))
        {
            return null;
        }

        var type = item switch
        {
            VariableScopeItem variable => variable.Type,
            ParameterScopeItem parameter => parameter.Arg.ResultType,
            _ => null
        };

        return type is TypeDefOrSpec delegateType && IsDelegateClass(delegateType)
            ? ConvertIdentifier(callee, compilation, shouldLoad: true)
            : null;
    }

    // A function name used where a delegate is expected: the overload whose signature matches the delegate's Invoke is
    // bound to a new delegate. Null when the name is not a function or no overload matches.
    private static Value? FunctionValueOf(Identifier id, TypeDefOrSpec delegateType, BodyCompilation compilation)
    {
        var invoke = delegateType.FindMethod("Invoke");
        if (invoke is null)
        {
            return null;
        }

        // Free functions are static methods of the program's type; the scope does not hold them.
        var declaring = compilation.Method.Definition.DeclaringType;
        var expectedParams = invoke.ParamSig.Skip(1).Select(param => param.Type.ToString()).ToList();
        var method = declaring.Methods.FirstOrDefault(candidate =>
            candidate.Name == id.Name
            && candidate.IsStatic
            && candidate.ParamSig.Count == expectedParams.Count
            && candidate.ParamSig.Select(param => param.Type.ToString()).SequenceEqual(expectedParams)
            && string.Equals(candidate.ReturnType.ToString(), invoke.ReturnType.ToString(), StringComparison.Ordinal));
        if (method is null)
        {
            // A function of that name with another signature is reported with both signatures. A local value of that
            // name is not a function, so it is left to the normal lookup.
            var sameName = declaring.Methods.FirstOrDefault(candidate => candidate.Name == id.Name && candidate.IsStatic);
            if (sameName is not null && !compilation.Scope.TryGet<ScopeItem>(id.Name, out _))
            {
                var found = string.Join(", ", sameName.ParamSig.Select(param => param.Type.ToString()));
                var wanted = string.Join(", ", expectedParams);
                id.AddError($"Function '{id.Name}' does not match delegate '{delegateType.Name}': the delegate takes " +
                    $"({wanted}) -> {invoke.ReturnType}, but '{id.Name}' takes ({found}) -> {sameName.ReturnType}");
                return new Undef(PrimType.Void);
            }

            return null;
        }

        // A static function needs no receiver, so the delegate is bound to a null target with a direct pointer.
        var pointer = compilation.Builder.Emit(new FuncAddrInst(method, null!, null!));
        var constructor = delegateType.FindMethod(".ctor");
        var target = compilation.Builder.CreateDefaultOf(compilation.Driver.Compilation.Module.Resolver.SysTypes.Object);
        return compilation.Builder.CreateNewObj(constructor!, target, pointer);
    }

    // Calls the Invoke method of the delegate with the arguments of the call, converted to its parameter types.
    private static Value CreateDelegateInvoke(Value delegateValue, CallExpression call, BodyCompilation compilation) =>
        InvokeDelegate(delegateValue, call, call.Arguments, compilation);

    // `make()(2, 3)`: the value of the callee is a delegate, and its Invoke is called with the arguments.
    private static Value CreateInvoke(InvokeExpression invoke, BodyCompilation compilation)
    {
        var callee = CreateValue(invoke.Callee, compilation);
        return InvokeDelegate(callee, invoke, invoke.Arguments, compilation);
    }

    private static Value InvokeDelegate(Value delegateValue, AstNode node, IEnumerable<AstNode> arguments,
        BodyCompilation compilation)
    {
        var invoke = delegateValue.ResultType is TypeDefOrSpec delegateType ? delegateType.FindMethod("Invoke") : null;
        if (invoke is null)
        {
            node.AddError("The value is not a delegate and cannot be called");
            return new Undef(PrimType.Void);
        }

        var argumentNodes = arguments.ToList();
        if (argumentNodes.Any(argument => argument is NamedArgument))
        {
            if (!NamedArgumentBinder.TryBind(invoke, argumentNodes, 1, out var binding, out var failures))
            {
                NamedArgumentBinder.ReportFailures(node, argumentNodes, failures);
                return new Undef(PrimType.Void);
            }

            var sourceValues = new Value[argumentNodes.Count];
            for (var source = 0; source < argumentNodes.Count; source++)
            {
                var valueNode = argumentNodes[source] is NamedArgument namedArgument ? namedArgument.Value : argumentNodes[source];
                var expected = NamedArgumentParameterType(invoke, binding, source, 1);
                var value = CreateValue(valueNode, compilation, expected: expected);
                if (value is Instruction { Block: null } instruction)
                {
                    compilation.Builder.Emit(instruction);
                }

                sourceValues[source] = value;
            }

            if (!AcceptsNamedArguments(invoke, binding, sourceValues, 1))
            {
                node.AddError("The arguments do not match the parameter types of the delegate");
                return new Undef(PrimType.Void);
            }

            var convertedArguments = ConvertNamedArguments(invoke, binding, sourceValues, compilation, 1);
            return compilation.Builder.CreateCall(invoke, [delegateValue, .. convertedArguments]);
        }

        var args = argumentNodes.Select(argument => CreateValue(argument, compilation)).ToArray();

        // The delegate's Invoke takes its receiver first, so the call's arguments start after that one.
        if (!AcceptsArgumentCount(invoke, args.Length, 1))
        {
            node.AddError($"The delegate takes {ParameterRules.RequiredCount(invoke, 1)} argument(s), but {args.Length} were given");
            return new Undef(PrimType.Void);
        }

        if (!AcceptsArguments(invoke, args, 1))
        {
            node.AddError("The arguments do not match the parameter types of the delegate");
            return new Undef(PrimType.Void);
        }

        var converted = ConvertArguments(invoke, args, 1, compilation);

        return compilation.Builder.CreateCall(invoke, [delegateValue, .. converted]);
    }

    // `List::new()` or `Box::new(value)` without written type arguments: use the expected type when it names the same
    // generic type, or infer the arguments from the constructor parameters and the argument types.
    public static TypeDesc? ResolveUnboundGenericType(AstNode typeNode, BodyCompilation compilation,
        TypeDesc? expected, Value[] args)
    {
        var name = TypeNameOf(typeNode);
        if (name is null)
        {
            return null;
        }

        var module = compilation.Driver.Compilation.Module;

        if (expected is TypeSpec expectedSpec && expectedSpec.Definition.GenericParams.Length > 0
            && TypeNameSyntax.MatchesDefinition(name, expectedSpec.Definition.Namespace, expectedSpec.Definition.Name))
        {
            return expectedSpec;
        }

        var definitionArity = expected is TypeSpec spec
                              && TypeNameSyntax.MatchesDefinition(name, spec.Definition.Namespace, spec.Definition.Name)
            ? spec.Definition.GenericParams.Length
            : (int?)null;

        foreach (var definition in FindGenericTypeDefinitions(module, typeNode, name, definitionArity))
        {
            if (InferFromConstructor(definition, args) is { } arguments)
            {
                ScheduleGenericConstraintCheck(definition, arguments, typeNode);
                return definition.GetSpec(arguments);
            }
        }

        return null;
    }

    private static ImmutableArray<TypeDesc>? InferFromConstructor(TypeDef definition, Value[] args) =>
        GenericInference.InferTypeArgumentsFromConstructor(definition,
            [.. args.Select(argument => argument.ResultType)]);

    // Converts a value to the type the place expects: a widening number, a box into `obj`, a derived reference that
    // already fits. A value that needs no conversion is returned unchanged, so the caller keeps its own error for
    // everything else.
    // True when a declared union (or a spec of a generic one) has a case constructor that takes the value's type. Such a
    // value fits the union, and ConvertTo wraps it by calling that constructor.
    public static bool FitsDeclaredUnion(TypeDesc target, TypeDesc from) => DeclaredUnionRules.Accepts(target, from);

    // The value of a condition of if, while or do. A value that is not a bool is converted implicitly when it can be,
    // such as an option or a result. Without a conversion the value is returned as it is, and the caller reports it.
    public static Value ConditionValue(Value value, BodyCompilation compilation)
    {
        if (value.ResultType.ToString() == "bool")
        {
            return value;
        }

        return ConversionRules.FindUserConversion(value.ResultType, PrimType.Bool, allowExplicit: false) is not null
            ? ConvertTo(value, PrimType.Bool, compilation)
            : value;
    }

    // Converts a primitive value to `target`. Cilica only accepts `srcUnsigned: true` when converting to a float
    // (`conv.r.un`), so an unsigned integer widening into a wider integer goes through `u64` (`conv.u8`) to zero-extend
    // instead of sign-extending `u32` via `conv.i8`.
    private static Value EmitNumericConvert(Value value, PrimType source, TypeDesc target, BodyCompilation compilation)
    {
        var isUnsigned = ImplicitTypeCastTable.IsUnsigned(source);

        if (isUnsigned && target is PrimType { StackType: StackType.Float })
        {
            return Emitted(compilation.Builder.CreateConvert(value, target, false, true), compilation);
        }

        if (isUnsigned && target is PrimType { StackType: StackType.Long } targetLong)
        {
            var zeroExtended = Emitted(compilation.Builder.CreateConvert(value, PrimType.UInt64, false, false),
                compilation);

            return targetLong == PrimType.UInt64
                ? zeroExtended
                : Emitted(compilation.Builder.CreateConvert(zeroExtended, targetLong, false, false), compilation);
        }

        return Emitted(compilation.Builder.CreateConvert(value, target, false, false), compilation);
    }

    public static Value ConvertTo(Value value, TypeDesc target, BodyCompilation compilation)
    {
        var from = value.ResultType;

        // A managed pointer stands for the value it points at, so converting a byref to its element type loads it. A
        // struct receiver is such a pointer: `SELF::new(self)` copies the value it stands for.
        if (from is ByrefType byref && byref.ElemType == target)
        {
            return compilation.Builder.CreateLoad(value, target, PointerFlags.None);
        }

        // A member of a disjunction becomes the union by calling the constructor of its own case.
        if (target is TypeDef union && DisjunctionTypes.IsUnion(union) && DisjunctionTypes.Accepts(union, from))
        {
            return DisjunctionTypes.Wrap(union, value, compilation);
        }

        // A value of a case type of a declared union becomes the union by calling the constructor of that case.
        if (FitsDeclaredUnion(target, from) && target is TypeDefOrSpec declaredUnion)
        {
            var caseConstructor = (declaredUnion is TypeSpec spec ? (IEnumerable<MethodDesc>)spec.Methods
                    : declaredUnion.Definition.Methods)
                .First(method => method.IsConstructor && method.ParamSig.Count == 2 && method.ParamSig[1].Type == from);
            return compilation.Builder.CreateNewObj(caseConstructor, [value]);
        }
        if (from == target || !ImplicitTypeCastTable.CanAssignTo(from, target))
        {
            return value;
        }

        // A constant stays a constant, so a fold and a `$fields`-like compile-time read keep working. The runtime
        // keeps the value exact either way; only the type on the stack differs.
        if (target is PrimType targetPrim && ImplicitTypeCastTable.IsNumeric(targetPrim))
        {
            if (value is ConstInt integer)
            {
                return targetPrim.Kind is TypeKind.Single or TypeKind.Double
                    ? ConstFloat.Create(targetPrim, integer.IsUnsigned
                        ? integer.UValue
                        : integer.Value)
                    : ConstInt.Create(targetPrim, integer.IsUnsigned ? unchecked((long)integer.UValue) : integer.Value);
            }

            if (value is ConstFloat real)
            {
                return real.IsSingle
                    ? ConstFloat.CreateS((float)real.Value)
                    : ConstFloat.CreateD(real.Value);
            }
        }

        // `decimal` is a runtime type, so an integer is widened to `long` and passed to its `long` constructor, as a
        // decimal literal is built. Every integer the rule admits fits a `long`, so the value is exact.
        if (from is PrimType integerSource && target is TypeDefOrSpec { Namespace: "System", Name: "Decimal" } decimalTarget
            && ImplicitTypeCastTable.IsWidening(from, target))
        {
            var asLong = EmitNumericConvert(value, integerSource, PrimType.Int64, compilation);
            var fromLong = decimalTarget.FindMethod(".ctor", new MethodSig(PrimType.Void, [new TypeSig(PrimType.Int64)]));

            return Emitted(compilation.Builder.CreateNewObj(fromLong, asLong), compilation);
        }

        if (ImplicitTypeCastTable.IsWidening(from, target) && from is PrimType source)
        {
            return EmitNumericConvert(value, source, target, compilation);
        }

        if (ImplicitTypeCastTable.IsBoxing(from, target))
        {
            return Emitted(compilation.Builder.CreateBox(from, value), compilation);
        }

        if (from is ArrayType && ConversionRules.IsImmutableArray(target, out _))
        {
            return WrapImmutableArray(value, target, compilation);
        }

        // A user-defined implicit conversion is a call to its operator.
        if (ConversionRules.FindUserConversion(from, target, allowExplicit: false) is { } conversion)
        {
            return Emitted(compilation.Builder.CreateCall(conversion, [value]), compilation);
        }

        // A derived reference already fits the base type, and the IR accepts it without an instruction.
        return value;
    }

    // A mutable CLR array becomes an immutable array by copying its elements into the struct's backing array.
    private static Value WrapImmutableArray(Value array, TypeDesc target, BodyCompilation compilation)
    {
        if (target is not TypeDefOrSpec declared || !ConversionRules.IsImmutableArray(declared, out var element))
        {
            return array;
        }

        var helpers = compilation.Builder.Resolver.Import(typeof(System.Collections.Immutable.ImmutableArray));
        var factory = helpers.Methods.FirstOrDefault(method =>
            method.Name == "Create"
            && method.IsStatic
            && method.GenericParams.Count == 1
            && method.ParamSig.Count == 1
            && method.ParamSig[0].Type is ArrayType);
        return factory is null
            ? array
            : Emitted(compilation.Builder.CreateCall(factory.GetSpec(ImmutableArray.Create(element)), array),
                compilation);
    }

    // An array expression becomes an immutable array unless a mutable CLR array is expected.
    private static Value ArrayExpressionResult(Value array, TypeDesc elementType, TypeDesc? expected,
        BodyCompilation compilation)
    {
        if (expected is ArrayType)
        {
            return array;
        }

        var target = expected is not null && ConversionRules.IsImmutableArray(expected, out _)
            ? expected
            : ConversionRules.ImmutableArrayOf(elementType, compilation.Driver.Compilation.Module);
        return target is null ? array : WrapImmutableArray(array, target, compilation);
    }

    // Turns every argument into the type of the parameter it is passed to, once the overload is chosen. The receiver of
    // an instance method takes the first parameter, so it is skipped.
    public static Value[] ConvertArguments(MethodDesc method, Value[] args, int receiverCount,
        BodyCompilation compilation)
    {
        var parameters = method.ParamSig;

        // A params method takes the extra arguments as one array, so they are packed before they are converted.
        args = PackParams(method, args, receiverCount, compilation);

        var converted = args.Select((argument, index) =>
            index + receiverCount < parameters.Count
                ? ConvertParameter(argument, parameters[index + receiverCount].Type, compilation)
                : argument).ToList();

        // A parameter the call left out takes its default value, so `withDefault(5)` fills `b: i32 = 10` itself.
        for (var index = converted.Count; index + receiverCount < parameters.Count; index++)
        {
            if (!TryGetDefaultValue(method, index + receiverCount, out var fallback))
            {
                break;
            }

            var parameterType = parameters[index + receiverCount].Type;

            // A struct parameter defaults to its zero value, as `default(T)` does. A null default cannot be a literal of
            // a struct, so it is written as the default of the parameter type instead.
            var defaultValue = fallback is null && parameterType is TypeDefOrSpec { IsValueType: true }
                ? compilation.Builder.CreateDefaultOf(parameterType)
                : ConvertTo(CreateLiteral(fallback), parameterType, compilation);

            converted.Add(defaultValue);
        }

        return [.. converted];
    }

    // An `out` parameter is a pointer, so the call receives the address of the caller's variable instead of its value.
    // A value that is not a variable cannot be handed over; it stays as it is and the IR verification reports it.
    private static Value ConvertParameter(Value argument, TypeDesc parameterType, BodyCompilation compilation)
    {
        if (parameterType is ByrefType byref)
        {
            return argument switch
            {
                LoadInst load => load.Address,
                _ when argument.ResultType is ByrefType => argument,
                _ => ConvertTo(argument, byref.ElemType, compilation)
            };
        }

        return ConvertTo(argument, parameterType, compilation);
    }

    // The parameter that collects the extra arguments, or null for a method that takes exactly its parameters. The
    // runtime's ParamArrayAttribute marks it.
    public static ParamDef? ParamsParameter(MethodDesc method) => ParameterRules.ParamsParameter(method);

    // Whether a call may pass that many arguments: a params method takes its fixed parameters and any number after,
    // and a parameter with a default value may be left out.
    public static bool AcceptsArgumentCount(MethodDesc method, int count, int receiverCount) =>
        ParameterRules.AcceptsArgumentCount(method, count, receiverCount);

    // True when the parameter with that index (counted from the first parameter after the receiver) has to be passed.
    public static bool IsRequiredParameter(MethodDesc method, int index, int receiverCount) =>
        ParameterRules.IsRequiredParameter(method, index, receiverCount);

    // The literal a parameter falls back to when the call leaves it out.
    private static bool TryGetDefaultValue(MethodDesc method, int parameterIndex, out object? value) =>
        ParameterRules.TryGetDefaultValue(method, parameterIndex, out value);

    // Whether every argument fits, including passing the arrays themselves to params parameters.
    public static bool AcceptsArguments(MethodDesc method, IReadOnlyList<Value> args, int receiverCount) =>
        NamedArgumentBinder.TryBindPositional(method, args.Count, receiverCount, out var binding)
        && AcceptsBoundArguments(method, binding, args, receiverCount);

    // Collects the arguments after the fixed parameters into the array the params parameter takes. The array is
    // emitted right away, because its elements are values the caller has already read from the source.
    private static Value[] PackParams(MethodDesc method, Value[] args, int receiverCount,
        BodyCompilation compilation)
    {
        if (ParamsParameter(method)?.Type is not ArrayType arrayType)
        {
            return args;
        }

        var fixedCount = method.ParamSig.Count - receiverCount - 1;

        // Passing the array itself is the normal form: `sum([1, 2])`.
        if (args.Length == fixedCount + 1 && ImplicitTypeCastTable.CanAssignTo(args[^1].ResultType, arrayType))
        {
            return args;
        }

        if (args.Length < fixedCount)
        {
            // Too few arguments; the candidate check reports it.
            return args;
        }

        var elementType = arrayType.ElemType;
        var count = args.Length - fixedCount;

        // The allocation and its stores attach themselves to the current block; an `Emit` on top of that is rejected
        // because an instruction that already belongs to a block is not emitted a second time.
        var packed = compilation.Builder.CreateNewArray(elementType, ConstInt.CreateI(count));

        for (var i = fixedCount; i < args.Length; i++)
        {
            compilation.Builder.CreateArrayStore(packed, ConstInt.CreateI(i - fixedCount),
                ConvertTo(args[i], elementType, compilation), elementType, false);
        }

        return [.. args.Take(fixedCount), packed];
    }

    // `default` without a type takes the type the value is stored in; `default(Type)` names it. A type may overload
    // the operator, so a user definition wins over the default value of the runtime.
    private static Value CreateDefault(DefaultLiteral def, BodyCompilation compilation, TypeDesc? expected)
    {
        var type = def.Type is null
            ? expected
            : GetTypeFromNode(def.Type, compilation.Method.Definition.DeclaringType, def.Type,
                compilation.Method.GenericParams);

        if (type is null)
        {
            def.AddError("The type of `default` is not known here; write default(Type)");

            return new Undef(PrimType.Void);
        }

        // `none` has no default. It is also what an unknown type falls back to, which is already reported.
        if (type == PrimType.Void)
        {
            return new Undef(PrimType.Void);
        }

        if (type.TryGetOperator("default", out var method))
        {
            return compilation.Builder.CreateCall(method!);
        }

        return CreateZeroOf(type, compilation);
    }

    // A bare `none` takes the `none` operator of the type it is expected to be. A type without one falls back to its
    // `default` operator. Without an expected type, or a type with neither operator, it keeps its value-less form.
    private static Value CreateNone(TypeDesc? expected, BodyCompilation compilation)
    {
        if (expected is null || expected == PrimType.Void)
        {
            return new Undef(PrimType.Void);
        }

        if (expected.TryGetOperator("none", out var noneOperator)
            || expected.TryGetOperator("default", out noneOperator))
        {
            return compilation.Builder.CreateCall(noneOperator!);
        }

        return new Undef(PrimType.Void);
    }

    // The zeroed value of a type. The runtime gives a reference an untyped null, so it is cast to the type to keep it
    // assignable to that type.
    public static Value CreateZeroOf(TypeDesc type, BodyCompilation compilation)
    {
        var value = compilation.Builder.CreateDefaultOf(type);
        if (value.ResultType == type || !IsReference(type))
        {
            return value;
        }

        return Emitted(compilation.Builder.CreateAsInstance(type, value), compilation);
    }

    public static Value CreateLiteral(object literalValue) =>
        TryCreateLiteral(literalValue, out var value)
            ? value!
            : throw new NotImplementedException();

    // A literal that is a compile-time constant on its own. A decimal is left out: it has no constant form in the
    // runtime, so it is built from its digits while compiling the initializer that uses it.
    public static bool TryCreateLiteral(object? literalValue, out Value? value)
    {
        value = literalValue switch
        {
            bool b => ConstInt.Create(PrimType.Bool, b ? 1 : 0),
            // An integer constant keeps the type of its literal: a suffix such as `us` or `l` gives `u16` or `i64`, and
            // a number without a suffix is an `i32`.
            byte by => ConstInt.Create(PrimType.Byte, by),
            sbyte sb => ConstInt.Create(PrimType.SByte, sb),
            short s => ConstInt.Create(PrimType.Int16, s),
            ushort us => ConstInt.Create(PrimType.UInt16, us),
            int i => ConstInt.CreateI(i),
            uint ui => ConstInt.Create(PrimType.UInt32, ui),
            long l => ConstInt.Create(PrimType.Int64, l),
            ulong ul => ConstInt.Create(PrimType.UInt64, unchecked((long)ul)),
            float f => ConstFloat.CreateS(f),
            double d => ConstFloat.CreateD(d),
            string str => CompileTimeString(str),
            // A char literal keeps its own type, so it is only assignable to `char`, not to a number.
            char c => ConstInt.Create(PrimType.Char, c),
            null => ConstNull.Create(),
            _ => null
        };

        return value is not null;
    }

    public static Value CreateValue(AstNode valueNode, BodyCompilation compilation, bool shouldLoad = true,
        TypeDesc? expected = null)
    {
        // An expression of type T where `Expression<Func<T>>` is expected is the body of a parameterless lambda, so it is
        // built as a tree and not evaluated here.
        if (ValueTreeDelegate(expected) is { } treeDelegate && valueNode is not LambdaExpression
            && !IsBuiltTree(valueNode, compilation))
        {
            return ExpressionTreeLowering.LowerBody(valueNode, compilation, treeDelegate);
        }

        return valueNode switch
        {
            LiteralNode literal => literal.Value is decimal number
                ? CreateDecimalLiteral(number, compilation)
                : CreateLiteral(literal.Value),
            DefaultLiteral def => CreateDefault(def, compilation, expected),
            CallExpression call => CreateCall(call, compilation, expected),
            AwaitExpression awaitExpression => RuntimeAsync.CreateAwait(awaitExpression, compilation),
            TypeOfExpression typeOf => CreateTypeOf(typeOf, compilation),
            SizeOfExpression sizeOf => CreateSizeOf(sizeOf, compilation),
            StackAllocExpression stackAlloc => CreateStackAlloc(stackAlloc, compilation, expected),
            TupleLiteral tuple => CreateTuple(tuple, compilation),
            IlStatement ilBlock => SocordiaC.Compilation.Listeners.Body.IlStatementListener.Lower(ilBlock, compilation)
                ?? throw new InvalidOperationException("An untyped il block cannot be used as a value"),
            // A named argument is bound to its parameter by the call, so it has no value of its own. It is reported here
            // until the call binds names, instead of failing with an unimplemented exception.
            NamedArgument named => ReportNamedArgument(named, compilation),
            UnaryOperatorExpression unary => CreateUnary(unary, compilation),
            BinaryOperatorExpression binary => CreateBinary(binary, compilation, expected),
            Identifier id when expected is TypeDefOrSpec delegateTarget && IsDelegateClass(delegateTarget)
                && FunctionValueOf(id, delegateTarget, compilation) is { } function => function,
            Identifier id => ConvertIdentifier(id, compilation, shouldLoad),
            SuperExpression super => CreateSuper(super, compilation),
            SelfExpression selfExpression => CreateSelf(selfExpression, compilation),
            // `none` has no value; only a none-returning function may return it.
            NoneLiteral => CreateNone(expected, compilation),
            CastExpression cast => CreateCast(cast, compilation),
            UnitLiteral unitLiteral => CreateUnitLiteral(unitLiteral, compilation),
            CollectionExpression collection => CreateCollectionLiteral(collection, compilation, expected),
            MacroCallExpression { Callee.Name: "typeof" } typeOfMacro => CreateTypeOfMacro(typeOfMacro, compilation),
        MacroCallExpression { Callee.Name: "typesWithAttribute" } typesMacro => CreateTypesWithAttribute(typesMacro, compilation),
            MacroCallExpression typedMacro => CreateTypedMacroValue(typedMacro, compilation),
            IndexExpression index => CreateArrayAccess(index, compilation, expected),
            LambdaExpression lambda => CreateLambda(lambda, compilation, expected),
            QueryExpression query => CreateQuery(query, compilation, expected),
            InvokeExpression invoke => CreateInvoke(invoke, compilation),
            InterpolatedStringExpression interpolated => InterpolatedStringLowering.Lower(interpolated, compilation,
                expected),
            TernaryExpression ternary => CreateTernary(ternary, compilation, expected),
            MatchExpression match => CreateMatchExpression(match, compilation, expected),
            IsPatternExpression isPattern => CreateIsPatternExpression(isPattern, compilation),
            _ => throw new NotImplementedException()
        };
    }

    // `condition ? whenTrue : whenFalse` as a value. Only the branch that is taken is evaluated, as in C#: each branch
    // stores its value in a shared slot, and the result is read from it after the branches join.
    private static Value CreateTernary(TernaryExpression ternary, BodyCompilation compilation, TypeDesc? expected)
    {
        // The result has the expected type. Without one it is the type of the `whenTrue` value, which is read from a
        // throwaway block so that no instruction of it stays in the code.
        var resultType = expected ?? TernaryResultType(ternary, compilation);
        if (resultType is null)
        {
            ternary.AddError("The type of this conditional expression is not known; write the type where it is used");
            return new Undef(PrimType.Void);
        }

        var slot = compilation.Method.Body!.CreateVar(resultType, GenerateIdentifier());

        var whenTrue = compilation.Method.Body.CreateBlock();
        var whenFalse = compilation.Method.Body.CreateBlock();
        var join = compilation.Method.Body.CreateBlock();
        whenTrue.SetName("ternary_true");
        whenFalse.SetName("ternary_false");
        join.SetName("ternary_join");

        var condition = Emitted(CreateValue(ternary.Condition, compilation), compilation);
        compilation.Builder.Block.SetBranch(new BranchInst(condition, whenTrue, whenFalse));

        compilation.Builder.SetPosition(whenTrue);
        compilation.Builder.CreateStore(slot,
            ConvertTo(CreateValue(ternary.WhenTrue, compilation, expected: resultType), resultType, compilation));
        compilation.Builder.Block.SetBranch(join);

        compilation.Builder.SetPosition(whenFalse);
        compilation.Builder.CreateStore(slot,
            ConvertTo(CreateValue(ternary.WhenFalse, compilation, expected: resultType), resultType, compilation));
        compilation.Builder.Block.SetBranch(join);

        compilation.Builder.SetPosition(join);
        return compilation.Builder.CreateLoad(slot);
    }

    // The type of a conditional without an expected type: the type of its `whenTrue` value. The value is built into a
    // block of its own, which is dropped again, so the condition is not evaluated twice in the code.
    private static TypeDesc? TernaryResultType(TernaryExpression ternary, BodyCompilation compilation)
    {
        var probe = compilation.Method.Body!.CreateBlock();
        var probeCompilation = compilation with { Builder = new IRBuilder(probe) };
        var resultType = CreateValue(ternary.WhenTrue, probeCompilation).ResultType;

        // The probe block is never entered, but the IR verifier needs every block to end in a terminator.
        var returnType = RuntimeAsync.EffectiveReturnType(compilation.Method);
        probeCompilation.Builder.Emit(returnType == PrimType.Void
            ? new ReturnInst()
            : new ReturnInst(probeCompilation.Builder.CreateDefaultOf(returnType)));

        return resultType;
    }

    // A lambda is bound to the expected System.Func<...> or System.Action type. Its body becomes a static method of the
    // globals type, and the delegate is created from that method with ldftn and newobj. Captured variables are not
    // supported yet: the body is compiled in a scope that only sees its own parameters and the globals.
    // A query calls the `Where` and `Select` methods of its source, found the same way as any method of the source's type.
    // The variable has the element type of the source unless it is written, so the lambdas bind to that type.
    private static Value CreateQuery(QueryExpression query, BodyCompilation compilation, TypeDesc? expected)
    {
        var source = CreateValue(query.Source, compilation);
        var element = ElementTypeOf(source.ResultType) ?? ElementFromInstanceMethod(source.ResultType, "Where");
        if (element is null)
        {
            query.AddError("A query needs a source with a known element type, such as an array or a sequence");
            return new Undef(PrimType.Void);
        }

        // Before the first `let` the stream holds the elements of the source. Each `let` maps the stream to a ValueTuple whose
        // items are the query variable and the values bound so far, in order. Later clauses read the bound names from it.
        var current = source;
        var bindings = new List<(string Name, TypeDesc Type)> { (query.Variable, element) };
        var streamElement = element;

        // `from item at index in items` pairs each element with its zero-based position, so the stream is a tuple of both.
        if (query.IndexVariable is { } indexName)
        {
            var indexed = CallIndexOperator(source, query, element, indexName, compilation);
            if (indexed is null)
            {
                return new Undef(PrimType.Void);
            }

            current = indexed.Value.Call;
            bindings.Add((indexName, PrimType.Int32));
            streamElement = TupleOf(bindings.Select(binding => binding.Type).ToList(), compilation);
            if (streamElement is null)
            {
                query.AddError("A query can bind at most 8 variables");
                return new Undef(PrimType.Void);
            }
        }

        foreach (var let in query.Lets)
        {
            var valueType = TypeOfQueryBody(let.Value, streamElement, query, compilation, bindings);
            if (valueType is null)
            {
                query.AddError($"The value of 'let {let.Name.Name}' could not be inferred");
                return new Undef(PrimType.Void);
            }

            bindings.Add((let.Name.Name, valueType));
            streamElement = TupleOf(bindings.Select(binding => binding.Type).ToList(), compilation);
            if (streamElement is null)
            {
                query.AddError("A query can bind at most 8 variables");
                return new Undef(PrimType.Void);
            }

            current = CallLetOperator(current, query, bindings, let, compilation);
        }

        // Each nested `from` pairs the stream so far with the elements of its source, as SelectMany does in C#.
        foreach (var nested in query.NestedFroms)
        {
            var paired = CallNestedFromOperator(current, query, bindings, nested, compilation);
            if (paired is null)
            {
                return new Undef(PrimType.Void);
            }

            current = paired.Value.Call;
            bindings.Add((nested.Variable.Name, paired.Value.Element));
            streamElement = TupleOf(bindings.Select(binding => binding.Type).ToList(), compilation);
            if (streamElement is null)
            {
                query.AddError("A query can bind at most 8 variables");
                return new Undef(PrimType.Void);
            }
        }

        foreach (var join in query.Joins)
        {
            var joined = CallJoinOperator(current, query, bindings, join, compilation);
            if (joined is null)
            {
                return new Undef(PrimType.Void);
            }

            current = joined.Value.Call;
            bindings.Add((join.Into?.Name ?? join.Variable.Name, joined.Value.Element));
            streamElement = TupleOf(bindings.Select(binding => binding.Type).ToList(), compilation);
            if (streamElement is null)
            {
                query.AddError("A query can bind at most 8 variables");
                return new Undef(PrimType.Void);
            }
        }

        // Each `where` filters the stream left by the ones before it, in the order written, as chained Where calls do in C#.
        foreach (var predicate in query.Predicates)
        {
            current = CallQueryOperator("Where", current, query, streamElement, predicate, compilation, bindings);
        }

        // `distinct by` keeps the first element of each key, so it runs before the sorting and sees the input order.
        if (query.DistinctKey is { } distinctKey)
        {
            current = CallQueryOperator("DistinctBy", current, query, streamElement, distinctKey, compilation, bindings);
        }

        // The first key sorts the stream, and each later key breaks the ties of the keys before it, as in C#.
        for (var index = 0; index < query.Orderings.Count(); index++)
        {
            var ordering = query.Orderings.ElementAt(index);
            var name = (index == 0 ? "OrderBy" : "ThenBy") + (ordering.Descending ? "Descending" : "");
            current = CallQueryOperator(name, current, query, streamElement, ordering.Key, compilation, bindings);
        }

        // `skip` and `take` page the sorted stream, in the order they are written.
        foreach (var page in query.Paging)
        {
            current = page.Kind is PagingKind.TakeWhile or PagingKind.SkipWhile
                ? CallQueryOperator(page.Kind == PagingKind.TakeWhile ? "TakeWhile" : "SkipWhile", current, query, streamElement,
                    page.Count, compilation, bindings)
                : CallPagingOperator(page, current, query, compilation, bindings);
            if (current is Undef)
            {
                return current;
            }
        }

        // `reverse` turns the page around, after the paging, so it reverses the results the query selects.
        if (query.Reverse)
        {
            current = CallNoArgumentOperator("Reverse", current, query, compilation);
            if (current is Undef)
            {
                return current;
            }
        }

        if (query.Result is GroupClause group)
        {
            return CallGroupOperator(current, query, streamElement, group, compilation, bindings);
        }

        // `chunk size` is `Chunk(size)`, so the result is a sequence of arrays of the stream's element type.
        if (query.Result is ChunkClause chunk)
        {
            return CallChunkOperator(chunk, current, query, compilation);
        }

        // `collect list` and `collect array` materialise the stream with ToList and ToArray. Other kinds are not implemented.
        if (query.Result is CollectClause { Kind: "dict", Pair: TupleLiteral pair } dict)
        {
            return CallDictOperator(pair, current, query, streamElement, compilation, bindings);
        }

        if (query.Result is CollectClause collect)
        {
            return CallCollectOperator(collect, current, query, compilation);
        }

        // `any? predicate` asks whether some element of the stream satisfies the predicate, as Any(predicate) does. The
        // predicate reads the variables bound so far, as a where clause does.
        if (query.Result is AggregateClause { Kind: AggregateKind.Any or AggregateKind.All, Predicate: { } condition } quantifier)
        {
            return CallQueryOperator(quantifier.Kind == AggregateKind.All ? "All" : "Any", current, query, streamElement, condition, compilation, bindings);
        }

        // A scalar result is taken over the stream itself, so there is no selector to bind.
        // `contains? value` asks whether the stream holds the value, as Contains(value) does, with the value converted to the
        // element type of the stream.
        if (query.Result is AggregateClause { Kind: AggregateKind.Contains, Predicate: { } value })
        {
            return CallContainsOperator(current, query, streamElement, value, compilation);
        }

        if (query.Result is AggregateClause aggregate)
        {
            return CallAggregateOperator(aggregate, current, query, streamElement, compilation);
        }

        return CallQueryOperator("Select", current, query, streamElement, query.Result, compilation, bindings);
    }

    // `from item at index in source`: `Select((item, index) => (item, index))` over the source, so each element comes with its
    // zero-based position. The indexed overload takes a two-parameter delegate, which the element-only overload does not.
    private static (Value Call, TypeDesc Element)? CallIndexOperator(Value source, QueryExpression query, TypeDesc element,
        string indexName, BodyCompilation compilation)
    {
        var resultElement = TupleOf([element, PrimType.Int32], compilation);
        if (resultElement is null)
        {
            query.AddError("A query can bind at most 8 variables");
            return null;
        }

        var delegateType = FuncFor2(element, PrimType.Int32, resultElement, compilation);
        if (delegateType is null)
        {
            query.AddError("The indexed query could not be bound to its selector");
            return null;
        }

        var operands = new[] { source.ResultType, delegateType };
        var method = ExtensionMethods.NamedInScope("Select", query)
            .Where(candidate => candidate.ParamSig.Count == 2 && TakesTwoValueDelegate(candidate))
            .Select(candidate => GenericInference.SpecializeForArguments(candidate, operands))
            .FirstOrDefault(candidate => candidate is not null);
        if (method is null)
        {
            query.AddError($"No indexed 'Select' method was found for '{source.ResultType}'");
            return null;
        }

        // The body is the tuple of the element and the index, read by name from the lambda's parameters.
        var body = new TupleLiteral([new Identifier(query.Variable), new Identifier(indexName)]) { Span = query.Span };
        var lambda = CompileLambda(query, [query.Variable, indexName], body, isStatic: false, compilation, delegateType);

        var call = compilation.Builder.CreateCall(method, ConvertToParameter(source, method.ParamSig[0].Type, compilation),
            lambda);
        return (call, resultElement);
    }

    // Whether the delegate parameter of a LINQ operator takes two values, as the indexed Select does.
    private static bool TakesTwoValueDelegate(MethodDesc method)
    {
        if (method.ParamSig[1].Type is not TypeDefOrSpec delegateType || !IsDelegateClass(delegateType))
        {
            return false;
        }

        var invoke = delegateType.FindMethod("Invoke");
        return invoke is { ParamSig.Count: 3 };
    }

    // `contains? value`: `Contains(source, value)` over the stream, with the value converted to the element type. The
    // overload is the two-parameter one of the generic Contains, so the element type of the stream is its type argument.
    private static Value CallContainsOperator(Value receiver, QueryExpression query, TypeDesc streamElement, AstNode value,
        BodyCompilation compilation)
    {
        var item = ConvertTo(CreateValue(value, compilation), streamElement, compilation);
        var operands = new[] { receiver.ResultType, streamElement };
        var method = ExtensionMethods.NamedInScope("Contains", query)
            .Where(candidate => candidate.ParamSig.Count == 2)
            .Select(candidate => GenericInference.SpecializeForArguments(candidate, operands))
            .FirstOrDefault(candidate => candidate is not null);
        if (method is null)
        {
            query.AddError($"No 'Contains' method was found for '{receiver.ResultType}'");
            return new Undef(PrimType.Void);
        }

        return compilation.Builder.CreateCall(method, ConvertToParameter(receiver, method.ParamSig[0].Type, compilation), item);
    }
    // `aggregate sum`, `min`, `max` or `average`, or `aggregate count`: the scalar of the stream. The overload is taken for the
    // exact element type of the stream, so a nullable or wider overload cannot win. Count takes the stream alone. Average
    // always yields f64, so the result of the overload is converted when it is another numeric type.
    private static Value CallAggregateOperator(AggregateClause aggregate, Value receiver, QueryExpression query,
        TypeDesc streamElement, BodyCompilation compilation)
    {
        var name = aggregate.Kind switch
        {
            AggregateKind.Sum => "Sum",
            AggregateKind.Count => "Count",
            AggregateKind.Min => "Min",
            AggregateKind.Max => "Max",
            AggregateKind.First => "First",
            AggregateKind.Last => "Last",
            _ => "Average"
        };
        var operands = new[] { receiver.ResultType };

        var method = ExtensionMethods.NamedInScope(name, query)
            .Where(candidate => candidate.ParamSig.Count == 1 && ElementMatches(candidate, streamElement, aggregate))
            .Select(candidate => GenericInference.SpecializeForArguments(candidate, operands))
            .FirstOrDefault(candidate => candidate is not null);
        if (method is null)
        {
            query.AddError($"No '{name}' method was found for the elements of '{receiver.ResultType}'");
            return new Undef(PrimType.Void);
        }

        var call = compilation.Builder.CreateCall(method, ConvertToParameter(receiver, method.ParamSig[0].Type, compilation));
        if (aggregate.Kind == AggregateKind.Average && method.ReturnType != PrimType.Double)
        {
            return ConvertTo(call, PrimType.Double, compilation);
        }

        return call;
    }

    // Whether the sequence parameter of an aggregate reads the elements of the stream. Count, First and Last have a generic
    // parameter, so any sequence fits it. The others need their element type to be the element of the stream.
    private static bool ElementMatches(MethodDesc candidate, TypeDesc streamElement, AggregateClause aggregate)
    {
        if (aggregate.Kind is AggregateKind.Count or AggregateKind.First or AggregateKind.Last)
        {
            return true;
        }

        var element = ElementTypeOf(candidate.ParamSig[0].Type);
        return element is not null && element == streamElement;
    }

    // `collect list` is `ToList(source)`, `collect array` is `ToImmutableArray(source)` and `collect mut array` is
    // `collect dict (key, value)`: `ToDictionary(source, keySelector, valueSelector)`. The key and the value are the two
    // elements of the tuple, and each is a lambda over the stream. Two elements with the same key throw, as in C#.
    private static Value CallDictOperator(TupleLiteral pair, Value receiver, QueryExpression query, TypeDesc streamElement,
        BodyCompilation compilation, IReadOnlyList<(string Name, TypeDesc Type)> bindings)
    {
        var items = pair.Elements.ToList();
        if (items.Count != 2)
        {
            query.AddError("'collect dict' needs a tuple of two elements: the key and the value");
            return new Undef(PrimType.Void);
        }

        var keyType = TypeOfQueryBody(items[0], streamElement, query, compilation, bindings);
        var valueType = TypeOfQueryBody(items[1], streamElement, query, compilation, bindings);
        if (keyType is null || valueType is null)
        {
            query.AddError("The key and the value of a dictionary could not be inferred");
            return new Undef(PrimType.Void);
        }

        var keyDelegate = FuncOf(streamElement, keyType, compilation);
        var valueDelegate = FuncOf(streamElement, valueType, compilation);
        if (keyDelegate is null || valueDelegate is null)
        {
            query.AddError("The dictionary could not be bound to its selectors");
            return new Undef(PrimType.Void);
        }

        var operands = new[] { receiver.ResultType, keyDelegate, valueDelegate };
        var method = ExtensionMethods.NamedInScope("ToDictionary", query)
            .Where(candidate => candidate.ParamSig.Count == 3 && TakesOneValueDelegate(candidate)
                && TakesOneValueDelegateAt(candidate, 2))
            .Select(candidate => GenericInference.SpecializeForArguments(candidate, operands))
            .FirstOrDefault(candidate => candidate is not null);
        if (method is null)
        {
            query.AddError($"No 'ToDictionary' method was found for '{receiver.ResultType}'");
            return new Undef(PrimType.Void);
        }

        var parameterName = bindings.Count > 1 ? "$tuple" : query.Variable;
        var keyLambda = CompileLambda(query, [parameterName], items[0], isStatic: false, compilation, keyDelegate,
            bindings.Count > 1 ? bindings : null);
        var valueLambda = CompileLambda(query, [parameterName], items[1], isStatic: false, compilation, valueDelegate,
            bindings.Count > 1 ? bindings : null);

        return compilation.Builder.CreateCall(method, ConvertToParameter(receiver, method.ParamSig[0].Type, compilation),
            keyLambda, valueLambda);
    }
    // Standard collect forms use LINQ materializers. A custom collection is constructed from the query's sequence.
    private static Value CallCollectOperator(CollectClause collect, Value receiver, QueryExpression query,
        BodyCompilation compilation)
    {
        var method = collect.Kind switch
        {
            "list" => "ToList",
            "array" => "ToImmutableArray",
            "mut array" => "ToArray",
            "set" => "ToHashSet",
            _ => null
        };
        if (method is not null)
            return CallNoArgumentOperator(method, receiver, query, compilation);

        if (collect.Type is null)
        {
            query.AddError($"Unknown collection type '{collect.Kind}'");
            return new Undef(PrimType.Void);
        }

        var target = Utils.TryGetTypeFromNode(collect.Type, compilation.Method.Definition.DeclaringType, query,
            collect.Type, compilation.Method.GenericParams);
        var element = ElementTypeOf(receiver.ResultType);
        if (target is null && collect.Type is SimpleTypeName simple && element is not null)
        {
            var inferred = new GenericTypeName(simple.Name, [new SimpleTypeName(element.Name)]);
            target = Utils.TryGetTypeFromNode(inferred, compilation.Method.Definition.DeclaringType, query,
                collect.Type, compilation.Method.GenericParams);
        }
        if (target is TypeDef definition && element is not null && definition.GenericParams.Length == 1)
            target = definition.GetSpec([element]);
        if (target is not TypeDefOrSpec declared)
        {
            if (!collect.Type.Errors.Any())
                collect.Type.AddError($"Unknown collection type '{collect.Kind}'");
            return new Undef(PrimType.Void);
        }

        var enumerable = element is null ? null : SequenceOf(element, compilation);
        var constructors = declared.Methods.Where(m => m.IsConstructor && !m.IsStatic && m.ParamSig.Count == 2)
            .Where(m => enumerable is not null && m.ParamSig[1].Type == enumerable).ToList();
        if (constructors.Count == 0)
        {
            query.AddError($"Collection type '{collect.Kind}' has no compatible constructor taking IEnumerable<T>");
            return new Undef(PrimType.Void);
        }
        if (constructors.Count > 1)
        {
            query.AddError($"Collection type '{collect.Kind}' has an ambiguous constructor taking IEnumerable<T>");
            return new Undef(PrimType.Void);
        }

        var argument = ConvertToParameter(receiver, constructors[0].ParamSig[^1].Type, compilation);
        return compilation.Builder.CreateNewObj(constructors[0], [argument]);
    }

    // `reverse`: `Reverse(source)` over the stream. The overload must return a sequence, which rules out the in-place Span
    // overload that returns void.
    private static Value CallNoArgumentOperator(string name, Value receiver, QueryExpression query,
        BodyCompilation compilation)
    {
        var operands = new[] { receiver.ResultType };
        var method = ExtensionMethods.NamedInScope(name, query)
            .Where(candidate => candidate.ParamSig.Count == 1 && candidate.ReturnType != PrimType.Void)
            .Select(candidate => GenericInference.SpecializeForArguments(candidate, operands))
            .FirstOrDefault(candidate => candidate is not null);
        if (method is null)
        {
            query.AddError($"No '{name}' method was found for '{receiver.ResultType}'");
            return new Undef(PrimType.Void);
        }

        return compilation.Builder.CreateCall(method, ConvertToParameter(receiver, method.ParamSig[0].Type, compilation));
    }

    // `chunk size`: `Chunk(source, size)`, the overload that takes an i32 size. Each chunk is an array of the stream's elements.
    private static Value CallChunkOperator(ChunkClause chunk, Value receiver, QueryExpression query,
        BodyCompilation compilation)
    {
        var size = ConvertTo(CreateValue(chunk.Size, compilation), PrimType.Int32, compilation);

        var operands = new[] { receiver.ResultType, PrimType.Int32 };
        var method = ExtensionMethods.NamedInScope("Chunk", query)
            .Where(candidate => candidate.ParamSig.Count == 2 && candidate.ParamSig[1].Type == PrimType.Int32)
            .Select(candidate => GenericInference.SpecializeForArguments(candidate, operands))
            .FirstOrDefault(candidate => candidate is not null);
        if (method is null)
        {
            query.AddError($"No 'Chunk' method was found for '{receiver.ResultType}'");
            return new Undef(PrimType.Void);
        }

        return compilation.Builder.CreateCall(method, ConvertToParameter(receiver, method.ParamSig[0].Type, compilation), size);
    }

    // `skip count` or `take count`: the overload of Skip or Take that takes an i32 count. The Take overload for a Range has a
    // different second parameter, so it is not taken.
    private static Value CallPagingOperator(PagingClause page, Value receiver, QueryExpression query,
        BodyCompilation compilation, IReadOnlyList<(string Name, TypeDesc Type)> bindings)
    {
        var name = page.Kind == PagingKind.Skip ? "Skip" : "Take";
        var count = ConvertTo(CreateValue(page.Count, compilation), PrimType.Int32, compilation);

        // The count is an operand too, so every parameter has one: SpecializeForOperands needs the operands to match the
        // parameters one for one.
        var operands = new[] { receiver.ResultType, PrimType.Int32 };
        var method = ExtensionMethods.NamedInScope(name, query)
            .Where(candidate => candidate.ParamSig.Count == 2 && candidate.ParamSig[1].Type == PrimType.Int32)
            .Select(candidate => GenericInference.SpecializeForArguments(candidate, operands))
            .FirstOrDefault(candidate => candidate is not null);
        if (method is null)
        {
            query.AddError($"No '{name}' method was found for '{receiver.ResultType}'");
            return new Undef(PrimType.Void);
        }

        return compilation.Builder.CreateCall(method, ConvertToParameter(receiver, method.ParamSig[0].Type, compilation),
            count);
    }

    // `group element by key`: `GroupBy(key, element)` over the stream. Each group is an IGrouping of the key and the elements,
    // and the query's result is the sequence of those groups.
    private static Value CallGroupOperator(Value receiver, QueryExpression query, TypeDesc streamElement,
        GroupClause group, BodyCompilation compilation, IReadOnlyList<(string Name, TypeDesc Type)> bindings)
    {
        var keyType = TypeOfQueryBody(group.Key, streamElement, query, compilation, bindings);
        var elementType = TypeOfQueryBody(group.Element, streamElement, query, compilation, bindings);
        if (keyType is null || elementType is null)
        {
            query.AddError("The key and the element of a group could not be inferred");
            return new Undef(PrimType.Void);
        }

        var keyDelegate = FuncOf(streamElement, keyType, compilation);
        var elementDelegate = FuncOf(streamElement, elementType, compilation);
        if (keyDelegate is null || elementDelegate is null)
        {
            query.AddError("The group could not be bound to its selectors");
            return new Undef(PrimType.Void);
        }

        // GroupBy(source, keySelector, elementSelector) binds TSource, TKey and TElement. The other three-parameter overload
        // takes a result selector, whose third parameter is a two-parameter delegate, so it is not taken here.
        var operands = new[] { receiver.ResultType, keyDelegate, elementDelegate };
        var method = ExtensionMethods.NamedInScope("GroupBy", query)
            .Where(candidate => candidate.ParamSig.Count == 3 && TakesOneValueDelegate(candidate)
                && TakesOneValueDelegateAt(candidate, 2))
            .Select(candidate => GenericInference.SpecializeForArguments(candidate, operands))
            .FirstOrDefault(candidate => candidate is not null);
        if (method is null)
        {
            query.AddError($"No 'GroupBy' method was found for '{receiver.ResultType}'");
            return new Undef(PrimType.Void);
        }

        var parameterName = bindings.Count > 1 ? "$tuple" : query.Variable;
        var keyLambda = CompileLambda(query, [parameterName], group.Key, isStatic: false, compilation, keyDelegate,
            bindings.Count > 1 ? bindings : null);
        var elementLambda = CompileLambda(query, [parameterName], group.Element, isStatic: false, compilation,
            elementDelegate, bindings.Count > 1 ? bindings : null);

        return compilation.Builder.CreateCall(method, ConvertToParameter(receiver, method.ParamSig[0].Type, compilation),
            keyLambda, elementLambda);
    }

    // `join name in source on outer equals inner`: `Join(inner, outerKey, innerKey, result)` over the stream so far. The
    // outer key reads the bindings so far, the inner key reads the inner element, and the result is the tuple of the
    // bindings with the inner element added. The inner source is the one the join reads from.
    private static (Value Call, TypeDesc Element)? CallJoinOperator(Value outer, QueryExpression query,
        List<(string Name, TypeDesc Type)> bindings, JoinClause join, BodyCompilation compilation)
    {
        var source = CreateValue(join.Source, compilation);
        var innerElement = ElementTypeOf(source.ResultType) ?? ElementFromInstanceMethod(source.ResultType, "Join");
        if (innerElement is null)
        {
            query.AddError("A join needs a source with a known element type, such as an array or a sequence");
            return null;
        }

        var outerElement = bindings.Count == 1
            ? bindings[0].Type
            : TupleOf(bindings.Select(binding => binding.Type).ToList(), compilation);
        if (outerElement is null)
        {
            query.AddError("A query can bind at most 8 variables");
            return null;
        }

        var keyOuter = TypeOfQueryBody(join.OuterKey, outerElement, query, compilation, bindings);
        var keyInner = TypeOfQueryBody(join.InnerKey, innerElement, query, compilation,
            [(join.Variable.Name, innerElement)]);
        if (keyOuter is null || keyInner is null)
        {
            query.AddError("The keys of a join could not be inferred");
            return null;
        }

        // A group join binds the variable to the sequence of the matches of each outer element, as in C#.
        var boundElement = join.Into is null ? innerElement : SequenceOf(innerElement, compilation);
        if (boundElement is null)
        {
            query.AddError("The matches of a group join could not be typed");
            return null;
        }

        // The group join binds the name after `into`, so the join variable is not visible after it, as in C#.
        var boundName = join.Into?.Name ?? join.Variable.Name;
        var resultBindings = new List<(string Name, TypeDesc Type)>(bindings) { (boundName, boundElement) };
        var resultElement = TupleOf(resultBindings.Select(binding => binding.Type).ToList(), compilation);
        if (resultElement is null)
        {
            query.AddError("A query can bind at most 8 variables");
            return null;
        }

        var outerKeyDelegate = FuncOf(outerElement, keyOuter, compilation);
        var innerKeyDelegate = FuncOf(innerElement, keyInner, compilation);
        var resultDelegate = FuncFor2(outerElement, boundElement, resultElement, compilation);
        if (outerKeyDelegate is null || innerKeyDelegate is null || resultDelegate is null)
        {
            query.AddError("The join could not be bound to its selectors");
            return null;
        }

        // Join binds TOuter, TInner, TKey and TResult, so every delegate and both sequences are operands of the call.
        // A group join is GroupJoin, which takes the same five arguments.
        var operands = new[] { outer.ResultType, source.ResultType, outerKeyDelegate, innerKeyDelegate, resultDelegate };
        var methodName = join.Into is null ? "Join" : "GroupJoin";
        var method = ExtensionMethods.NamedInScope(methodName, query)
            .Where(candidate => candidate.ParamSig.Count == 5)
            .Select(candidate => GenericInference.SpecializeForArguments(candidate, operands))
            .FirstOrDefault(candidate => candidate is not null);
        if (method is null)
        {
            query.AddError($"No '{methodName}' method was found for '{outer.ResultType}'");
            return null;
        }

        var outerKeyLambda = CompileLambda(query, [PrimaryJoinName(bindings, query)], join.OuterKey, isStatic: false,
            compilation, outerKeyDelegate, bindings.Count > 1 ? bindings : null);
        var innerKeyLambda = CompileLambda(join, [join.Variable.Name], join.InnerKey, isStatic: false, compilation,
            innerKeyDelegate);
        // The result is the tuple of the bindings so far and the inner element, read by name from the lambda's scope.
        var resultBody = new TupleLiteral(resultBindings.Select(binding => (AstNode)new Identifier(binding.Name)).ToList())
        {
            Span = join.Span
        };
        var resultLambda = CompileLambda(join, [PrimaryJoinName(bindings, query), boundName], resultBody,
            isStatic: false, compilation, resultDelegate, bindings.Count > 1 ? bindings : null);

        var call = compilation.Builder.CreateCall(method, ConvertToParameter(outer, method.ParamSig[0].Type, compilation),
            ConvertToParameter(source, method.ParamSig[1].Type, compilation), outerKeyLambda, innerKeyLambda, resultLambda);
        return (call, boundElement);
    }

    // `IEnumerable<T>` of an element type: the sequence of the matches a group join binds.
    private static TypeDesc? SequenceOf(TypeDesc element, BodyCompilation compilation)
    {
        var definition = compilation.Driver.Compilation.Module.Resolver.Import(typeof(IEnumerable<>));
        return definition.GetSpec(ImmutableArray.Create(element));
    }

    // `from name in source` after the first one: `SelectMany(outer => source, (outer, name) => (outer, name))` over the stream so
    // far. The source reads the bindings so far, and the result is the tuple of the bindings with the new element added.
    private static (Value Call, TypeDesc Element)? CallNestedFromOperator(Value outer, QueryExpression query,
        List<(string Name, TypeDesc Type)> bindings, NestedFromClause nested, BodyCompilation compilation)
    {
        var outerElement = bindings.Count == 1
            ? bindings[0].Type
            : TupleOf(bindings.Select(binding => binding.Type).ToList(), compilation);
        if (outerElement is null)
        {
            query.AddError("A query can bind at most 8 variables");
            return null;
        }

        // The source reads the bindings so far and the names of the function, so it is typed with the bindings in scope and
        // with the function's own scope, where its locals and parameters are.
        var sourceType = TypeOfNestedSource(nested.Source, compilation, bindings);
        var innerElement = sourceType is null ? null : ElementTypeOf(sourceType);
        if (innerElement is null)
        {
            query.AddError("A nested 'from' needs a source with a known element type, such as an array or a sequence");
            return null;
        }

        var resultBindings = new List<(string Name, TypeDesc Type)>(bindings) { (nested.Variable.Name, innerElement) };
        var resultElement = TupleOf(resultBindings.Select(binding => binding.Type).ToList(), compilation);
        if (resultElement is null)
        {
            query.AddError("A query can bind at most 8 variables");
            return null;
        }

        // SelectMany takes a selector that returns IEnumerable<U>, so the source's type is viewed as that sequence. An array
        // is a sequence of its element type, so it converts to the same IEnumerable<U> the overload expects.
        var sequence = SequenceOf(innerElement, compilation);
        var sourceDelegate = sequence is null ? null : FuncOf(outerElement, sequence, compilation);
        var resultDelegate = FuncFor2(outerElement, innerElement, resultElement, compilation);
        if (sourceDelegate is null || resultDelegate is null)
        {
            query.AddError("The nested 'from' could not be bound to its selectors");
            return null;
        }

        var operands = new[] { outer.ResultType, sourceDelegate, resultDelegate };
        var method = ExtensionMethods.NamedInScope("SelectMany", query)
            .Where(candidate => candidate.ParamSig.Count == 3 && TakesOneValueDelegateAt(candidate, 1))
            .Select(candidate => GenericInference.SpecializeForArguments(candidate, operands))
            .FirstOrDefault(candidate => candidate is not null);
        if (method is null)
        {
            query.AddError($"No 'SelectMany' method was found for '{outer.ResultType}'");
            return null;
        }

        var sourceLambda = CompileLambda(query, [PrimaryJoinName(bindings, query)], nested.Source, isStatic: false, compilation,
            sourceDelegate, bindings.Count > 1 ? bindings : null);

        // The result is the tuple of the bindings so far and the new element, read by name from the lambda's scope.
        var resultBody = new TupleLiteral(resultBindings.Select(binding => (AstNode)new Identifier(binding.Name)).ToList())
        {
            Span = nested.Span
        };
        var resultLambda = CompileLambda(nested, [PrimaryJoinName(bindings, query), nested.Variable.Name], resultBody,
            isStatic: false, compilation, resultDelegate, bindings.Count > 1 ? bindings : null);

        var call = compilation.Builder.CreateCall(method, ConvertToParameter(outer, method.ParamSig[0].Type, compilation),
            sourceLambda, resultLambda);
        return (call, innerElement);
    }

    // The name of the outer stream's parameter in a join lambda: the query variable, or the tuple of the bindings.
    private static string PrimaryJoinName(IReadOnlyList<(string Name, TypeDesc Type)> bindings, QueryExpression query) =>
        bindings.Count > 1 ? "$tuple" : query.Variable;

    // `Func<A, B, R>` for a two-parameter lambda, such as the result selector of a join.
    private static TypeDesc? FuncFor2(TypeDesc first, TypeDesc second, TypeDesc result, BodyCompilation compilation)
    {
        var definition = compilation.Driver.Compilation.Module.Resolver.Import(typeof(Func<,,>));
        return definition.GetSpec(ImmutableArray.Create(first, second, result));
    }

    // `let name = value`: a Select whose body is a new tuple of every binding so far, followed by the value of the clause.
    // The body reads the earlier bindings from the tuple it is given, so the value sees them as ordinary variables.
    private static Value CallLetOperator(Value receiver, QueryExpression query,
        List<(string Name, TypeDesc Type)> bindings, LetClause let, BodyCompilation compilation)
    {
        var previous = bindings.Take(bindings.Count - 1).ToList();
        var previousElement = previous.Count == 1
            ? previous[0].Type
            : TupleOf(previous.Select(binding => binding.Type).ToList(), compilation);
        if (previousElement is null)
        {
            query.AddError("A query can bind at most 8 variables");
            return new Undef(PrimType.Void);
        }

        // The result of the clause is the tuple of every binding, including this one. Its element type is that tuple.
        var resultElement = TupleOf(bindings.Select(binding => binding.Type).ToList(), compilation);
        if (resultElement is null)
        {
            query.AddError("A query can bind at most 8 variables");
            return new Undef(PrimType.Void);
        }

        return CallQueryOperator("Select", receiver, query, previousElement, let.Value, compilation, previous,
            letBindings: previous, resultElement: resultElement);
    }

    // The current value of each binding, read from the variable of the lambda's scope.
    private static List<Value> LoadBindings(IReadOnlyList<(string Name, TypeDesc Type)> bindings, BodyCompilation compilation)
    {
        var values = new List<Value>();
        foreach (var (name, _) in bindings)
        {
            values.Add(CreateValue(new Identifier(name), compilation));
        }

        return values;
    }

    // The tuple of every binding so far plus the value of the `let`. Each earlier binding is read from its variable, which
    // holds the value it had when the lambda started, and the value of the clause is the last item.
    private static Value BuildLetTuple(IReadOnlyList<Value> previousValues, Value value,
        BodyCompilation compilation, TypeDesc returnType)
    {
        var items = new List<Value>(previousValues) { value };

        var tupleType = returnType as TypeDefOrSpec
            ?? throw new InvalidOperationException("A let needs a tuple as its result type");
        var constructor = tupleType.FindMethod(".ctor");
        return compilation.Builder.CreateNewObj(constructor!, [.. items]);
    }

    // The item at an index of a ValueTuple value: the `ItemN` field, counted from 1.
    internal static Value TupleItemOf(Value tuple, int index, TypeDesc type, IRBuilder builder)
    {
        var field = FindFieldInHierarchy((TypeDefOrSpec)tuple.ResultType, $"Item{index + 1}");
        return builder.CreateFieldLoad(field!, tuple);
    }

    // The ValueTuple of the given element types: 1 to 7 items, with the element as the first item when there is one.
    private static TypeDesc? TupleOf(IReadOnlyList<TypeDesc> items, BodyCompilation compilation) =>
        items.Count == 1 ? items[0] : GetTupleType(items, compilation);

    // Whether the delegate of a LINQ operator takes one value, as a query lambda does. The indexed overloads take two, and
    // a query over them would bind the wrong delegate.
    private static bool TakesOneValueDelegate(MethodDesc method) => TakesOneValueDelegateAt(method, 1);

    // Whether the delegate parameter at an index of a LINQ operator takes one value.
    private static bool TakesOneValueDelegateAt(MethodDesc method, int index)
    {
        // Only a delegate has an Invoke method to read, so other parameter types, such as IEqualityComparer, are not taken.
        if (method.ParamSig[index].Type is not TypeDefOrSpec delegateType || !IsDelegateClass(delegateType))
        {
            return false;
        }

        var invoke = delegateType.FindMethod("Invoke");
        return invoke is { ParamSig.Count: 2 };
    }

    // The element of a query source that is not a sequence: the parameter of the delegate that the instance method `name`
    // takes, such as `Func<T, bool>` of `Where`. The method's signature gives the element without a sequence type.
    private static TypeDesc? ElementFromInstanceMethod(TypeDesc type, string name)
    {
        if (type is not TypeDefOrSpec declared)
        {
            return null;
        }

        var method = declared.Methods.FirstOrDefault(m => m.Name == name && !m.IsStatic && m.ParamSig.Count == 2);
        if (method is null || method.ParamSig[1].Type is not TypeDefOrSpec delegateType)
        {
            return null;
        }

        var invoke = delegateType.FindMethod("Invoke");
        return invoke is { ParamSig.Count: 2 } ? invoke.ParamSig[1].Type : null;
    }

    // The element type of a sequence: the T of an array, of an ImmutableArray<T>, or of an IEnumerable<T>.
    private static TypeDesc? ElementTypeOf(TypeDesc sequence)
    {
        if (sequence is ArrayType array)
        {
            return array.ElemType;
        }

        if (ConversionRules.IsImmutableArray(sequence, out var immutableElement))
        {
            return immutableElement;
        }

        return sequence is TypeSpec { GenericParams.Count: 1 } spec ? spec.GenericParams[0] : null;
    }

    // Calls `name(variable => body)` on the receiver, with the lambda bound to the element type.
    private static Value CallQueryOperator(string name, Value receiver, QueryExpression query, TypeDesc element,
        AstNode body, BodyCompilation compilation, IReadOnlyList<(string Name, TypeDesc Type)>? bindings = null,
        IReadOnlyList<(string Name, TypeDesc Type)>? letBindings = null, TypeDesc? resultElement = null)
    {
        // The lambda is a Func<element, result>. Where's result is bool; Select's result is the type of the body, typed with
        // the variable in scope and no code emitted. A let's result is the tuple of its bindings.
        var resultType = name is "Where" or "Any" or "All" or "TakeWhile" or "SkipWhile" ? PrimType.Bool
            : resultElement ?? TypeOfQueryBody(body, element, query, compilation, bindings);
        var delegateType = FuncOf(element, resultType, compilation);
        if (delegateType is null)
        {
            query.AddError($"The result of '{name}' could not be inferred");
            return new Undef(PrimType.Void);
        }

        // The receiver binds TSource and the delegate binds TResult, so both operands are needed to specialise the method.
        // An instance method of the receiver's own type is tried first, as in C#, then the extension methods in scope.
        var operands = new[] { receiver.ResultType, delegateType };
        var instance = receiver.ResultType is TypeDefOrSpec declared
            ? declared.Methods.Where(candidate => candidate.Name == name && !candidate.IsStatic && candidate.ParamSig.Count == 2)
            : [];
        var method = instance.Select(candidate => GenericInference.SpecializeForArguments(candidate, operands))
            .FirstOrDefault(candidate => candidate is not null)
            ?? ExtensionMethods.NamedInScope(name, query)
                .Where(candidate => candidate.ParamSig.Count == 2 && TakesOneValueDelegate(candidate))
                .Select(candidate => GenericInference.SpecializeForArguments(candidate, operands))
                .FirstOrDefault(candidate => candidate is not null);

        if (method is null)
        {
            query.AddError($"No '{name}' method was found for '{receiver.ResultType}'");
            return new Undef(PrimType.Void);
        }

        // After a `let` the parameter is the tuple of the bindings, under a name of its own, so the query variable is not
        // bound twice in the lambda: once as the tuple and once as its own item.
        var parameterName = bindings is { Count: > 1 } ? "$tuple" : query.Variable;
        var lambdaValue = CompileLambda(query, [parameterName], body, isStatic: false, compilation, delegateType,
            bindings, letBindings);
        return compilation.Builder.CreateCall(method, ConvertToParameter(receiver, method.ParamSig[0].Type, compilation),
            lambdaValue);
    }

    // The type of a query body, typed with the variable in scope. The variable is an ordinary parameter of a scratch
    // scope, so nothing is emitted into the method being compiled.
    private static TypeDesc? TypeOfQueryBody(AstNode body, TypeDesc element, QueryExpression query,
        BodyCompilation compilation, IReadOnlyList<(string Name, TypeDesc Type)>? bindings = null)
    {
        var scope = new Scope(compilation.Scope.Root);
        var names = bindings ?? [(query.Variable, element)];
        foreach (var (name, type) in names)
        {
            scope.Add(new VariableScopeItem
            {
                Name = name,
                Slot = compilation.Method.Body!.CreateVar(type, name),
                IsMutable = false
            });
        }
        var scratch = new BodyCompilation(compilation.Driver, compilation.Method, compilation.Builder, scope);
        return TypeOf(body, scratch);
    }

    // The type of the source of a nested `from`. The scope is the function's own, so its locals and parameters are visible,
    // and the bindings of the query are added on top, as the variables that the source may read.
    private static TypeDesc? TypeOfNestedSource(AstNode source, BodyCompilation compilation,
        IReadOnlyList<(string Name, TypeDesc Type)> bindings)
    {
        var scope = new Scope(compilation.Scope);
        foreach (var (name, type) in bindings)
        {
            scope.Add(new VariableScopeItem
            {
                Name = name,
                Slot = compilation.Method.Body!.CreateVar(type, name),
                IsMutable = false
            });
        }

        var scratch = new BodyCompilation(compilation.Driver, compilation.Method, compilation.Builder, scope);

        // An array literal is typed from its first element alone. Compiling the whole literal into a scratch block leaves
        // its temporaries behind in the method, so the literal is not compiled just to learn its type.
        // The sequence of the element type is what SelectMany takes, so it is built directly from that type.
        if (source is CollectionExpression { Elements: var elements } && elements.FirstOrDefault() is { } first)
        {
            var elementType = TypeOf(first, scratch);
            return elementType.Kind == PrimType.Void.Kind ? null : SequenceOf(elementType, compilation);
        }

        return TypeOf(source, scratch);
    }

    // `Func<T, R>` for a lambda of one parameter. Without a known result type the delegate is left to be inferred.
    private static TypeDesc? FuncOf(TypeDesc parameter, TypeDesc? result, BodyCompilation compilation)
    {
        if (result is null)
        {
            return null;
        }

        var definition = compilation.Driver.Compilation.Module.Resolver.Import(typeof(Func<,>));
        return definition.GetSpec(ImmutableArray.Create(parameter, result));
    }

    private static Value CreateLambda(LambdaExpression lambda, BodyCompilation compilation, TypeDesc? expected)
    {
        // An expected Expression<TDelegate> receives the lambda as a tree, which is built, not compiled to a delegate.
        if (expected is TypeSpec { Definition.Namespace: "System.Linq.Expressions", Definition.Name: "Expression`1" } tree
            && tree.GenericParams.Count == 1 && tree.GenericParams[0] is TypeDefOrSpec delegateType
            && IsDelegateClass(delegateType))
        {
            return ExpressionTreeLowering.Lower(lambda, compilation, delegateType);
        }

        // Without a target type the delegate type is inferred from the parameter types and the type of the body.
        if (expected is null && InferDelegateType(lambda, compilation) is { } inferred)
        {
            expected = inferred;
        }

        return CompileLambda(lambda, lambda.Parameters.Select(parameter => parameter.Name).ToList(), lambda.Body,
            lambda.IsStatic, compilation, expected);
    }

    // The lambda's parameters and body are given directly, so a body can be compiled without a lambda node in the tree.
    private static Value CompileLambda(AstNode owner, IReadOnlyList<string> parameterNames, AstNode body, bool isStatic,
        BodyCompilation compilation, TypeDesc? expected, IReadOnlyList<(string Name, TypeDesc Type)>? tupleBindings = null,
        IReadOnlyList<(string Name, TypeDesc Type)>? letBindings = null)
    {
        if (expected is not TypeDefOrSpec delegateType || !IsDelegateClass(delegateType))
        {
            owner.AddError("A lambda needs a delegate type to bind to, such as Func<...> or Action");
            return new Undef(PrimType.Void);
        }

        var invoke = delegateType.FindMethod("Invoke");
        if (invoke is null)
        {
            owner.AddError("The delegate type has no Invoke method");
            return new Undef(PrimType.Void);
        }

        var globals = compilation.Method.Definition.DeclaringType;
        var returnType = invoke.ReturnType;

        // Invoke is an instance method, so its signature starts with the receiver `this`. The lambda's parameters are the
        // ones after it.
        var parameters = invoke.ParamSig.Skip(1).Select((param, index) =>
            new ParamDef(new TypeSig(param.Type), parameterNames.ElementAtOrDefault(index) ?? $"arg{index}"))
            .ToArray();

        // A lambda that captures variables keeps them in a closure object of its own, one field per variable. A lambda that
        // captures nothing needs no object, so its method is a static method of the module's shared closure type.
        var captures = LambdaCaptures.Find(body, compilation.Scope, parameterNames);
        if (isStatic && captures.Count > 0)
        {
            owner.AddError($"A static lambda cannot capture the variable '{captures[0].Name}' of the enclosing function");
            return new Undef(PrimType.Void);
        }

        TypeDef? closure = null;
        var fields = new List<FieldDef>();
        if (captures.Count > 0)
        {
            closure = globals.Module.CreateType(globals.Namespace, $"<closure>{NextLambdaIndex()}",
                TypeAttributes.Public | TypeAttributes.Sealed | TypeAttributes.Class,
                globals.Module.Resolver.SysTypes.Object);
            // A boxed variable is captured as its box, so the field has the slot's type; an unboxed one keeps its value type.
            fields = captures.Select(variable => closure.CreateField(variable.Name, new TypeSig(variable.Slot.Type),
                FieldAttributes.Public)).ToList();

            // A parameterless constructor that calls the constructor of object, so the closure is a valid object.
            var closureCtor = closure.CreateMethod(".ctor", new TypeSig(PrimType.Void),
                [new ParamDef(new TypeSig(closure), "this")],
                MethodAttributes.Public | MethodAttributes.SpecialName | MethodAttributes.RTSpecialName);
            closureCtor.Body = new Cilica.IR.MethodBody(closureCtor);
            var ctorBuilder = new IRBuilder(closureCtor.Body.CreateBlock());
            ctorBuilder.CreateCall(compilation.Driver.Compilation.Module.Resolver.SysTypes.Object.FindMethod(".ctor")!,
                closureCtor.Body.Args[0]);
            ctorBuilder.CreateReturn();
            closureCtor.ILBody = ILGenerator.GenerateCode(closureCtor.Body);
        }

        // An instance method of the closure takes `this` first, so the lambda's own parameters come after it. A static
        // method of the shared type has no `this`, so its parameters start at the first argument.
        var first = closure is null ? 0 : 1;
        var withThis = new List<ParamDef>();
        if (closure is not null)
        {
            withThis.Add(new ParamDef(new TypeSig(closure), "this"));
        }

        withThis.AddRange(parameters);
        var method = (closure ?? SharedClosureType(globals)).CreateMethod($"<lambda>{NextLambdaIndex()}",
            new TypeSig(returnType), [.. withThis],
            closure is null ? MethodAttributes.Public | MethodAttributes.Static : MethodAttributes.Public);
        method.Body = new Cilica.IR.MethodBody(method);
        Mappings.SynthesizedOrigins[method] = compilation.Method;

        var builder = new IRBuilder(method.Body.CreateBlock());
        var scope = new Scope(compilation.Scope.Root);
        for (var index = 0; index < parameters.Length; index++)
        {
            scope.Add(new ParameterScopeItem
            {
                Name = parameters[index].Name,
                Arg = method.Body.Args[first + index],
                Parameter = method.Params[index]
            });
        }

        // Each bound name of a query is an item of the tuple parameter, read when the lambda starts, so the body sees it as a
        // variable of its own.
        // A single binding is the parameter itself, so it needs no tuple. Several bindings are the items of the tuple.
        if (tupleBindings is { Count: > 1 } bindingsOfTuple)
        {
            var tuple = method.Body.Args[first];
            for (var index = 0; index < bindingsOfTuple.Count; index++)
            {
                var (name, type) = bindingsOfTuple[index];
                var slot = method.Body.CreateVar(type, name);
                var item = TupleItemOf(tuple, index, type, builder);
                builder.CreateStore(slot, item);
                scope.Add(new VariableScopeItem { Name = name, Slot = slot, IsMutable = false });
            }
        }

        // Each captured variable is read from its field, so the body sees it as a variable of its own.
        for (var index = 0; index < captures.Count; index++)
        {
            var captured = captures[index];
            var slot = method.Body.CreateVar(captured.Slot.Type, captured.Name);
            builder.CreateStore(slot, builder.CreateFieldLoad(fields[index], method.Body.Args[0]));
            // A boxed capture writes to the shared box, so it takes the mutability of the outer variable. An unboxed capture
            // would only change the closure's own copy, so it stays read-only.
            scope.Add(new VariableScopeItem
            {
                Name = captured.Name,
                Slot = slot,
                BoxField = captured.BoxField,
                IsMutable = captured.BoxField is not null && captured.IsMutable
            });
        }

        // A `let` in this body that a nested lambda reads is boxed as well, so the body gets its own set of names.
        var inner = new BodyCompilation(compilation.Driver, method, builder, scope)
        {
            CapturedNames = LambdaCaptures.NamesReadByLambdas(body, compilation.Driver.TreeCallees),
            RootScope = scope,
            SourceName = compilation.SourceName,
            SourceText = compilation.SourceText
        };

        // A block body runs its statements; a void delegate then returns with nothing. An expression body is the value.
        if (body is Block block)
        {
            var sequencePoints = DebugLocations.SequencePointsFor(compilation.Driver, method,
                compilation.SourceName, compilation.SourceText);
            BodyCompilation.ListenWithLocation(inner, block);
            if (!BodyCompilation.IsTerminated(builder.Block))
            {
                builder.Emit(returnType.Kind == PrimType.Void.Kind
                    ? new ReturnInst()
                    : new ReturnInst(builder.CreateDefaultOf(returnType)));
            }

            method.ILBody = ILGenerator.GenerateCode(method.Body, sequencePoints);
            sequencePoints?.BuildAndReplace();
            if (sequencePoints is not null)
                DebugLocations.AttachLocalScopes(method);
            return CreateDelegateValue(compilation, closure, fields, captures, method, delegateType);
        }

        // A `let` keeps every binding so far and adds its value: the result is the tuple of those, built from the variables
        // in scope, so the clauses after it read them by name. The bindings are loaded first, in the block of the body.
        var previousValues = letBindings is null ? null : LoadBindings(letBindings, inner);
        var result = CreateValue(body, inner, expected: returnType);
        if (previousValues is not null)
        {
            result = BuildLetTuple(previousValues, result, inner, returnType);
        }

        if (returnType.Kind != PrimType.Void.Kind)
        {
            builder.Emit(new ReturnInst(ConvertTo(result, returnType, inner)));
        }
        else
        {
            builder.Emit(new ReturnInst());
        }

        method.ILBody = ILGenerator.GenerateCode(method.Body);
        return CreateDelegateValue(compilation, closure, fields, captures, method, delegateType);
    }

    // The closure object is created here, the fields are filled from the captured variables, and the delegate is bound to
    // the object: ldftn on the method, then newobj on the constructor that takes the object and the pointer. A lambda
    // without a closure is a static method, so its delegate has no target and is bound to null.
    private static Value CreateDelegateValue(BodyCompilation compilation, TypeDef? closure, List<FieldDef> fields,
        List<VariableScopeItem> captures, MethodDef method, TypeDefOrSpec delegateType)
    {
        Value target = ConstNull.Create();
        if (closure is not null)
        {
            var instance = compilation.Builder.CreateNewObj(closure.FindMethod(".ctor")!, []);
            foreach (var (field, captured) in fields.Zip(captures))
            {
                compilation.Builder.CreateFieldStore(field, instance, ConvertTo(
                    compilation.Builder.CreateLoad(captured.Slot), captured.Slot.Type, compilation));
            }

            target = instance;
        }

        var pointer = compilation.Builder.Emit(new FuncAddrInst(method, null!, null!));
        var constructor = delegateType.FindMethod(".ctor");
        return compilation.Builder.CreateNewObj(constructor!, target, pointer);
    }

    // The shared closure type of a namespace. It holds the lambdas of the module that capture nothing, as static methods,
    // and is created with the first of them. Its name is derived from the module, so it is not written in the source.
    private static TypeDef SharedClosureType(TypeDef globals)
    {
        var module = globals.Module;
        var name = $"{module.AsmName.Name}Closures";
        if (module.FindType(globals.Namespace, name, includeExports: false, throwIfNotFound: false) is TypeDef existing)
        {
            return existing;
        }

        return module.CreateType(globals.Namespace, name,
            TypeAttributes.Public | TypeAttributes.Sealed | TypeAttributes.Abstract | TypeAttributes.Class,
            module.Resolver.SysTypes.Object);
    }

    // The delegate type a lambda without a target gets: Func<params..., result> for a body with a value, Action<params...>
    // for a body without one. The result type comes from the body, typed with the lambda's parameters in scope and with
    // no code emitted. Null when the parameter types are not written or the arity has no generic delegate.
    private static TypeDefOrSpec? InferDelegateType(LambdaExpression lambda, BodyCompilation compilation)
    {
        // A block body has no single expression to type, so its delegate type must come from the target.
        if (lambda.Body is Block)
        {
            return null;
        }

        var parameters = lambda.Parameters.ToList();
        var parameterTypes = new List<TypeDesc>();
        foreach (var parameter in parameters)
        {
            if (parameter.Type is null)
            {
                return null;
            }

            var resolved = TryGetTypeFromNode(parameter.Type, compilation.Method.Definition.DeclaringType, lambda, lambda,
                compilation.Method.GenericParams);
            if (resolved is null)
            {
                return null;
            }

            parameterTypes.Add(resolved);
        }

        // The body is typed with its parameters and with the variables it reads from the enclosing function, which are
        // in scope there, so a captured variable gives the type its body needs.
        var scope = new Scope(compilation.Scope.Root);
        foreach (var captured in LambdaCaptures.Find(lambda, compilation.Scope))
        {
            scope.Add(captured);
        }

        for (var index = 0; index < parameters.Count; index++)
        {
            scope.Add(new VariableScopeItem
            {
                Name = parameters[index].Name,
                Slot = compilation.Method.Body!.CreateVar(parameterTypes[index], parameters[index].Name)
            });
        }

        var inner = compilation with { Scope = scope };
        var resultType = TypeOf(lambda.Body, inner);
        var resolver = compilation.Driver.Compilation.Module.Resolver;
        var resultIsVoid = resultType == PrimType.Void;

        var arguments = resultIsVoid ? parameterTypes : [.. parameterTypes, resultType];
        var genericName = resultIsVoid ? "Action" : "Func";
        var definition = resolver.FindType($"System.{genericName}`{arguments.Count}") as TypeDef;
        return definition is null ? null : definition.GetSpec(arguments.ToImmutableArray());
    }

    // A delegate type derives from System.MulticastDelegate, which is how the runtime defines every delegate.
    // The `Func<T>` of an `Expression<Func<T>>`, the type that takes an ordinary expression as a tree; otherwise null.
    public static TypeSpec? ValueTreeDelegate(TypeDesc? type) =>
        type is TypeSpec { Definition.Namespace: "System.Linq.Expressions", Definition.Name: "Expression`1" } tree
        && tree.GenericParams[0] is TypeSpec { Definition.Namespace: "System", Definition.Name: "Func`1" } func
            ? func
            : null;

    // The names a call uses for those of the methods that take a tree of a value.
    public static IEnumerable<string> TreeCalleeNames(IEnumerable<MethodDesc> methods) => methods
        .Where(method => method.ParamSig.Any(parameter => ValueTreeDelegate(parameter.Type) is not null))
        .Select(method => TreeCalleeKey(method.Name == ".ctor" ? "new" : method.Name, method.ParamSig.Count));

    // The key of a call with the given name and argument count, as the tree callee set stores it.
    public static string TreeCalleeKey(string name, int arity) => name + "/" + arity;

    // Whether the node already stands for a tree, which is passed on unchanged.
    public static bool IsBuiltTree(AstNode node, BodyCompilation compilation) =>
        node is not (LiteralNode or CollectionExpression or DefaultLiteral or NoneLiteral)
        && TypeOf(node, compilation) is TypeDefOrSpec { Namespace: "System.Linq.Expressions" };

    public static bool IsDelegateClass(TypeDesc type)
    {
        for (var current = type.BaseType; current is not null; current = current.BaseType)
        {
            if (current is TypeDefOrSpec { Namespace: "System", Name: "MulticastDelegate" })
                return true;
        }

        return false;
    }

    private static int _lambdaCounter;

    private static int NextLambdaIndex() => Interlocked.Increment(ref _lambdaCounter);

    // A typed macro in value position: its body runs at compile time with the argument types, and the chosen
    // expansion is compiled in place of the call.
    private static Value CreateTypedMacroValue(MacroCallExpression call, BodyCompilation compilation)
    {
        var expander = compilation.Driver.Macros;
        if (expander is null)
        {
            call.AddError($"Macro '{call.Callee.Name}' cannot be expanded: no macro table is available");
            return new Undef(PrimType.Void);
        }

        // The parameter names come from the macro declaration. Each argument's type is read without emitting its code,
        // because the expansion compiles the argument again where it is used.
        var argumentTypes = new Dictionary<string, MacroTypeInfo>();
        var arguments = call.Arguments.ToList();
        var names = expander.ParameterNames(call.Callee.Name);
        for (var i = 0; i < arguments.Count && i < names.Count; i++)
        {
            argumentTypes[names[i]] = MacroTypeContext.From(TypeOf(arguments[i], compilation));
        }

        var errorsBefore = compilation.Driver.Messages.Count;
        var expansion = expander.ExpandTypedBody(call, argumentTypes);
        if (expansion is not { Count: 1 })
        {
            // The expander already reported a rejected argument; otherwise no branch matched these types.
            if (compilation.Driver.Messages.Count == errorsBefore)
            {
                call.AddError($"Macro '{call.Callee.Name}' has no expression for these argument types");
            }

            return new Undef(PrimType.Void);
        }

        return CreateValue(expansion[0], compilation);
    }

    // `#typeof(x)`: the type of the argument at compile time, as a string constant. The argument is compiled once,
    // only to learn its type.
    private static Value CreateTypeOfMacro(MacroCallExpression call, BodyCompilation compilation)
    {
        if (call.ArgumentSources.Count != 1)
        {
            call.AddError("typeof expects exactly one argument");
            return new Undef(PrimType.Void);
        }

        return CompileTimeString(TypeOf(call.Arguments.Single(), compilation).Name);
    }

    // The type of an expression, without its code in the method: the expression is compiled into a block that is
    // removed afterwards, so its calls and other effects never run.
    public static TypeDesc TypeOf(AstNode expression, BodyCompilation compilation)
    {
        // A literal or a local has no effects, so its value can be created directly without emitting anything.
        if (expression is LiteralNode literal)
        {
            return LiteralType(literal.Value, compilation);
        }

        if (expression is SuperExpression superExpression)
        {
            var baseType = BaseTypeForSuper(superExpression, compilation, reportError: false);
            return baseType is null ? PrimType.Void : baseType;
        }

        if (expression is SelfExpression && IsExtensionBody(compilation))
        {
            return TypeOf(new Identifier("self"), compilation);
        }

        if (expression is SelfExpression)
        {
            if (!compilation.CanUseSelf)
            {
                return PrimType.Void;
            }

            var receiver = compilation.SelfValue;
            return receiver.ResultType is ByrefType byRef ? byRef.ElemType : receiver.ResultType;
        }

        if (expression is Identifier id && compilation.Scope.TryGet<ScopeItem>(id.Name, out var item))
        {
            switch (item)
            {
                case VariableScopeItem variable:
                    return variable.Type;
                case ParameterScopeItem parameter:
                    return parameter.Arg.ResultType;
            }
        }

        // A conditional has branches, which a scratch block cannot hold: its branch blocks would stay in the method
        // without a terminator. Its type is the type of its `whenTrue` value, which is what TernaryResultType reads.
        if (expression is TernaryExpression ternary)
        {
            return TernaryResultType(ternary, compilation);
        }

        var scratch = compilation.Builder.Method.CreateBlock();
        try
        {
            var scratchBuilder = new IRBuilder(scratch);
            var scratchCompilation = compilation with { Builder = scratchBuilder };
            var value = CreateValue(expression, scratchCompilation);
            if (value is Instruction { Block: null } instruction)
            {
                scratchBuilder.Emit(instruction);
            }

            return value.ResultType;
        }
        finally
        {
            scratch.Remove();
        }
    }

    // The type of a literal value: the shared primitive names give the type, so a `decimal` literal gets its runtime
    // type as well, which is not a Cilica constant of its own. A value without a primitive name keeps the type of the
    // constant `CreateLiteral` builds for it.
    private static TypeDesc LiteralType(object? value, BodyCompilation compilation)
    {
        var name = PrimitiveTypeNames.NameOfValue(value);
        if (name is not null
            && TypeDeducer.TryGetPrimitiveType(name, compilation.Driver.Compilation.Module.Resolver, out var type))
        {
            return type!;
        }

        return CreateLiteral(value).ResultType;
    }

    private sealed record CollectionTarget(TypeDefOrSpec Type, MethodDesc Constructor, List<MethodDesc> AddMethods);

    private static bool IsSingleValueAdd(MethodDesc method) => method.ParamSig.Count == 2;

    // A collection literal whose target type is a concrete collection with a parameterless constructor and an `Add`
    // method creates that collection instead of an array. Interfaces such as IEnumerable<T> keep producing an array.
    private static bool TryGetCollectionTarget(TypeDesc? expected, out CollectionTarget target)
    {
        target = null!;
        if (expected is not TypeDefOrSpec declared || declared.IsInterface)
        {
            return false;
        }

        var constructor = declared.Methods.FirstOrDefault(method =>
            method.IsConstructor && !method.IsStatic && method.ParamSig.Count == 1);
        if (constructor is null)
        {
            return false;
        }

        var addMethods = Utils.InstanceMethods(declared)
            .Where(method => method.Name == "Add" && !method.IsStatic && method.IsPublic
                && method.ParamSig.Count is 2 or 3)
            .ToList();
        if (addMethods.Count == 0)
        {
            return false;
        }

        target = new CollectionTarget(declared, constructor, addMethods);
        return true;
    }

    private static Value CreateCollectionLiteral(CollectionExpression collection, BodyCompilation compilation,
        TypeDesc? expected)
    {
        if (TryGetCollectionTarget(expected, out var target))
        {
            return CreateTargetCollectionLiteral(collection, compilation, target);
        }

        return CreateArrayLiteral(collection, compilation, expected);
    }

    private static Value CreateTargetCollectionLiteral(CollectionExpression collection, BodyCompilation compilation,
        CollectionTarget target)
    {
        var builder = compilation.Builder;
        var scope = compilation.Method.Body!;
        var entries = collection.Elements.ToList();
        var declared = target.Type;
        var singleValueAdds = target.AddMethods.Where(IsSingleValueAdd).ToList();
        var pairAdds = target.AddMethods.Where(method => method.ParamSig.Count == 3).ToList();
        var collectionSlot = scope.CreateVar(declared, Utils.GenerateIdentifier());
        builder.CreateStore(collectionSlot, builder.CreateNewObj(target.Constructor, []));

        void EmitAdd(MethodDesc method, Value[] arguments)
        {
            Emitted(CallOn(compilation, method, collectionSlot, arguments), compilation);
        }

        Value CompilePairPart(AstNode node, TypeDesc targetType, string part)
        {
            var value = CreateValue(node, compilation, expected: targetType);
            if (value is Undef || value.ResultType is null)
            {
                return new Undef(PrimType.Void);
            }

            if (!ImplicitTypeCastTable.CanAssignTo(value.ResultType, targetType))
            {
                node.AddError(
                    $"The {part} of type '{value.ResultType.Name}' cannot be added to '{declared.Name}'; '{targetType.Name}' is expected");
                return new Undef(PrimType.Void);
            }

            return ConvertTo(value, targetType, compilation);
        }

        foreach (var entry in entries)
        {
            if (entry is SpreadExpression spread)
            {
                if (singleValueAdds.Count == 0)
                {
                    spread.AddError(
                        $"Cannot spread into the collection type '{declared.Name}'; its Add method takes a key and a value");
                    return new Undef(PrimType.Void);
                }

                var spreadAdd = SelectSpreadAdd(singleValueAdds, spread, compilation);
                var elementType = spreadAdd.ParamSig[1].Type;
                if (!EmitSpreadEntries(spread, elementType, $"'{declared.Name}'", value => EmitAdd(spreadAdd, [value]),
                        compilation))
                {
                    return new Undef(PrimType.Void);
                }

                continue;
            }

            if (entry is TupleLiteral tuple && tuple.Elements.Count() == 2 && pairAdds.Count > 0)
            {
                var pairAdd = SelectPairAdd(pairAdds, tuple, compilation);
                var keyType = pairAdd.ParamSig[1].Type;
                var valueType = pairAdd.ParamSig[2].Type;
                var pair = tuple.Elements.ToList();

                var key = CompilePairPart(pair[0], keyType, "key");
                if (key is Undef)
                {
                    return new Undef(PrimType.Void);
                }

                var value = CompilePairPart(pair[1], valueType, "value");
                if (value is Undef)
                {
                    return new Undef(PrimType.Void);
                }

                EmitAdd(pairAdd, [key, value]);
                continue;
            }

            if (singleValueAdds.Count == 0)
            {
                entry.AddError(
                    $"The collection type '{declared.Name}' needs entries like (key, value) for its Add method");
                return new Undef(PrimType.Void);
            }

            var singleAdd = SelectSingleValueAdd(singleValueAdds, entry, compilation);
            var singleElementType = singleAdd.ParamSig[1].Type;
            var singleValue = CreateValue(entry, compilation, expected: singleElementType);
            if (singleValue is Undef || singleValue.ResultType is null)
            {
                return new Undef(PrimType.Void);
            }

            if (!ImplicitTypeCastTable.CanAssignTo(singleValue.ResultType, singleElementType))
            {
                entry.AddError(
                    $"A value of type '{singleValue.ResultType.Name}' cannot be added to '{declared.Name}'; '{singleElementType.Name}' is expected");
                return new Undef(PrimType.Void);
            }

            EmitAdd(singleAdd, [ConvertTo(singleValue, singleElementType, compilation)]);
        }

        return builder.CreateLoad(collectionSlot);
    }

    // A type may offer several Add overloads. The entry's type picks the one that accepts it, with an exact match
    // preferred over one that only converts, just like a normal method call.
    private static MethodDesc SelectSingleValueAdd(List<MethodDesc> candidates, AstNode entry, BodyCompilation compilation)
    {
        if (candidates.Count == 1)
        {
            return candidates[0];
        }

        if (entry is CollectionExpression)
        {
            return candidates.FirstOrDefault(method => TryGetCollectionTarget(method.ParamSig[1].Type, out _)
                || ExpectedArrayElementType(method.ParamSig[1].Type) is not null) ?? candidates[0];
        }

        if (entry is DefaultLiteral)
        {
            return candidates[0];
        }

        var entryType = TypeOf(entry, compilation);
        if (entryType.Kind == PrimType.Void.Kind)
        {
            return candidates[0];
        }

        var applicable = candidates
            .Where(method => ImplicitTypeCastTable.CanAssignTo(entryType, method.ParamSig[1].Type))
            .ToList();
        return OverloadPicker.PickExactFirst(applicable, method => method.ParamSig[1].Type == entryType)
            ?? candidates[0];
    }

    private static MethodDesc SelectPairAdd(List<MethodDesc> candidates, TupleLiteral tuple,
        BodyCompilation compilation)
    {
        if (candidates.Count == 1)
        {
            return candidates[0];
        }

        var parts = tuple.Elements.ToList();
        if (parts.Any(part => part is CollectionExpression or DefaultLiteral))
        {
            return candidates[0];
        }

        var keyType = TypeOf(parts[0], compilation);
        var valueType = TypeOf(parts[1], compilation);
        if (keyType.Kind == PrimType.Void.Kind || valueType.Kind == PrimType.Void.Kind)
        {
            return candidates[0];
        }

        var applicable = candidates
            .Where(method => ImplicitTypeCastTable.CanAssignTo(keyType, method.ParamSig[1].Type)
                && ImplicitTypeCastTable.CanAssignTo(valueType, method.ParamSig[2].Type))
            .ToList();
        return OverloadPicker.PickExactFirst(applicable, method =>
                method.ParamSig[1].Type == keyType && method.ParamSig[2].Type == valueType)
            ?? candidates[0];
    }

    private static MethodDesc SelectSpreadAdd(List<MethodDesc> candidates, SpreadExpression spread,
        BodyCompilation compilation)
    {
        if (candidates.Count == 1 || !TryInferSpreadElementType(spread, compilation, out var elementType))
        {
            return candidates[0];
        }

        var applicable = candidates
            .Where(method => ImplicitTypeCastTable.CanAssignTo(elementType, method.ParamSig[1].Type))
            .ToList();
        return OverloadPicker.PickExactFirst(applicable, method => method.ParamSig[1].Type == elementType)
            ?? candidates[0];
    }

    // `[a, b, ..seq, c]`: every entry is evaluated left to right and appended to a growable array. A spread source is
    // evaluated once, enumerated completely, and its enumerator is disposed even when an exception leaves the loop.
    private static Value CreateArrayLiteral(CollectionExpression collection, BodyCompilation compilation,
        TypeDesc? expected)
    {
        var builder = compilation.Builder;
        var scope = compilation.Method.Body!;
        var entries = collection.Elements.ToList();

        // An empty `[]` for a mutable CLR array is the shared Array.Empty<T>(), so it allocates nothing.
        if (entries.Count == 0 && expected is ArrayType emptyTarget)
        {
            var arrayHelpers = builder.Resolver.Import(typeof(Array));
            var empty = arrayHelpers.Methods.First(method => method.Name == "Empty" && method.GenericParams.Count == 1);
            return Emitted(builder.CreateCall(empty.GetSpec(ImmutableArray.Create(emptyTarget.ElemType)), []), compilation);
        }

        var elemType = ExpectedArrayElementType(expected);
        if (elemType is null)
        {
            if (entries.Count == 0)
            {
                collection.AddError("An empty array literal needs a type to be created");
                return new Undef(PrimType.Void);
            }

            var inferred = new List<TypeDesc>();
            foreach (var entry in entries)
            {
                if (entry is SpreadExpression spread)
                {
                    if (!TryInferSpreadElementType(spread, compilation, out var spreadElement))
                    {
                        return new Undef(PrimType.Void);
                    }

                    inferred.Add(spreadElement);
                    continue;
                }

                var errorsBefore = compilation.Driver.Messages.Count;
                var type = TypeOf(entry, compilation);
                if (type is null || type.Kind == PrimType.Void.Kind)
                {
                    if (compilation.Driver.Messages.Count == errorsBefore)
                    {
                        collection.AddError(
                            "Could not infer the element type of the array literal; add an explicit type");
                    }

                    return new Undef(PrimType.Void);
                }

                inferred.Add(type);
            }

            elemType = inferred[0];
            if (inferred.Any(type => type != elemType))
            {
                collection.AddError("All elements of an array literal must have the same type");
                return new Undef(PrimType.Void);
            }
        }

        var arraySlot = scope.CreateVar(elemType.CreateArray(), Utils.GenerateIdentifier());
        var countSlot = scope.CreateVar(PrimType.Int32, Utils.GenerateIdentifier());
        var capacitySlot = scope.CreateVar(PrimType.Int32, Utils.GenerateIdentifier());
        var indexSlot = scope.CreateVar(PrimType.Int32, Utils.GenerateIdentifier());
        var valueSlot = scope.CreateVar(elemType, Utils.GenerateIdentifier());
        var grownSlot = scope.CreateVar(elemType.CreateArray(), Utils.GenerateIdentifier());

        builder.CreateStore(arraySlot, builder.CreateNewArray(elemType, ConstInt.CreateI(4)));
        builder.CreateStore(capacitySlot, ConstInt.CreateI(4));
        builder.CreateStore(countSlot, ConstInt.CreateI(0));

        void AppendValue(Value value)
        {
            builder.CreateStore(valueSlot, value);

            var check = builder.Method.CreateBlock();
            check.SetName("array_append_check");
            var grow = builder.Method.CreateBlock();
            grow.SetName("array_append_grow");
            var store = builder.Method.CreateBlock();
            store.SetName("array_append_store");
            var done = builder.Method.CreateBlock();
            done.SetName("array_append_done");

            builder.Block.SetBranch(check);

            builder.SetPosition(check);
            var hasRoom = builder.CreateCmp(CompareOp.Slt, builder.CreateLoad(countSlot),
                builder.CreateLoad(capacitySlot));
            check.SetBranch(new BranchInst(hasRoom, store, grow));

            builder.SetPosition(grow);
            var newCapacity = builder.CreateMul(builder.CreateLoad(capacitySlot), ConstInt.CreateI(2));
            builder.CreateStore(grownSlot, builder.CreateNewArray(elemType, newCapacity));
            builder.CreateStore(capacitySlot, newCapacity);
            builder.CreateStore(indexSlot, ConstInt.CreateI(0));

            var copyCond = builder.Method.CreateBlock();
            copyCond.SetName("array_grow_cond");
            var copyBody = builder.Method.CreateBlock();
            copyBody.SetName("array_grow_body");
            var copyDone = builder.Method.CreateBlock();
            copyDone.SetName("array_grow_done");
            builder.Block.SetBranch(copyCond);

            builder.SetPosition(copyCond);
            var copyMore = builder.CreateCmp(CompareOp.Slt, builder.CreateLoad(indexSlot),
                builder.CreateLoad(countSlot));
            copyCond.SetBranch(new BranchInst(copyMore, copyBody, copyDone));

            builder.SetPosition(copyBody);
            var previous = builder.CreateArrayLoad(builder.CreateLoad(arraySlot), builder.CreateLoad(indexSlot),
                elemType, false);
            builder.CreateArrayStore(builder.CreateLoad(grownSlot), builder.CreateLoad(indexSlot), previous, elemType,
                false);
            builder.CreateStore(indexSlot, builder.CreateAdd(builder.CreateLoad(indexSlot), ConstInt.CreateI(1)));
            builder.Block.SetBranch(copyCond);

            builder.SetPosition(copyDone);
            builder.CreateStore(arraySlot, builder.CreateLoad(grownSlot));
            builder.Block.SetBranch(store);

            builder.SetPosition(store);
            builder.CreateArrayStore(builder.CreateLoad(arraySlot), builder.CreateLoad(countSlot),
                builder.CreateLoad(valueSlot), elemType, false);
            builder.CreateStore(countSlot, builder.CreateAdd(builder.CreateLoad(countSlot), ConstInt.CreateI(1)));
            builder.Block.SetBranch(done);

            builder.SetPosition(done);
        }

        foreach (var entry in entries)
        {
            if (entry is SpreadExpression spread)
            {
                if (!EmitSpreadEntries(spread, elemType, $"an array of '{elemType.Name}'", AppendValue, compilation))
                {
                    return new Undef(PrimType.Void);
                }

                continue;
            }

            var value = CreateValue(entry, compilation, expected: elemType);
            if (value is Undef || value.ResultType is null)
            {
                return new Undef(PrimType.Void);
            }

            if (!ImplicitTypeCastTable.CanAssignTo(value.ResultType, elemType))
            {
                collection.AddError("All elements of an array literal must have the same type");
                return new Undef(PrimType.Void);
            }

            AppendValue(ConvertTo(value, elemType, compilation));
        }

        var resultSlot = scope.CreateVar(elemType.CreateArray(), Utils.GenerateIdentifier());
        builder.CreateStore(resultSlot, builder.CreateNewArray(elemType, builder.CreateLoad(countSlot)));
        builder.CreateStore(indexSlot, ConstInt.CreateI(0));

        var resultCond = builder.Method.CreateBlock();
        resultCond.SetName("array_result_cond");
        var resultBody = builder.Method.CreateBlock();
        resultBody.SetName("array_result_body");
        var resultDone = builder.Method.CreateBlock();
        resultDone.SetName("array_result_done");

        builder.Block.SetBranch(resultCond);

        builder.SetPosition(resultCond);
        var resultMore = builder.CreateCmp(CompareOp.Slt, builder.CreateLoad(indexSlot), builder.CreateLoad(countSlot));
        resultCond.SetBranch(new BranchInst(resultMore, resultBody, resultDone));

        builder.SetPosition(resultBody);
        var resultValue = builder.CreateArrayLoad(builder.CreateLoad(arraySlot), builder.CreateLoad(indexSlot),
            elemType, false);
        builder.CreateArrayStore(builder.CreateLoad(resultSlot), builder.CreateLoad(indexSlot), resultValue, elemType,
            false);
        builder.CreateStore(indexSlot, builder.CreateAdd(builder.CreateLoad(indexSlot), ConstInt.CreateI(1)));
        builder.Block.SetBranch(resultCond);

        builder.SetPosition(resultDone);
        return ArrayExpressionResult(builder.CreateLoad(resultSlot), elemType, expected, compilation);
    }

    // Emits the loop of a spread entry and hands every converted element to `append`. The source is evaluated once,
    // enumerated completely, and its enumerator is disposed even when an exception leaves the loop.
    private static bool EmitSpreadEntries(SpreadExpression spread, TypeDesc elemType, string destination,
        Action<Value> append, BodyCompilation compilation)
    {
        var builder = compilation.Builder;
        var scope = compilation.Method.Body!;

        var source = CreateValue(spread.Source, compilation);
        if (source is Undef || source.ResultType is null)
        {
            return false;
        }

        var sourceType = source.ResultType;
        TypeDesc sourceElement;
        if (sourceType is ArrayType sourceArray)
        {
            sourceElement = sourceArray.ElemType;
        }
        else if (sourceType is MDArrayType)
        {
            spread.AddError(
                "Cannot spread a multidimensional array; spread needs a one-dimensional array or IEnumerable<T>");
            return false;
        }
        else if (!TryGetSequenceElementType(sourceType, out sourceElement, out var sourceError))
        {
            spread.AddError(sourceError);
            return false;
        }

        if (!ImplicitTypeCastTable.CanAssignTo(sourceElement, elemType))
        {
            spread.AddError(
                $"A spread source with elements of type '{sourceElement.Name}' cannot be added to {destination}");
            return false;
        }

        var getEnumerator = FindSpreadGetEnumerator(sourceType, compilation);
        if (getEnumerator is null)
        {
            spread.AddError($"'{sourceType.Name}' cannot be spread because it has no GetEnumerator method");
            return false;
        }

        var enumeratorType = getEnumerator.ReturnType;
        var moveNext = SpreadInterfaceMethod(enumeratorType, "MoveNext");
        var current = SpreadInterfaceMethod(enumeratorType, "get_Current");
        if (moveNext is null || current is null)
        {
            spread.AddError($"The enumerator of '{sourceType.Name}' has no MoveNext or Current");
            return false;
        }

        var dispose = SpreadInterfaceMethod(enumeratorType, "Dispose");
        var collectionSlot = scope.CreateVar(sourceType, Utils.GenerateIdentifier());
        var enumeratorSlot = scope.CreateVar(enumeratorType, Utils.GenerateIdentifier());

        builder.CreateStore(collectionSlot, source);
        builder.CreateStore(enumeratorSlot, CallOn(compilation, getEnumerator, collectionSlot));

        var after = builder.Method.CreateBlock();
        after.SetName("spread_after");
        var finallyHandler = builder.Method.CreateBlock();
        finallyHandler.SetName("spread_finally");
        var protectedBlock = builder.Method.CreateBlock();
        protectedBlock.SetName("spread_try");
        var cond = builder.Method.CreateBlock();
        cond.SetName("spread_cond");
        var body = builder.Method.CreateBlock();
        body.SetName("spread_body");
        var exit = builder.Method.CreateBlock();
        exit.SetName("spread_exit");

        builder.Block.SetBranch(protectedBlock);
        builder.SetPosition(protectedBlock);
        builder.Emit(new GuardInst(GuardKind.Finally, finallyHandler, null!, null!));
        builder.Block.SetBranch(cond);

        builder.SetPosition(cond);
        var more = CallOn(compilation, moveNext, enumeratorSlot);
        cond.SetBranch(new BranchInst(more, body, exit));

        builder.SetPosition(body);
        var element = ConvertTo(CallOn(compilation, current, enumeratorSlot), elemType, compilation);
        append(element);
        builder.Block.SetBranch(cond);

        builder.SetPosition(exit);
        builder.Emit(new LeaveInst(after));

        builder.SetPosition(finallyHandler);
        if (dispose is not null)
        {
            Emitted(CallOn(compilation, dispose, enumeratorSlot), compilation);
        }

        builder.Emit(new ResumeInst(new HashSet<BasicBlock> { after }, null!));
        builder.SetPosition(after);
        return true;
    }

    private static TypeDesc? ExpectedArrayElementType(TypeDesc? expected)
    {
        if (expected is ArrayType array)
        {
            return array.ElemType;
        }

        if (ConversionRules.IsImmutableArray(expected, out var immutableElement))
        {
            return immutableElement;
        }

        if (expected is TypeDefOrSpec declared && declared.GenericParams.Count == 1)
        {
            var definition = declared is TypeSpec spec ? spec.Definition : (TypeDef)declared;
            if (ImplicitTypeCastTable.IsArraySequence(definition))
            {
                return declared.GenericParams[0];
            }
        }

        return null;
    }

    private static bool TryInferSpreadElementType(SpreadExpression spread, BodyCompilation compilation,
        out TypeDesc element)
    {
        element = null!;

        TypeDesc? sourceType;
        // A range expression builds blocks of its own, so its result type is derived from the bound instead of
        // compiling a throwaway probe.
        if (spread.Source is BinaryOperatorExpression { Operator: ".." or "..<" } range)
        {
            var boundType = TypeOf(range.Left, compilation);
            if (boundType is null || boundType.Kind == PrimType.Void.Kind)
            {
                return false;
            }

            sourceType = boundType.CreateArray();
        }
        else
        {
            sourceType = TypeOf(spread.Source, compilation);
        }

        if (sourceType is null || sourceType.Kind == PrimType.Void.Kind)
        {
            return false;
        }

        if (sourceType is MDArrayType)
        {
            spread.AddError(
                "Cannot spread a multidimensional array; spread needs a one-dimensional array or IEnumerable<T>");
            return false;
        }

        if (sourceType is ArrayType array)
        {
            element = array.ElemType;
            return true;
        }

        if (ConversionRules.IsImmutableArray(sourceType, out element))
        {
            return true;
        }

        if (!TryGetSequenceElementType(sourceType, out element, out var error))
        {
            spread.AddError(error);
            return false;
        }

        return true;
    }

    private static bool TryGetSequenceElementType(TypeDesc type, out TypeDesc element, out string error)
    {
        element = null!;
        error = string.Empty;

        if (ConversionRules.IsImmutableArray(type, out element))
        {
            return true;
        }

        var hasSync = TryFindSequenceElement(type, "IEnumerable`1", out var syncElement,
            new HashSet<TypeDesc>(ReferenceEqualityComparer.Instance));
        if (hasSync)
        {
            element = syncElement;
            return true;
        }

        var hasAsync = TryFindSequenceElement(type, "IAsyncEnumerable`1", out _,
            new HashSet<TypeDesc>(ReferenceEqualityComparer.Instance));
        if (hasAsync)
        {
            error = "Cannot spread an asynchronous sequence; spread needs a one-dimensional array or IEnumerable<T>";
            return false;
        }

        error = $"Cannot spread a value of type '{type.Name}'; spread needs a one-dimensional array or IEnumerable<T>";
        return false;
    }

    private static bool TryFindSequenceElement(TypeDesc type, string interfaceName, out TypeDesc element,
        HashSet<TypeDesc> visited)
    {
        element = null!;
        if (type is not TypeDefOrSpec declared || !visited.Add(declared))
        {
            return false;
        }

        if (declared.Namespace == "System.Collections.Generic" && declared.Name == interfaceName
            && declared.GenericParams.Count == 1)
        {
            element = declared.GenericParams[0];
            return true;
        }

        foreach (var item in declared.Interfaces)
        {
            if (TryFindSequenceElement(item, interfaceName, out element, visited))
            {
                return true;
            }
        }

        return declared.BaseType is { } baseType
               && TryFindSequenceElement(baseType, interfaceName, out element, visited);
    }

    private static MethodDesc? FindSpreadGetEnumerator(TypeDesc collectionType, BodyCompilation compilation)
    {
        if (collectionType is ArrayType array)
        {
            var definition = compilation.Driver.Compilation.Module.Resolver.Import(typeof(IEnumerable<>));
            var enumerable = definition?.GetSpec([array.ElemType]);
            return enumerable is null ? null : SpreadInterfaceMethod(enumerable, "GetEnumerator");
        }

        return SpreadInterfaceMethod(collectionType, "GetEnumerator");
    }

    private static Value CallOn(BodyCompilation compilation, MethodDesc method, Value slot, params Value[] args)
    {
        var receiver = method.DeclaringType.IsValueType ? slot : compilation.Builder.CreateLoad(slot);
        Value[] arguments = [receiver, .. args];
        return method.DeclaringType.IsInterface || method.Attribs.HasFlag(MethodAttributes.Virtual)
            ? compilation.Builder.CreateCallVirt(method, arguments)
            : compilation.Builder.CreateCall(method, arguments);
    }

    private static MethodDesc? SpreadInterfaceMethod(TypeDesc type, string name)
    {
        return Utils.InstanceMethods(type)
                   .FirstOrDefault(m => TypeNameSyntax.LastSegment(m.Name) == name && Utils.AcceptsArgumentCount(m, 0, 1))
               ?? type.Interfaces.Select(i => SpreadInterfaceMethod(i, name)).FirstOrDefault(m => m is not null);
    }

    // `arr[i] = value` and `arr[i, j] = value` write one element, mirroring the read in CreateArrayAccess.
    public static void EmitArrayElementStore(IndexExpression index, Value value, BodyCompilation compilation)
    {
        var array = CreateValue(index.Array, compilation);
        EmitArrayElementStore(index, array, value, compilation);
    }

    // `instance.Member[i] = value` and `super.Member[i] = value`: the member is read through its field or getter, and
    // the element is stored into the array or the indexer of that value.
    public static void EmitMemberElementStore(BinaryOperatorExpression member, IndexExpression element, AstNode valueNode,
        BodyCompilation compilation)
    {
        if (element.Array is not Identifier elementMember)
        {
            element.AddError("Expected a member name before the index");
            return;
        }

        var memberValue = member.Left is SuperExpression
            ? CreateSuperMemberAccess(member, elementMember, compilation)
            : CreateMemberAccess(member, CreateValue(member.Left, compilation), elementMember, compilation);

        EmitArrayElementStore(element, memberValue, CreateValue(valueNode, compilation), compilation, member);
    }

    // The store into an already evaluated array or indexer receiver.
    public static void EmitArrayElementStore(IndexExpression index, Value array, Value value,
        BodyCompilation compilation, AstNode? receiverNode = null)
    {
        var indices = index.Indices.Select(i => IndexValue(i, array, receiverNode ?? index.Array, compilation)).ToList();

        if (array.ResultType is MDArrayType md)
        {
            if (indices.Count != md.Rank)
            {
                index.AddError($"Expected {md.Rank} indices for this array, got {indices.Count}");
                return;
            }

            var setter = md.Methods.Single(m => m.Name == "Set");
            compilation.Builder.CreateCall(setter, [array, .. indices, value]);
            return;
        }

        // `ptr[i] = value` on a pointer, as in C#: the element is stored at the pointer's address plus `i` elements.
        if (array.ResultType is PointerType pointerType)
        {
            if (indices.Count != 1)
            {
                index.AddError($"Expected 1 index for this pointer, got {indices.Count}");
                return;
            }

            var address = PointerElementAddress(array, indices[0], pointerType, compilation);
            compilation.Builder.CreateStore(address, ConvertTo(value, pointerType.ElemType, compilation),
                pointerType.ElemType, PointerFlags.None);
            return;
        }

        if (array.ResultType is not ArrayType arrayType)
        {
            if (ConversionRules.IsImmutableArray(array.ResultType, out _))
            {
                index.AddError(
                    "Cannot assign to an element of an immutable array; declare the array as 'mut T[]' to make it mutable");
                return;
            }

            // A user type may overload the index operator like C#: a set_Item indexer takes the indices and the value.
            // The receiver and the value are two more parameters than the indices.
            var indexer = FindIndexer(array.ResultType, "set_Item", indices.Count + 2, index, compilation);
            if (indexer is null)
            {
                // An indexer that returns a reference (such as `Span<T>`'s) has no setter: the element is stored
                // through the reference that `get_Item` returns, as C# does.
                var reference = FindIndexer(array.ResultType, "get_Item", indices.Count + 1, index, compilation);
                if (reference is null || reference.ReturnType is not ByrefType byref)
                {
                    index.AddError("Indexing requires an array or a type with an indexer");
                    return;
                }

                var receiver = TagRules.IsValueType(array.ResultType) && array.ResultType is not ByrefType
                    ? ReceiverStorage(array, receiverNode ?? index.Array, compilation)
                    : array;
                var target = compilation.Builder.CreateCall(reference, [receiver, .. indices]);
                compilation.Builder.CreateStore(target, ConvertTo(value, byref.ElemType, compilation), byref.ElemType,
                    PointerFlags.None);
                return;
            }

            if (!Mutability.EnsureMutatingReceiver(receiverNode ?? index.Array, array.ResultType, indexer,
                    compilation, index))
            {
                return;
            }

            if (TagRules.IsValueType(array.ResultType) && array.ResultType is not ByrefType)
            {
                array = ReceiverStorage(array, receiverNode ?? index.Array, compilation);
            }

            compilation.Builder.CreateCall(indexer, [array, .. indices, value]);
            return;
        }

        if (indices.Count != 1)
        {
            index.AddError($"Expected 1 index for this array, got {indices.Count}");
            return;
        }

        compilation.Builder.CreateArrayStore(array, indices[0], ConvertTo(value, arrayType.ElemType, compilation),
            arrayType.ElemType, false);
    }

    // Finds the indexer method on a user type. get_Item takes the indices; set_Item takes the indices and the value.
    private static MethodDesc? FindIndexer(TypeDesc type, string name, int parameterCount, IndexExpression index,
        BodyCompilation compilation)
    {
        // A primitive has no members; a declared or generic type carries them. ParamSig counts the receiver of an
        // instance method, so the caller's count includes it.
        if (type is not TypeDefOrSpec declared)
        {
            return null;
        }

        var indexer = declared.Methods.FirstOrDefault(m => m.Name == name && m.ParamSig.Count == parameterCount);
        if (indexer is MethodDefOrSpec found)
        {
            Mappings.IndexerUses.TryAdd((Mappings.OriginOf(compilation.Method), found.Definition), index);
        }

        return indexer;
    }

    // The value of one index. `^n` in an index position is `Length - n`, so `^1` is the last element. An array reads
    // its length from the IR; any other type reads it from its `Length` or `Count` property, and the indexer receives
    // the resulting ordinary index.
    private static Value IndexValue(AstNode node, Value array, AstNode receiverNode, BodyCompilation compilation)
    {
        if (node is not UnaryOperatorExpression { Operator: "^", Kind: UnaryOperatorKind.Prefix } fromEnd)
        {
            return CreateValue(node, compilation);
        }

        // `^0` would name the position one past the last element, which no index can read.
        if (fromEnd.Operand is LiteralNode { Value: 0 or 0L or 0u or 0UL })
        {
            fromEnd.AddError("`^0` is not a valid index: the last element is `^1`");
            return ConstInt.CreateI(0);
        }

        // `^n` is a `System.Index` counted from the end, as in C#: `new Index(n, fromEnd: true)`.
        var offset = CreateValue(fromEnd.Operand, compilation);

        // A string has no indexer that takes an `Index`, so its position is `Length - n`, as for an array.
        if (array.ResultType == PrimType.String)
        {
            return compilation.Builder.CreateSub(SequenceLength(array, receiverNode, compilation), offset);
        }
        var indexType = compilation.Builder.Resolver.Import(typeof(System.Index));
        var constructor = indexType.Methods.Single(m => m.Name == ".ctor" && m.ParamSig.Count == 3);
        var created = compilation.Builder.CreateNewObj(constructor, [offset, ConstInt.Create(PrimType.Bool, 1)]);

        // An array, or an immutable array, has no indexer that takes an `Index`, so its position is resolved against
        // its length here with `Index.GetOffset`.
        var isPlainArray = array.ResultType is ArrayType;
        var isImmutable = ConversionRules.IsImmutableArray(array.ResultType, out _);
        if (isPlainArray || isImmutable)
        {
            var length = isPlainArray
                ? compilation.Builder.CreateArrayLen(array)
                : CallLengthOf(array, receiverNode, compilation);
            Value lengthInt = length.ResultType == PrimType.Int32
                ? length
                : compilation.Builder.Emit(new ConvertInst(length, PrimType.Int32));
            var getOffset = indexType.Methods.Single(m => m.Name == "GetOffset" && m.ParamSig.Count == 2);
            var stored = compilation.Method.Body!.CreateVar(indexType, GenerateIdentifier());
            compilation.Builder.CreateStore(stored, created);
            return compilation.Builder.CreateCall(getOffset, [stored, lengthInt]);
        }

        // A user type whose indexer takes an `int` gets `Length - n`, as C# does. An indexer that takes an `Index`
        // gets the value itself.
        var takesIndex = array.ResultType is TypeDefOrSpec receiverType
                         && receiverType.Methods.Any(m => m.Name == "get_Item" && m.ParamSig.Count == 2
                                                          && IsSystemIndex(m.ParamSig[1].Type));
        if (takesIndex)
        {
            return created;
        }

        var customLength = CallLengthOf(array, receiverNode, compilation);
        return compilation.Builder.CreateSub(customLength, offset);
    }

    // `obj[a..b]` on a user type: the bounds become `Index` values, the `Range` is built from them, and the type's
    // `get_Item` taking a `System.Range` is called. A type without such an indexer is an error.
    private static Value CreateRangeIndexer(BinaryOperatorExpression range, Value receiver, TypeDefOrSpec receiverType,
        AstNode receiverNode, IndexExpression index, BodyCompilation compilation)
    {
        var rangeIndexer = receiverType.Methods.FirstOrDefault(m => m.Name == "get_Item" && m.ParamSig.Count == 2
            && IsSystemRange(m.ParamSig[1].Type));
        if (rangeIndexer is null)
        {
            range.AddError("Range access (`a..b`) requires an indexer that takes a `System.Range`");
            return new Undef(PrimType.Void);
        }

        var builder = compilation.Builder;
        var indexType = builder.Resolver.Import(typeof(System.Index));
        var indexCtor = indexType.Methods.Single(m => m.Name == ".ctor" && m.ParamSig.Count == 3);
        var rangeType = builder.Resolver.Import(typeof(System.Range));
        var rangeCtor = rangeType.Methods.Single(m => m.Name == ".ctor" && m.ParamSig.Count == 3);

        var start = RangeBoundIndex(range.Left, indexType, indexCtor, compilation);
        var end = RangeBoundIndex(range.Right, indexType, indexCtor, compilation);
        var built = builder.CreateNewObj(rangeCtor, [start, end]);

        if (!Mutability.EnsureMutatingReceiver(receiverNode, receiver.ResultType, rangeIndexer, compilation, index))
        {
            return new Undef(PrimType.Void);
        }

        var receiverValue = TagRules.IsValueType(receiver.ResultType) && receiver.ResultType is not ByrefType
            ? ReceiverStorage(receiver, receiverNode, compilation)
            : receiver;
        return builder.CreateCall(rangeIndexer, [receiverValue, built]);
    }

    // One bound of a range as a `System.Index`: `^n` counts from the end, any other value counts from the start.
    private static Value RangeBoundIndex(AstNode node, TypeDesc indexType, MethodDesc constructor, BodyCompilation compilation)
    {
        var fromEnd = node is UnaryOperatorExpression { Operator: "^", Kind: UnaryOperatorKind.Prefix };
        var operand = fromEnd ? ((UnaryOperatorExpression)node).Operand : node;
        var value = ConvertTo(CreateValue(operand, compilation), PrimType.Int32, compilation);
        return compilation.Builder.CreateNewObj(constructor, [value, ConstInt.Create(PrimType.Bool, fromEnd ? 1 : 0)]);
    }

    // Whether a type is `System.Range`.
    private static bool IsSystemRange(TypeDesc type) => type switch
    {
        TypeSpec { Definition: { } definition } => definition.Namespace == "System" && definition.Name == "Range",
        TypeDef definition => definition.Namespace == "System" && definition.Name == "Range",
        _ => false
    };

    // Whether a type is `System.Index`, which is a struct and so may appear as a definition or as a reference to it.
    private static bool IsSystemIndex(TypeDesc type) => type switch
    {
        TypeSpec { Definition: { } definition } => definition.Namespace == "System" && definition.Name == "Index",
        TypeDef definition => definition.Namespace == "System" && definition.Name == "Index",
        _ => false
    };

    // The `Length` of an immutable array, read through its `Length` property.
    private static Value CallLengthOf(Value array, AstNode receiverNode, BodyCompilation compilation)
    {
        var getter = ((TypeDefOrSpec)array.ResultType).Methods.Single(m => m.Name == "get_Length" && m.ParamSig.Count == 1);
        var receiver = TagRules.IsValueType(array.ResultType) && array.ResultType is not ByrefType
            ? ReceiverStorage(array, receiverNode, compilation)
            : array;
        return compilation.Builder.CreateCall(getter, [receiver]);
    }

    // `values[a..b]` and `values[a..<b]`: a part of an array, an immutable array or a string. A `^n` bound counts from
    // the end, so `values[1..^1]` leaves out the first and the last element.
    private static Value CreateSlice(BinaryOperatorExpression range, Value sequence, AstNode receiverNode,
        BodyCompilation compilation)
    {
        var builder = compilation.Builder;
        var scope = compilation.Method.Body!;
        var lengthVar = scope.CreateVar(PrimType.Int32, GenerateIdentifier());
        builder.CreateStore(lengthVar, SequenceLength(sequence, receiverNode, compilation));
        var length = builder.CreateLoad(lengthVar);

        var startVar = scope.CreateVar(PrimType.Int32, GenerateIdentifier());
        builder.CreateStore(startVar, SliceBound(range.Left, length, compilation));

        // As in C#, the end is exclusive in an index position for both `..` and `..<`: `1..^1` stops before the last
        // element.
        var endVar = scope.CreateVar(PrimType.Int32, GenerateIdentifier());
        builder.CreateStore(endVar, SliceBound(range.Right, length, compilation));

        var countVar = scope.CreateVar(PrimType.Int32, GenerateIdentifier());
        builder.CreateStore(countVar, builder.CreateSub(builder.CreateLoad(endVar), builder.CreateLoad(startVar)));

        // A slice must start inside the sequence, end inside it too, and not end before it starts.
        var outside = builder.CreateCmp(CompareOp.Slt, builder.CreateLoad(startVar), ConstInt.CreateI(0));
        var pastEnd = builder.CreateCmp(CompareOp.Sgt, builder.CreateLoad(endVar), length);
        var backwards = builder.CreateCmp(CompareOp.Slt, builder.CreateLoad(countVar), ConstInt.CreateI(0));
        var invalid = builder.CreateOr(builder.CreateOr(outside, pastEnd), backwards);
        builder.ForkIf(invalid, (irBuilder, _) =>
        {
            // A bad slice bound is an index error, the same exception an ordinary out-of-range index throws.
            var type = compilation.Driver.ModuleResolver.Import(typeof(IndexOutOfRangeException));
            var ctor = type.FindMethod(".ctor", new MethodSig(PrimType.Void, []));
            var exception = irBuilder.CreateNewObj(ctor!);
            irBuilder.Emit(new ThrowInst(exception));
        });

        var start = builder.CreateLoad(startVar);
        var count = builder.CreateLoad(countVar);

        if (sequence.ResultType == PrimType.String)
        {
            var stringType = builder.Resolver.Import(typeof(string));
            var substring = stringType.Methods.Single(m => m.Name == "Substring" && m.ParamSig.Count == 3);
            return Emitted(builder.CreateCall(substring, [sequence, start, count]), compilation);
        }

        if (ConversionRules.IsImmutableArray(sequence.ResultType, out _))
        {
            var slice = ((TypeDefOrSpec)sequence.ResultType).Methods.Single(m => m.Name == "Slice"
                && m.ParamSig.Count == 3);
            var receiver = TagRules.IsValueType(sequence.ResultType) && sequence.ResultType is not ByrefType
                ? ReceiverStorage(sequence, receiverNode, compilation)
                : sequence;
            return builder.CreateCall(slice, [receiver, start, count]);
        }

        // A plain array is copied element by element into a new array of the slice's length.
        var elemType = ((ArrayType)sequence.ResultType).ElemType;
        var source = scope.CreateVar(sequence.ResultType, GenerateIdentifier());
        builder.CreateStore(source, sequence);
        var result = scope.CreateVar(elemType.CreateArray(), GenerateIdentifier());
        builder.CreateStore(result, builder.CreateNewArray(elemType, builder.CreateLoad(countVar)));
        var index = scope.CreateVar(PrimType.Int32, GenerateIdentifier());
        builder.CreateStore(index, ConstInt.CreateI(0));

        var cond = builder.Method.CreateBlock();
        cond.SetName("sliceCond");
        var body = builder.Method.CreateBlock();
        body.SetName("sliceBody");
        var after = builder.Method.CreateBlock();
        after.SetName("sliceAfter");

        builder.Block.SetBranch(cond);

        builder.SetPosition(cond);
        var more = builder.CreateCmp(CompareOp.Slt, builder.CreateLoad(index), builder.CreateLoad(countVar));
        cond.SetBranch(new BranchInst(more, body, after));

        builder.SetPosition(body);
        var from = builder.CreateAdd(builder.CreateLoad(startVar), builder.CreateLoad(index));
        var element = builder.CreateArrayLoad(builder.CreateLoad(source), from, elemType, false);
        builder.CreateArrayStore(builder.CreateLoad(result), builder.CreateLoad(index), element, elemType, false);
        builder.CreateStore(index, builder.CreateAdd(builder.CreateLoad(index), ConstInt.CreateI(1)));
        builder.Block.SetBranch(cond);

        builder.SetPosition(after);

        return ArrayExpressionResult(builder.CreateLoad(result), elemType, null, compilation);
    }

    // The number of elements of an array, an immutable array or a string, as an `i32`.
    private static Value SequenceLength(Value sequence, AstNode receiverNode, BodyCompilation compilation)
    {
        if (sequence.ResultType == PrimType.String)
        {
            var getter = compilation.Builder.Resolver.Import(typeof(string)).Methods
                .Single(m => m.Name == "get_Length" && m.ParamSig.Count == 1);
            return compilation.Builder.CreateCall(getter, [sequence]);
        }

        if (sequence.ResultType is ArrayType)
        {
            var length = compilation.Builder.CreateArrayLen(sequence);
            return length.ResultType == PrimType.Int32
                ? length
                : compilation.Builder.Emit(new ConvertInst(length, PrimType.Int32));
        }

        return CallLengthOf(sequence, receiverNode, compilation);
    }

    // One bound of a slice as a position from the start: `^n` is the length minus `n`, any other value is used as is.
    private static Value SliceBound(AstNode node, Value length, BodyCompilation compilation)
    {
        if (node is UnaryOperatorExpression { Operator: "^", Kind: UnaryOperatorKind.Prefix } fromEnd)
        {
            var offset = ConvertTo(CreateValue(fromEnd.Operand, compilation), PrimType.Int32, compilation);
            return compilation.Builder.CreateSub(length, offset);
        }

        return ConvertTo(CreateValue(node, compilation), PrimType.Int32, compilation);
    }

    // `arr[i]` reads one element; `arr[i, j]` reads a multi-dimensional element. `T[n]` creates an array of `n`
    // elements of the type `T`, which is the only way to get an array whose length is only known at runtime.
    private static Value CreateArrayAccess(IndexExpression index, BodyCompilation compilation,
        TypeDesc? expected = null)
    {
        var indexNodes = index.Indices.ToList();

        // The left side is read as an array first. Only a plain name that is not in scope as a value can be a type, so
        // a variable that happens to be called like a type keeps being indexed. A generic type name is always a type.
        var named = index.Array is GenericTypeName
                    || (index.Array is Identifier && LeftmostName(index.Array) is { } root
                        && !compilation.Scope.TryGet<ScopeItem>(root, out _));

        if (named && indexNodes.Count == 1 && ResolveTypeName(index.Array, compilation) is { } elementType)
        {
            var length = CreateValue(indexNodes[0], compilation);

            return ArrayExpressionResult(compilation.Builder.CreateNewArray(elementType, length), elementType, expected,
                compilation);
        }

        var array = CreateValue(index.Array, compilation);

        return CreateArrayElementAccess(index, array, indexNodes, compilation);
    }

    // `array[i]` on an already compiled array: one element read, or the indexer call of a type that declares one. Also
    // used for `instance.Member[i]`, where the parser hangs the index on the member name.
    private static Value CreateArrayElementAccess(IndexExpression index, Value array,
        IReadOnlyList<AstNode> indexNodes, BodyCompilation compilation, AstNode? receiverNode = null)
    {
        // `values[a..b]` is a slice rather than an element.
        if (indexNodes.Count == 1 && indexNodes[0] is BinaryOperatorExpression { Operator: ".." or "..<" } range
            && (array.ResultType is ArrayType || array.ResultType == PrimType.String
                || ConversionRules.IsImmutableArray(array.ResultType, out _)))
        {
            return CreateSlice(range, array, receiverNode ?? index.Array, compilation);
        }

        // `obj[a..b]` on a user type calls its indexer that takes a `System.Range`, with both bounds as `Index` values.
        if (indexNodes.Count == 1 && indexNodes[0] is BinaryOperatorExpression { Operator: ".." or "..<" } userRange
            && array.ResultType is TypeDefOrSpec userType && array.ResultType is not ArrayType)
        {
            return CreateRangeIndexer(userRange, array, userType, receiverNode ?? index.Array, index, compilation);
        }

        // `text[i]` reads one UTF-16 code unit of a string as a `char`, through the string's `get_Chars` indexer.
        if (indexNodes.Count == 1 && array.ResultType == PrimType.String)
        {
            var stringType = compilation.Builder.Resolver.Import(typeof(string));
            var chars = stringType.Methods.Single(m => m.Name == "get_Chars" && m.ParamSig.Count == 2);
            var position = IndexValue(indexNodes[0], array, receiverNode ?? index.Array, compilation);
            return compilation.Builder.CreateCall(chars, [array, position]);
        }

        var indices = indexNodes.Select(i => IndexValue(i, array, receiverNode ?? index.Array, compilation)).ToList();

        // `ptr[i]` reads the element at the pointer's address plus `i` elements, as in C#.
        if (array.ResultType is PointerType pointerType)
        {
            if (indices.Count != 1)
            {
                index.AddError($"Expected 1 index for this pointer, got {indices.Count}");
                return new Undef(PrimType.Void);
            }

            var address = PointerElementAddress(array, indices[0], pointerType, compilation);

            return Emitted(compilation.Builder.CreateLoad(address, pointerType.ElemType, PointerFlags.None), compilation);
        }

        // A user type may overload the index operator like C#: a get_Item indexer takes the indices and returns the element.
        if (array.ResultType is not ArrayType and not MDArrayType)
        {
            // The receiver is one more parameter than the indices.
            var indexer = FindIndexer(array.ResultType, "get_Item", indices.Count + 1, index, compilation);
            if (indexer is null)
            {
                index.AddError("Indexing requires an array or a type with an indexer");
                return new Undef(PrimType.Void);
            }

            if (!Mutability.EnsureMutatingReceiver(receiverNode ?? index.Array, array.ResultType, indexer,
                    compilation, index))
            {
                return new Undef(PrimType.Void);
            }

            if (TagRules.IsValueType(array.ResultType) && array.ResultType is not ByrefType)
            {
                array = ReceiverStorage(array, receiverNode ?? index.Array, compilation);
            }

            var element = compilation.Builder.CreateCall(indexer, [array, .. indices]);

            // A reference-returning indexer (such as `Span<T>`'s) gives the element's address; the element is read
            // through it.
            if (indexer.ReturnType is ByrefType byref)
            {
                return Emitted(compilation.Builder.CreateLoad(element, byref.ElemType, PointerFlags.None), compilation);
            }

            return element;
        }

        // A multi-dimensional array exposes Get(array, indices...) on its type, so every index is passed to it.
        if (array.ResultType is MDArrayType md)
        {
            if (indices.Count != md.Rank)
            {
                index.AddError($"Expected {md.Rank} indices for this array, got {indices.Count}");
                return new Undef(PrimType.Void);
            }

            var getter = md.Methods.Single(m => m.Name == "Get");
            return compilation.Builder.CreateCall(getter, [array, .. indices]);
        }

        if (indices.Count != 1)
        {
            index.AddError($"Expected 1 index for this array, got {indices.Count}");
            return new Undef(PrimType.Void);
        }

        var elemType = ((ArrayType)array.ResultType).ElemType;
        return compilation.Builder.CreateArrayLoad(array, indices[0], elemType, false);
    }

    // The 1-based position of an element name in a named tuple variable, or null when the receiver is not one.
    private static int? TupleElementIndex(AstNode receiver, string name, BodyCompilation compilation)
    {
        // `holder.Pair.x`: the receiver is a field of the variable `holder`, and the field's element names decide.
        if (receiver is BinaryOperatorExpression { Operator: ".", Left: Identifier owner, Right: Identifier fieldName }
            && compilation.Scope.TryGet<ScopeItem>(owner.Name, out var ownerItem)
            && ownerItem.Type is TypeDefOrSpec ownerType
            && FindFieldInHierarchy(ownerType, fieldName.Name) is { } ownerField)
        {
            var fieldNames = FieldScopeItem.FieldElementNamesFromAttribute(ownerField)
                             ?? (Mappings.FieldElementNames.TryGetValue(ownerField, out var local) ? local : null);
            var fieldIndex = fieldNames?.IndexOf(name) ?? -1;
            return fieldIndex < 0 ? null : fieldIndex + 1;
        }

        if (receiver is not Identifier id || !compilation.Scope.TryGet<ScopeItem>(id.Name, out var item))
        {
            return null;
        }

        var names = item switch
        {
            VariableScopeItem variable => variable.ElementNames,
            ParameterScopeItem parameter => parameter.ElementNames,
            FieldScopeItem field => field.ElementNames,
            _ => null
        };

        if (names is null)
        {
            return null;
        }

        var index = names.IndexOf(name);
        return index < 0 ? null : index + 1;
    }

    // The name at the left end of a dotted chain, which is the part that can be a variable.
    private static string? LeftmostName(AstNode node) => node switch
    {
        Identifier identifier => identifier.Name,
        BinaryOperatorExpression { Operator: ".", Left: { } left } => LeftmostName(left),
        _ => null
    };

    private static Value ConvertIdentifier(Identifier id, BodyCompilation compilation, bool shouldLoad)
    {
        if (compilation.Scope.TryGet<ScopeItem>(id.Name, out var item))
        {
            switch (item)
            {
                case VariableScopeItem { BoxField: { } boxed } var:
                    // A boxed variable is read through its field; a store needs the field itself, so the address comes
                    // from the box that the slot holds.
                    var box = compilation.Builder.CreateLoad(var.Slot);
                    return shouldLoad
                        ? compilation.Builder.CreateFieldLoad(boxed, box)
                        : compilation.Builder.CreateFieldAddr(boxed, box);
                case VariableScopeItem var:
                    return shouldLoad ? compilation.Builder.CreateLoad(var.Slot) : var.Slot;
                case ParameterScopeItem p:
                    return p.Arg;
                case FieldScopeItem f:
                    // A static field has no instance; an instance field is read from the method's receiver.
                    return compilation.Builder.CreateFieldLoad(f.Field,
                        f.IsStatic ? null! : compilation.SelfValue);
            }
        }

        // A bare property name of `self` is read through its getter, because a property has no field to read.
        if (compilation.CanUseSelf && compilation.ContainingType is { } selfType
            && InstanceMethods(selfType).FirstOrDefault(m =>
                m.Name == "get_" + id.Name && m.ParamSig.Count == 1 && !m.IsStatic) is { } getter)
        {
            if (!Mutability.EnsureSelfMethod(getter, compilation, id))
            {
                return new Undef(PrimType.Void);
            }

            return compilation.Builder.CreateCall(getter, compilation.SelfValue);
        }

        // A static property of the containing type is read through its getter without a receiver.
        if (compilation.ContainingType is { } containing
            && FindStaticGetter(containing, id.Name, id) is { } staticGetter)
        {
            return compilation.Builder.CreateCall(staticGetter, []);
        }

        if (id.Parent is BinaryOperatorExpression { Operator: ".", Right: var member } access
            && ReferenceEquals(access.Left, id)
            && member is Identifier or CallExpression
            && ResolveTypeName(id, compilation) is not null)
        {
            var name = member is CallExpression call ? call.Callee.Name : ((Identifier)member).Name;
            ReportOnce(compilation.Driver, id,
                $"'{id.Name}' is a type; use '{id.Name}::{name}' to reach a static member");
        }
        else
        {
            id.AddError(id.Name + " not found");
        }

        return new Undef(PrimType.Void);
    }

    // Multiplies or divides a unit by a plain number: the number is converted to the raw type, the unit keeps its type.
    private static Value CreateUnitScalar(string op, TypeDef unit, Value unitValue, Value scalar, BodyCompilation compilation)
    {
        var valueField = unit.Fields.Single(f => f.Name == "value__");
        var rawUnit = compilation.Builder.CreateFieldLoad(valueField, unitValue);
        var rawScalar = compilation.Builder.Emit(new ConvertInst(scalar, valueField.Type));

        var raw = op == "*"
            ? compilation.Builder.CreateMul(rawUnit, rawScalar)
            : compilation.Builder.CreateFDiv(rawUnit, rawScalar);
        return compilation.Builder.CreateNewObj(unit.FindMethod(".ctor"), raw);
    }

    // Adds or subtracts two values of the same unit on their raw value__ fields and wraps the result again.
    private static Value CreateUnitArithmetic(string op, TypeDef unit, Value left, Value right, BodyCompilation compilation)
    {
        var valueField = unit.Fields.Single(f => f.Name == "value__");
        var rawLeft = compilation.Builder.CreateFieldLoad(valueField, left);
        var rawRight = compilation.Builder.CreateFieldLoad(valueField, right);

        var raw = op == "+"
            ? compilation.Builder.CreateAdd(rawLeft, rawRight)
            : compilation.Builder.CreateSub(rawLeft, rawRight);

        var ctor = unit.FindMethod(".ctor");
        return compilation.Builder.CreateNewObj(ctor, raw);
    }

    // Wraps a plain number into the unit it is combined with, so `unit + number` works on the unit's raw value.
    private static Value CreateUnitOperand(TypeDef unit, Value number, BodyCompilation compilation)
    {
        // Units are backed by f64, so an integer constant is widened to a float constant first.
        if (number is ConstInt integer)
        {
            number = ConstFloat.CreateD(integer.Value);
        }

        var ctor = unit.FindMethod(".ctor");
        return compilation.Builder.CreateNewObj(ctor, number);
    }

    // Multiplies the raw values of two units and wraps the product in the composite unit they compose into.
    private static Value CreateUnitProduct(TypeDef composed, Value left, Value right, BodyCompilation compilation)
    {
        var target = composed.Fields.Single(field => field.Name == "value__");

        // A composite is backed by f64, so a family declared with another number is converted to it first.
        Value RawOf(Value unit)
        {
            var field = ((TypeDef)unit.ResultType).Fields.Single(candidate => candidate.Name == "value__");
            var raw = compilation.Builder.CreateFieldLoad(field, unit);

            return raw.ResultType.Kind == target.Type.Kind ? raw : compilation.Builder.Emit(new ConvertInst(raw, target.Type));
        }

        var product = compilation.Builder.CreateMul(RawOf(left), RawOf(right));

        return compilation.Builder.CreateNewObj(composed.FindMethod(".ctor"), product);
    }

    // A literal such as 12<km/h>: the number becomes the raw value of the unit type named by the literal.
    private static Value CreateUnitLiteral(UnitLiteral literal, BodyCompilation compilation)
    {
        var module = compilation.Driver.Compilation.Module;
        // A unit literal resolves in the namespace of the driver, but a type may be declared in the module namespace of
        // its document, so the whole module is searched, as a type position does.
        var name = ParsingUtils.ToPascalCase(literal.Unit);
        var ns = compilation.Driver.GetNamespaceOf(literal);
        var unit = TypeLookup.Find(module, ns, name, VisibleNamespaces(literal));

        // A prefixed name has no declaration of its own: `kW` is the unit the prefix pass built as `KiloWatt`. The
        // written name is used, because the canonical name of `kW` and `MW` would both be `MW`.
        unit ??= FindPrefixedUnit(literal, literal.WrittenUnit,
            candidate => TypeLookup.Find(module, ns, candidate, VisibleNamespaces(literal)));
        if (unit is null)
        {
            literal.AddError("Unit not found");
            return new Undef(PrimType.Void);
        }

        var valueField = unit.Fields.Single(f => f.Name == "value__");
        var raw = compilation.Builder.Emit(new ConvertInst(CreateValue(literal.Value, compilation), valueField.Type));

        return compilation.Builder.CreateNewObj(unit.FindMethod(".ctor"), raw);
    }

    // The text of each compile-time string constant, keyed by the constant itself, so a comparison can read it.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Value, string> CompileTimeTexts = new();

    internal static Value CompileTimeString(string text)
    {
        var value = ConstString.Create(text);
        CompileTimeTexts.Add(value, text);
        return value;
    }

    private static bool TryCompileTimeText(Value value, out string text)
    {
        return CompileTimeTexts.TryGetValue(value, out text!);
    }

    private static Value CreateBinary(BinaryOperatorExpression binary, BodyCompilation compilation,
        TypeDesc? expected = null)
    {
        // `Type::member`: the call on the right already resolved against the type on the left.
        if (binary.Operator == "::")
        {
            // An enum member is a literal with no storage. Its value is written into a temporary of the enum type, so the
            // member has the enum type and not the type of its raw value.
            if (binary.Right is Identifier enumName && ResolveTypeName(binary.Left, compilation) is TypeDef { IsEnum: true } enumType
                && enumType.Fields.SingleOrDefault(f => f.Name == enumName.Name) is { } enumMember)
            {
                var valueField = enumType.Fields.Single(f => f.Name == "value__");
                var raw = Convert.ToInt64(enumMember is FieldDef { HasDefaultValue: true } literal ? literal.DefaultValue : 0);
                return compilation.Builder.CreateConvert(ConstInt.Create(valueField.Type, raw), enumType, false, false);
            }

            // A static field of the type is read without a receiver, as a static field of the current scope is.
            if (binary.Right is Identifier staticName
                && ResolveTypeName(binary.Left, compilation) is TypeDefOrSpec staticOwner)
            {
                if (staticOwner.Fields.FirstOrDefault(f => f.IsStatic && f.Name == staticName.Name) is { } staticField)
                {
                    // A generic type's static field is read as its literal, because the type initializer runs only
                    // for the open definition and never for a closed instantiation such as `Holder<f64>`.
                    var openOwner = staticOwner is TypeSpec closedOwner ? closedOwner.Definition : staticOwner;
                    if (openOwner.GenericParams.Count > 0
                        && compilation.Driver.GlobalInitializers.FirstOrDefault(item =>
                            item.Field.Name == staticField.Name
                            && ReferenceEquals(item.Field.DeclaringType, openOwner)) is
                            { Value: { } literal })
                    {
                        return literal;
                    }

                    return compilation.Builder.CreateFieldLoad(staticField, null!);
                }

                if (FindStaticGetter(staticOwner, staticName.Name, binary) is { } staticGetter)
                {
                    return compilation.Builder.CreateCall(staticGetter, []);
                }
            }

            return CreateValue(binary.Right, compilation, expected: expected);
        }

        // A reference compares with `none` as a null test, so a tag condition can express `value != none`.
        if ((binary.Operator is "==" or "!=")
            && (binary.Left is NoneLiteral || binary.Right is NoneLiteral))
        {
            if (binary.Left is NoneLiteral && binary.Right is NoneLiteral)
            {
                return ConstInt.Create(PrimType.Bool, binary.Operator == "==" ? 1 : 0);
            }

            var operandNode = binary.Left is NoneLiteral ? binary.Right : binary.Left;
            var operand = CreateValue(operandNode, compilation);

            if (operand is Undef)
            {
                return operand;
            }

            if (!IsReference(operand.ResultType))
            {
                binary.AddError($"Cannot compare '{operand.ResultType.Name}' with none");
                return new Undef(PrimType.Void);
            }

            return binary.Operator == "=="
                ? compilation.Builder.CreateEq(operand, ConstNull.Create())
                : compilation.Builder.CreateNe(operand, ConstNull.Create());
        }

        // `super.Member`: the member is looked up on the base class and called directly, so an override of the
        // current class is bypassed.
        if (binary.Operator == "." && binary.Left is SuperExpression)
        {
            return CreateSuperAccess(binary, compilation, expected);
        }

        // `array.Length` reads the length of an array, the IR operation for it.
        if (binary.Operator == "." && binary.Right is Identifier { Name: "Length" } length)
        {
            var array = CreateValue(binary.Left, compilation);

            if (array.ResultType is ArrayType)
            {
                // The length of an array is a native integer on the stack. `Length` is documented as an `i32`, and a
                // native integer is not accepted where one is expected, so the value is converted.
                var lengthOfArray = compilation.Builder.CreateArrayLen(array);

                return lengthOfArray.ResultType == PrimType.Int32
                    ? lengthOfArray
                    : compilation.Builder.Emit(new ConvertInst(lengthOfArray, PrimType.Int32));
            }

            // A string has `Length` as a property of its runtime type, so the member lookup continues with this value.
            return CreateMemberAccess(binary, array, length, compilation);
        }

        // `instance.Member[...]`: the postfix index hangs on the member name, so the index applies to the member.
        if (binary.Operator == "." && binary.Right is IndexExpression { Array: Identifier elementMember } element)
        {
            var instance = CreateValue(binary.Left, compilation);
            var memberValue = CreateMemberAccess(binary, instance, elementMember, compilation);

            return CreateArrayElementAccess(element, memberValue, element.Indices.ToList(), compilation, binary);
        }

        // `tuple.name` reads the element a named tuple gives that name, which is the `ItemN` field of the ValueTuple.
        if (binary.Operator == "." && binary.Right is Identifier namedElement
            && TupleElementIndex(binary.Left, namedElement.Name, compilation) is { } elementIndex)
        {
            return CreateMemberAccess(binary, CreateValue(binary.Left, compilation), new Identifier($"Item{elementIndex}"),
                compilation);
        }

        // `instance.Field` reads a field of that instance.
        if (binary.Operator == "." && binary.Right is Identifier member)
        {
            return CreateMemberAccess(binary, CreateValue(binary.Left, compilation), member, compilation);
        }

        // `instance.Member(...)`: the call on the right already resolved against the instance on the left.
        if (binary.Operator == "." && binary.Right is CallExpression)
        {
            return CreateValue(binary.Right, compilation, expected: expected);
        }

        var left = CreateValue(binary.Left, compilation);

        // `&&` and `||` read the right side only when the left one does not decide the result, so the right side is
        // compiled here instead of being evaluated with the other operands.
        if (binary.Operator is "&&" or "and" or "||" or "or")
        {
            if (left.ResultType != PrimType.Bool)
            {
                var rightOperand = CreateValue(binary.Right, compilation);

                if (OperatorOverloadingHelpers.TryGetOperatorAt(binary, left.ResultType, binary.Operator,
                        out var overloaded, left.ResultType, rightOperand.ResultType))
                {
                    return compilation.Builder.CreateCall(overloaded!, left, rightOperand);
                }

                binary.AddError($"No operator '{binary.Operator}' for '{left.ResultType.Name}' and '{rightOperand.ResultType.Name}'");
                return new Undef(PrimType.Void);
            }

            return CreateShortCircuit(binary, left, compilation);
        }

        var right = CreateValue(binary.Right, compilation);

        // Two compile-time strings compare at compile time, so the result is a constant that a condition can fold.
        if ((binary.Operator == "==" || binary.Operator == "!=")
            && TryCompileTimeText(left, out var leftText) && TryCompileTimeText(right, out var rightText))
        {
            var equal = leftText == rightText;
            return ConstInt.Create(PrimType.Bool, (binary.Operator == "==") == equal ? 1 : 0);
        }

        // Two units multiply into the composite unit their names build: `m * m` is `M_Times_M`. The raw values are
        // multiplied, and no simplification is applied (`m * m` is not `m²`).
        if (binary.Operator == "*" && left.ResultType is TypeDef productLeft && productLeft.IsUnitType()
            && right.ResultType is TypeDef productRight && productRight.IsUnitType())
        {
            var composed = CompositeUnitCollector.Compose(compilation.Driver, binary, productLeft, productRight);

            return CreateUnitProduct(composed, left, right, compilation);
        }

        // Different units combine only through a conversion rule from the right unit to the left one.
        if (left.ResultType is TypeDef leftUnit && right.ResultType is TypeDef rightUnit
            && leftUnit.IsUnitType() && rightUnit.IsUnitType() && leftUnit != rightUnit)
        {
            var converted = TryConvertUnit(rightUnit, leftUnit, right, compilation);
            if (converted is null)
            {
                binary.AddError($"Cannot apply '{binary.Operator}' to units '{leftUnit.Name}' and '{rightUnit.Name}' without a conversion rule");
                return left;
            }

            return CreateBinaryValues(binary, left, converted, compilation, expected);
        }

        return CreateBinaryValues(binary, left, right, compilation, expected);
    }

    // `value as <type>`: converts a unit value to the target unit through its rules. Other casts are not supported yet.
    // `a && b` and `a || b` evaluate the left side first and the right side only when it can still change the result.
    // The result is held in a temporary, so a short circuit needs no phi node: the right side is compiled into the
    // block that tests the left one.
    private static Value CreateShortCircuit(BinaryOperatorExpression binary, Value left, BodyCompilation compilation)
    {
        var isAnd = binary.Operator is "&&" or "and";

        // A constant left side already decides the result.
        if (left is ConstInt known)
        {
            var truth = known.Value != 0;

            if (isAnd == truth)
            {
                return CreateValue(binary.Right, compilation);
            }

            return ConstInt.Create(PrimType.Bool, isAnd ? 0 : 1);
        }

        var slot = compilation.Method.Body!.CreateVar(PrimType.Bool, "__condition");
        compilation.Builder.CreateStore(slot, Emitted(left, compilation));

        // `&&` reads the right side when the left one holds, `||` when it does not.
        var condition = isAnd
            ? left
            : compilation.Builder.CreateEq(left, ConstInt.Create(PrimType.Bool, 0));

        compilation.Builder.ForkIf(Emitted(condition, compilation), (builder, _) =>
        {
            var inner = compilation with { Builder = builder };
            inner.Builder.CreateStore(slot, CreateValue(binary.Right, inner));
        });

        return compilation.Builder.CreateLoad(slot);
    }

    // A value that is an instruction of its own is attached to the block that uses it, which the IR verifier needs.
    private static Value Emitted(Value value, BodyCompilation compilation) =>
        value is Instruction { Block: null } instruction ? compilation.Builder.Emit(instruction) : value;

    private static Value CreateCast(CastExpression cast, BodyCompilation compilation)
    {
        var value = CreateValue(cast.Value, compilation);

        // Type parameters of the declaring type are in scope, just like in the method signature.
        var target = GetTypeFromNode(cast.Type, compilation.Method.Definition.DeclaringType, cast.Type,
            compilation.Method.GenericParams);

        if (value.ResultType is TypeDef source && source.IsUnitType() && target is TypeDef targetUnit
            && targetUnit.IsUnitType() && source != targetUnit)
        {
            var converted = TryConvertUnit(source, targetUnit, value, compilation);
            if (converted is not null)
            {
                return converted;
            }

            cast.AddError($"Cannot convert '{source.Name}' to '{targetUnit.Name}' without a conversion rule");
            return value;
        }

        if (value.ResultType == target)
        {
            return value;
        }

        // A tagged union held in a variable or a `self` reference, cast to one of its cases: the cast reads the case the
        // union holds, the same as an `is` test does.
        var unionType = Mutability.UnwrapType(value.ResultType);
        if (target is not null && IsUnionCase(unionType, target, compilation))
        {
            // The payload is held as an object. A case that is a value type is unboxed to its type, as a value-type cast
            // does; a reference case keeps the type test.
            var payload = UnionPayloadOf(value, value.ResultType, compilation);
            if (payload.ResultType == target)
            {
                return payload;
            }

            return IsReference(target)
                ? Emitted(compilation.Builder.CreateAsInstance(target, payload), compilation)
                : Emitted(compilation.Builder.CreateUnboxObj(target, payload), compilation);
        }

        // A user-defined conversion, `explicit` or `implicit`, is a call to its operator.
        if (ConversionRules.FindUserConversion(value.ResultType, target, allowExplicit: true) is { } userConversion)
        {
            return Emitted(compilation.Builder.CreateCall(userConversion, [value]), compilation);
        }

        // `none` is the missing value: a reference keeps it as its own `none`, a value type has nothing to hold it.
        if (value is ConstNull || value.ResultType.Kind == PrimType.Void.Kind)
        {
            if (!IsReference(target))
            {
                cast.AddError($"Cannot cast none to '{target.Name}'");
                return value;
            }

            return Emitted(compilation.Builder.CreateDefaultOf(target), compilation);
        }

        // Two references: the runtime decides, so a value of another type becomes `none` instead of an error.
        if (IsReference(value.ResultType) && IsReference(target))
        {
            return Emitted(compilation.Builder.CreateAsInstance(target, value), compilation);
        }

        // A value type turns into a reference by being boxed; `as obj` is what the box does anyway.
        if (!IsReference(value.ResultType) && IsReference(target))
        {
            var boxed = ConvertTo(value, target, compilation);

            if (boxed.ResultType == target)
            {
                return boxed;
            }

            cast.AddError($"Cannot cast '{value.ResultType.Name}' to '{target.Name}'");
            return value;
        }

        // A value type has no `none` to fall back to, so the box is unpacked and a box of another type throws at run
        // time, the way an unboxing cast does in C#.
        if (IsReference(value.ResultType) && !IsReference(target))
        {
            return Emitted(compilation.Builder.CreateUnboxObj(target, value), compilation);
        }

        cast.AddError($"Cannot cast '{value.ResultType.Name}' to '{target.Name}'");
        return value;
    }

    // A reference is reached through a pointer, so a value of it can be replaced by `none`. A value type cannot.
    private static bool IsReference(TypeDesc type) => type switch
    {
        PrimType primitive => !primitive.IsValueType,
        TypeDefOrSpec declared => !declared.IsValueType,
        _ => true
    };

    // Converts a value between two units of the same group, used when a declared unit type receives another unit.
    public static Value? ConvertUnitValue(TypeDef from, TypeDef to, Value value, BodyCompilation compilation)
        => TryConvertUnit(from, to, value, compilation);

    // Converts a unit value to another unit by calling the conversion rule ConvertTo<target>, if one exists.
    private static Value? TryConvertUnit(TypeDef from, TypeDef to, Value value, BodyCompilation compilation)
    {
        var module = compilation.Driver.Compilation.Module;

        // The rules of a referenced library live on that library's Globals. A prefix unit builds its rules in the
        // compilation that uses it, next to the base unit's Globals, so the search covers the whole module as well.
        var globalsNamespaces = new[] { to.Namespace, from.Namespace }.Concat(ReferenceNamespacesFor(module)).Distinct();
        List<TypeDef> globalsCandidates = [.. module.TypeDefs.Where(type => type.Name == "Globals")];
        foreach (var globals in ReferencedGlobalsTypes(module, globalsNamespaces))
        {
            if (!globalsCandidates.Contains(globals))
            {
                globalsCandidates.Add(globals);
            }
        }

        // Every ConvertTo<unit> method is one edge from its parameter unit to its return unit. A missing
        // path yields null instead of an exception.
        var path = FindConversionPath(globalsCandidates, from.Name, to.Name);
        if (path is null)
        {
            return null;
        }

        var current = value;
        foreach (var convert in path)
        {
            // The rule may live in a referenced assembly, where its unit parameter is a distinct type
            // with the same name; re-wrap the raw value so the argument matches the parameter type.
            var parameterType = convert.Params[0].Type as TypeDef;
            if (parameterType is not null && current.ResultType is TypeDef argType && argType != parameterType
                && argType.IsUnitType() && parameterType.IsUnitType())
            {
                current = ReturnStatementListener.WrapRaw(compilation, current, parameterType);
            }

            current = compilation.Builder.CreateCall(convert, current);
        }

        return current;
    }

    // The name of a type without its namespace, e.g. "Socordia.Base.M" -> "M".
    private static string SimpleName(TypeSig type) => TypeNameSyntax.LastSegment(type.ToString());

    // Breadth-first search over the rule edges. Returns the rule methods to call in order, or null when
    // the target is unreachable. Shortest path first, so the chain is the shortest one.
    private static List<MethodDef>? FindConversionPath(IEnumerable<TypeDef> globals, string from, string to)
    {
        // A rule may live in the module being built and another in a referenced library, so the edges of every
        // reachable Globals form one graph.
        var edges = globals
            .SelectMany(type => type.Methods)
            .Where(m => m.Name.ToString().StartsWith("ConvertTo") && m.Params.Count() == 1)
            .Distinct()
            .ToList();

        var previous = new Dictionary<string, (string Unit, MethodDef Rule)>();
        var queue = new Queue<string>();
        queue.Enqueue(from);
        var visited = new HashSet<string> { from };

        while (queue.Count > 0)
        {
            var unit = queue.Dequeue();
            if (unit == to)
            {
                break;
            }

            // Compare simple names: a unit from a referenced library has its namespace in the full type name.
            foreach (var rule in edges.Where(m => SimpleName(m.Params.First().Type) == unit))
            {
                var next = SimpleName(rule.ReturnType);
                if (visited.Add(next))
                {
                    previous[next] = (unit, rule);
                    queue.Enqueue(next);
                }
            }
        }

        if (!previous.ContainsKey(to))
        {
            return null;
        }

        var path = new List<MethodDef>();
        for (var unit = to; unit != from; unit = previous[unit].Unit)
        {
            path.Insert(0, previous[unit].Rule);
        }

        return path;
    }

    // The storage a pointer can refer to: the slot of a variable or the argument of a parameter. A static field has no
    // instance of its own, so it has none either.
    internal static Value? StorageOf(AstNode node, BodyCompilation compilation)
    {
        if (node is SelfExpression && IsExtensionBody(compilation))
        {
            return StorageOf(new Identifier("self"), compilation);
        }

        if (node is SelfExpression)
        {
            if (!compilation.CanUseSelf || compilation.Method.Body is null
                || compilation.Method.Body.Args.Length == 0)
            {
                return null;
            }

            var receiver = compilation.SelfValue;
            return receiver is LocalSlot || receiver.ResultType is ByrefType ? receiver : null;
        }

        if (node is BinaryOperatorExpression { Operator: ".", Left: var left } access
            && (access.Right as Identifier
                ?? (access.Right as IndexExpression)?.Array as Identifier) is { } member)
        {
            var leftType = TypeOf(left, compilation);
            if (leftType is ByrefType byRef)
            {
                leftType = byRef.ElemType;
            }

            if (leftType is not TypeDefOrSpec declared)
            {
                return null;
            }

            var field = FindFieldInHierarchy(declared, member.Name);
            if (field is null)
            {
                return null;
            }

            // `instance.Member[i]` is an array element, not the member itself. The address of the array field is not a
            // storage location for the element, so the caller has to copy the element instead.
            if (access.Right is IndexExpression && field.Type is ArrayType or MDArrayType)
            {
                return null;
            }

            if (field.IsStatic)
            {
                return compilation.Builder.CreateFieldAddr(field, null!);
            }

            if (TagRules.IsValueType(declared))
            {
                var owner = StorageOf(left, compilation);
                return owner is null ? null : compilation.Builder.CreateFieldAddr(field, owner);
            }

            var instance = CreateValue(left, compilation);
            if (instance.ResultType is ByrefType instanceByRef)
            {
                if (TagRules.IsValueType(instanceByRef.ElemType))
                {
                    return null;
                }

                instance = compilation.Builder.CreateLoad(instance, instanceByRef.ElemType, PointerFlags.None);
            }

            return compilation.Builder.CreateFieldAddr(field, instance);
        }

        if (node is not Identifier name || !compilation.Scope.TryGet<ScopeItem>(name.Name, out var item))
        {
            return null;
        }

        return item switch
        {
            VariableScopeItem { BoxField: { } boxed } variable => compilation.Builder.CreateFieldAddr(boxed,
                compilation.Builder.CreateLoad(variable.Slot)),
            VariableScopeItem variable => variable.Slot,
            ParameterScopeItem parameter => parameter.Arg,
            FieldScopeItem field => compilation.Builder.CreateFieldAddr(field.Field,
                field.IsStatic ? null! : compilation.SelfValue),
            _ => null
        };
    }

    // A member of a value type is reached through a pointer to the value. A receiver with storage provides that pointer;
    // an expression that has none is copied into a local, whose pointer the read takes.
    internal static Value ReceiverStorage(Value instance, AstNode receiver, BodyCompilation compilation)
    {
        if (StorageOf(receiver, compilation) is { } storage)
        {
            return storage;
        }

        var copy = compilation.Method.Body!.CreateVar(instance.ResultType, GenerateIdentifier());
        compilation.Builder.CreateStore(copy, instance);

        return copy;
    }

    private static Value CreateSuper(AstNode node, BodyCompilation compilation)
    {
        node.AddError("'super' can only be used to access a member of the base class");
        return new Undef(PrimType.Void);
    }

    // An extension method is static and takes its receiver as the parameter `self`, so `self` is read like any name.
    private static bool IsExtensionBody(BodyCompilation compilation) =>
        compilation.Method.IsStatic && ExtensionMethods.IsExtension(compilation.Method.Definition);

    private static Value CreateSelf(SelfExpression self, BodyCompilation compilation)
    {
        if (IsExtensionBody(compilation))
        {
            return CreateValue(new Identifier("self") { Span = self.Span }, compilation);
        }

        if (!compilation.CanUseSelf)
        {
            self.AddError("'self' can only be used in an instance member");
            return new Undef(PrimType.Void);
        }

        var receiver = compilation.SelfValue;
        return receiver is LocalSlot ? compilation.Builder.CreateLoad(receiver) : receiver;
    }

    // The base class of the type whose member is being compiled, or null when `super` is not available there.
    internal static TypeDefOrSpec? BaseTypeForSuper(AstNode node, BodyCompilation compilation, bool reportError = true)
    {
        var declaring = compilation.ContainingType;

        string? error = null;
        TypeDefOrSpec? baseType = null;

        if (!compilation.CanUseSelf)
        {
            error = "'super' can only be used in an instance member";
        }
        else if (declaring.IsValueType || declaring.IsInterface)
        {
            error = "'super' can only be used in a class";
        }
        else
        {
            TypeDesc self = declaring is TypeDef definition && definition.GenericParams.Length > 0
                ? definition.SelfType()
                : declaring;
            if (self.BaseType is TypeDefOrSpec parent)
            {
                baseType = parent;
            }
        }

        if (baseType is null)
        {
            if (reportError)
            {
                node.AddError(error ?? "'super' requires a base class");
            }

            return null;
        }

        return baseType;
    }

    private static Value CreateSuperAccess(BinaryOperatorExpression binary, BodyCompilation compilation,
        TypeDesc? expected = null)
    {
        if (binary.Right is Identifier member)
        {
            return CreateSuperMemberAccess(binary, member, compilation);
        }

        if (binary.Right is IndexExpression { Array: Identifier elementMember } element)
        {
            var memberValue = CreateSuperMemberAccess(binary, elementMember, compilation);
            return CreateArrayElementAccess(element, memberValue, element.Indices.ToList(), compilation, binary);
        }

        if (binary.Right is CallExpression)
        {
            return CreateValue(binary.Right, compilation, expected: expected);
        }

        binary.AddError("'super' can only be used to access a member of the base class");
        return new Undef(PrimType.Void);
    }

    private static Value CreateSuperMemberAccess(BinaryOperatorExpression binary, Identifier member,
        BodyCompilation compilation)
    {
        var baseType = BaseTypeForSuper(binary.Left, compilation);
        if (baseType is null)
        {
            return new Undef(PrimType.Void);
        }

        return CreateMemberAccess(binary, compilation.SelfValue, member, compilation, baseType);
    }

    private static Value CreateMemberAccess(BinaryOperatorExpression binary, Value instance, Identifier member,
        BodyCompilation compilation, TypeDefOrSpec? lookupType = null)
    {
        // A primitive carries the members of its runtime type, so `string.Length` is read on `System.String`.
        // A generic type is a `TypeSpec` and carries its substituted members itself.
        TypeDesc? type = lookupType;
        if (type is null)
        {
            if (instance.ResultType is ByrefType byRef)
            {
                type = byRef.ElemType;
            }
            else
            {
                type = instance.ResultType is TypeDefOrSpec
                    ? instance.ResultType
                    : ImportRuntimeType(instance.ResultType, compilation);
            }
        }

        if (type is null)
        {
            member.AddError($"'{binary.Left}' has no member '{member.Name}'");
            return new Undef(PrimType.Void);
        }

        // A member of a value type is reached through a pointer to the value, so the receiver is not a copy of it.
        if (type.IsValueType && instance.ResultType is not ByrefType)
        {
            instance = ReceiverStorage(instance, binary.Left, compilation);
        }

        // A missing field is the normal case here: the member may be a property, so no exception is wanted.
        var field = FindFieldInHierarchy(type, member.Name);

        if (field is not null)
        {
            return compilation.Builder.CreateFieldLoad(field, instance);
        }

        // A property is read through its getter, which is a method of the type with the receiver as its only parameter.
        var getter = InstanceMethods(type).FirstOrDefault(m =>
            m.Name == "get_" + member.Name && m.ParamSig.Count == 1 && !m.IsStatic);

        if (getter is not null)
        {
            if (!Mutability.EnsureMutatingReceiver(binary.Left, type, getter, compilation, member))
            {
                return new Undef(PrimType.Void);
            }

            var dispatched = type.IsInterface || getter.Attribs.HasFlag(MethodAttributes.Virtual);
            return dispatched
                ? compilation.Builder.CreateCallVirt(getter, instance)
                : compilation.Builder.CreateCall(getter, instance);
        }

        // A property that an `implement` block added to a type of another assembly or to an enum is an extension getter.
        var extensionGetter = ExtensionMethods.NamedInScope("get_" + member.Name, binary)
            .Where(method => method.ParamSig.Count == 1)
            .Select(method => ExtensionMethods.SpecializeFor(method, type))
            .FirstOrDefault(method => method is not null);

        if (extensionGetter is not null)
        {
            return compilation.Builder.CreateCall(extensionGetter, ConvertToParameter(instance, extensionGetter.ParamSig[0].Type, compilation));
        }

        member.AddError($"Type '{type.Name}' has no member '{member.Name}'");

        return new Undef(PrimType.Void);
    }

    // The text of an operand of `+`: a string stays as it is, and anything else is turned into its text by the
    // `ToString` of its runtime type, so `"v=" + value` reads the way it looks.
    private static Value? AsText(Value value, AstNode node, BodyCompilation compilation)
    {
        if (value.ResultType == PrimType.String)
        {
            return value;
        }

        var type = value.ResultType is TypeDefOrSpec
            ? value.ResultType
            : ImportRuntimeType(value.ResultType, compilation);
        var toString = type is not null
            ? InstanceMethods(type).FirstOrDefault(m => m.Name == "ToString" && m.ParamSig.Count == 1)
            : null;

        if (toString is null)
        {
            node.AddError($"Cannot turn '{value.ResultType.Name}' into text for `+`");

            return null;
        }

        // A member of a value type takes a managed pointer, so the value goes into a local the call can point at.
        if (value.ResultType.IsValueType)
        {
            var storage = compilation.Method.Body!.CreateVar(value.ResultType, GenerateIdentifier());
            compilation.Builder.CreateStore(storage, value);

            return compilation.Builder.CreateCall(toString, [storage]);
        }

        return compilation.Builder.CreateCall(toString, [value]);
    }

    // The type of the runtime that a primitive stands for, so its members can be looked up. `string` has no fields and
    // methods of its own, `System.String` has.
    public static TypeDesc? ImportRuntimeType(TypeDesc type, BodyCompilation compilation) =>
        ImportRuntimeType(type, compilation.Driver.Compilation.Module);

    public static TypeDesc? ImportRuntimeType(TypeDesc type, ModuleDef module)
    {
        var clr = PrimitiveTypeNames.TryGetClrTypeByClrName(type.Name, out var primitive)
                  && primitive != typeof(void) && primitive != typeof(decimal) && primitive != typeof(Half)
            ? primitive
            : type.Name switch
            {
                "IntPtr" => typeof(IntPtr),
                "UIntPtr" => typeof(UIntPtr),
                _ => null
            };

        return clr is null ? null : module.Resolver.Import(clr);
    }

    private static bool IsBitfield(TypeDesc type) => type is TypeDef definition && Mappings.BitFields.Contains(definition);

    private static Value CreateBinaryValues(BinaryOperatorExpression binary, Value left, Value right,
        BodyCompilation compilation, TypeDesc? expected = null)
    {
        if (left.ResultType is TypeDef unit && unit.IsUnitType() && left.ResultType == right.ResultType
            && (binary.Operator == "+" || binary.Operator == "-"))
        {
            return CreateUnitArithmetic(binary.Operator, unit, left, right, compilation);
        }

        // unit + number and unit - number: the number is read in the unit of the other operand, so the result keeps
        // that unit. Without this the raw number and the unit reach the IR add/sub with different types.
        if (left.ResultType is TypeDef offsetUnit && offsetUnit.IsUnitType() && right.ResultType is PrimType
            && (binary.Operator == "+" || binary.Operator == "-"))
        {
            return CreateUnitArithmetic(binary.Operator, offsetUnit, left, CreateUnitOperand(offsetUnit, right, compilation), compilation);
        }
        if (binary.Operator == "+" && right.ResultType is TypeDef offsetRight && offsetRight.IsUnitType()
            && left.ResultType is PrimType)
        {
            return CreateUnitArithmetic("+", offsetRight, CreateUnitOperand(offsetRight, left, compilation), right, compilation);
        }

        // unit * number, number * unit and unit / number scale the unit and keep its type.
        if (left.ResultType is TypeDef scaledUnit && scaledUnit.IsUnitType() && right.ResultType is PrimType
            && (binary.Operator == "*" || binary.Operator == "/"))
        {
            return CreateUnitScalar(binary.Operator, scaledUnit, left, right, compilation);
        }
        if (binary.Operator == "*" && right.ResultType is TypeDef scaledRight && scaledRight.IsUnitType()
            && left.ResultType is PrimType)
        {
            return CreateUnitScalar("*", scaledRight, right, left, compilation);
        }

        // `+` on a string concatenates. The runtime method takes two strings, so the other side is turned into its text.
        if (binary.Operator == "+" && (left.ResultType == PrimType.String || right.ResultType == PrimType.String))
        {
            // A side that is already `none` was reported where it was read, so no second message is added here.
            if (left is Undef || right is Undef)
            {
                return new Undef(PrimType.Void);
            }

            var textLeft = AsText(left, binary.Left, compilation);
            var textRight = AsText(right, binary.Right, compilation);

            if (textLeft is null || textRight is null)
            {
                return new Undef(PrimType.Void);
            }

            var concat = compilation.Driver.Compilation.Module.Resolver.FindMethod("System.String::Concat",
                [textLeft, textRight]);

            return compilation.Builder.CreateCall(concat, [textLeft, textRight]);
        }

        // Strings compare by content, as in C#. A reference comparison would make equal strings unequal.
        if ((binary.Operator == "==" || binary.Operator == "!=")
            && left.ResultType == PrimType.String && right.ResultType == PrimType.String)
        {
            var equals = compilation.Driver.Compilation.Module.Resolver.FindMethod("System.String::Equals",
                [left, right]);
            var same = compilation.Builder.CreateCall(equals, left, right);

            // A bool is stored as an integer, so a bitwise not would give an int that a condition rejects. The
            // negation is written as a comparison, which keeps the result a bool.
            return binary.Operator == "=="
                ? same
                : compilation.Builder.CreateEq(same, ConstInt.Create(PrimType.Bool, 0));
        }

        // A shift keeps the type of its left side, and the count is an i32, so the operands are not widened to a common
        // type. A type with a shift operator of its own (`BigInteger`) is asked first.
        if (binary.Operator is "<<" or ">>")
        {
            if (OperatorOverloadingHelpers.TryGetOperatorAt(binary, left.ResultType, binary.Operator, out var shiftOperator, left.ResultType,
                    right.ResultType))
            {
                return compilation.Builder.CreateCall(shiftOperator!, left, right);
            }

            return CreateShift(binary, left, right, compilation);
        }

        // `**` on two numbers keeps the type of its base, and the exponent is an i32, so the operands are not widened to
        // a common type either. A type with an operator of its own is asked below.
        if (binary.Operator == "**" && left.ResultType is PrimType && right.ResultType is PrimType)
        {
            return CreatePower(binary, left, right, compilation);
        }

        // Numeric operands of different types are widened to a common type, so `i64 + i32` adds two `i64`. Comparison
        // operators take the same promotion, so `count > 0` works whatever the type of `count` is.
        if (left.ResultType is PrimType leftNumber && right.ResultType is PrimType rightNumber
            && leftNumber != rightNumber && ImplicitTypeCastTable.IsNumeric(leftNumber)
            && ImplicitTypeCastTable.IsNumeric(rightNumber))
        {
            if (ImplicitTypeCastTable.CommonNumericType(leftNumber, rightNumber) is not { } common)
            {
                binary.AddError($"Cannot apply '{binary.Operator}' to '{leftNumber.Name}' and '{rightNumber.Name}': " +
                                "they have no common type");

                return left;
            }

            left = ConvertTo(left, common, compilation);
            right = ConvertTo(right, common, compilation);
        }

        if (OperatorOverloadingHelpers.TryGetOperatorAt(binary, left.ResultType, binary.Operator, out var method, left.ResultType, right.ResultType))
        {
            return compilation.Builder.CreateCall(method!, left, right);
        }

        // The bitwise operators of two integers of one type. A `bool` takes `&` and `|` the same way, since it is stored
        // as an integer.
        if (binary.Operator is "&" or "|" or "^" && left.ResultType is PrimType bitType
            && right.ResultType == bitType && (bitType.IsInt() || bitType == PrimType.Bool))
        {
            return binary.Operator switch
            {
                "&" => compilation.Builder.CreateAnd(left, right),
                "|" => compilation.Builder.CreateOr(left, right),
                _ => compilation.Builder.CreateXor(left, right)
            };
        }

        // A range is a value: an array that holds the values between the bounds, in the direction they give. A `for`
        // loop over a written range keeps its counter lowering, so a large range does not allocate there.
        if (binary.Operator is ".." or "..<")
        {
            if (left.ResultType is not { } boundType || right.ResultType != boundType || !boundType.IsInt())
            {
                binary.AddError("A range needs integer bounds");

                return new Undef(PrimType.Void);
            }

            return CreateRangeArray(binary, left, right, compilation, binary.Operator == "..", expected);
        }

        // Two values of the same enum compare by their underlying value, the `value__` field every enum has. Enums
        // declare no operators, so this is the only way `Color::Red == Color::Green` can be true or false.
        if ((binary.Operator is "==" or "!=")
            && left.ResultType is TypeDef { IsEnum: true } leftEnum && right.ResultType == leftEnum)
        {
            return binary.Operator == "=="
                ? compilation.Builder.CreateEq(left, right)
                : compilation.Builder.CreateNe(left, right);
        }

        // Flags of one bitfield, or of an enum marked `@Flags`, combine with `&`, `|` and `^` on their underlying integer,
        // and the result keeps the type, so `Flags::Read | Flags::Write` is a `Flags`.
        if (binary.Operator is "&" or "|" or "^" && left.ResultType is TypeDef { IsEnum: true } flagType
            && right.ResultType == flagType && (IsBitfield(flagType) || IsFlagsEnum(flagType)))
        {
            return binary.Operator switch
            {
                "&" => compilation.Builder.CreateAnd(left, right),
                "|" => compilation.Builder.CreateOr(left, right),
                _ => compilation.Builder.CreateXor(left, right)
            };
        }

        // A value of a declared type reaches the IR only through an operator of that type. Without one, `+` and its
        // siblings have no meaning here, so the expression is reported instead of failing the IR verification later.
        // Two reference types still compare by reference, which the IR can do.
        if (left.ResultType is TypeDefOrSpec || right.ResultType is TypeDefOrSpec)
        {
            var byReference = binary.Operator is "==" or "!="
                              && left.ResultType is TypeDefOrSpec { IsValueType: false }
                              && right.ResultType is TypeDefOrSpec { IsValueType: false };

            if (!byReference)
            {
                binary.AddError(
                    $"No operator '{binary.Operator}' for '{left.ResultType.Name}' and '{right.ResultType.Name}'");

                return new Undef(PrimType.Void);
            }
        }

        return binary.Operator switch
        {
            "+" => compilation.Builder.CreateAdd(left, right),
            "-" => compilation.Builder.CreateSub(left, right),
            "*" => compilation.Builder.CreateMul(left, right),
            "/" => compilation.Builder.CreateFDiv(left, right),
            "%" => compilation.Builder.CreateBin(RemainderOf(left.ResultType), left, right),
            "==" => compilation.Builder.CreateEq(left, right),
            "!=" => compilation.Builder.CreateNe(left, right),
            "<" => compilation.Builder.CreateCmp(CompareOp.Slt, left, right),
            ">" => compilation.Builder.CreateCmp(CompareOp.Sgt, left, right),
            "<=" => compilation.Builder.CreateCmp(CompareOp.Sle, left, right),
            ">=" => compilation.Builder.CreateCmp(CompareOp.Sge, left, right),
            // `~==` has no built-in meaning: a tolerance is chosen by the type, so only an overload applies it.
            "~==" => ReportNoOperator(binary, left, right),
            _ => throw new InvalidOperationException($"Unsupported binary operator '{binary.Operator}'")
        };
    }

    private static Value ReportNoOperator(BinaryOperatorExpression binary, Value left, Value right)
    {
        binary.AddError(
            $"No operator '{binary.Operator}' for '{left.ResultType.Name}' and '{right.ResultType.Name}'; "
            + "declare an 'operator func approx_equality' or use a type that provides it");

        return new Undef(PrimType.Void);
    }

    // `a << n` and `a >> n` on an integer. The result has the type of `a`, and the count is an i32. A signed value
    // shifts right with its sign, an unsigned one with zeros, as in C#.
    private static Value CreateShift(BinaryOperatorExpression binary, Value left, Value right,
        BodyCompilation compilation)
    {
        if (left.ResultType is not PrimType value || !value.IsInt() || right.ResultType is not PrimType count
            || !count.IsInt())
        {
            binary.AddError(
                $"No operator '{binary.Operator}' for '{left.ResultType.Name}' and '{right.ResultType.Name}'");

            return new Undef(PrimType.Void);
        }

        // The count has to be an i32. A wider one is not narrowed, because that would change its value silently.
        if (count != PrimType.Int32 && !ImplicitTypeCastTable.CanAssignTo(count, PrimType.Int32))
        {
            binary.AddError($"The shift count has to be an i32, not '{count.Name}'");

            return new Undef(PrimType.Void);
        }

        right = ConvertTo(right, PrimType.Int32, compilation);

        if (binary.Operator == "<<")
        {
            return compilation.Builder.CreateShl(left, right);
        }

        return ImplicitTypeCastTable.IsUnsigned(value)
            ? compilation.Builder.CreateShrl(left, right)
            : compilation.Builder.CreateShra(left, right);
    }

    // `a ** b` on numbers. Floats go through `Math.Pow`, so both sides are widened to f64 and the result is an f64.
    // Integers use the exact integer power of the runtime, which keeps the type of the left side and does not go through
    // a float, so the result is exact.
    private static Value CreatePower(BinaryOperatorExpression binary, Value left, Value right,
        BodyCompilation compilation)
    {
        var resolver = compilation.Driver.Compilation.Module.Resolver;

        if (left.ResultType is PrimType { } baseType && right.ResultType is PrimType exponent
            && ImplicitTypeCastTable.IsNumeric(baseType) && ImplicitTypeCastTable.IsNumeric(exponent))
        {
            if (baseType.IsFloat() || exponent.IsFloat())
            {
                var doubleBase = ConvertTo(left, PrimType.Double, compilation);
                var doubleExponent = ConvertTo(right, PrimType.Double, compilation);
                var pow = resolver.FindMethod("System.Math::Pow", [doubleBase, doubleExponent]);

                return compilation.Builder.CreateCall(pow, [doubleBase, doubleExponent]);
            }

            if (baseType.IsInt() && (baseType == PrimType.Int32 || baseType == PrimType.Int64))
            {
                if (exponent != PrimType.Int32 && !ImplicitTypeCastTable.CanAssignTo(exponent, PrimType.Int32))
                {
                    binary.AddError($"The exponent has to be an i32, not '{exponent.Name}'");

                    return new Undef(PrimType.Void);
                }

                var helper = resolver.Import(typeof(Socordia.Core.CompilerService.IntegerPower));
                var intExponent = ConvertTo(right, PrimType.Int32, compilation);
                // Both overloads are called Pow, so the one for the type of the base is picked by its first parameter.
                var method = helper.Methods.First(candidate => candidate.Name == "Pow" && candidate.IsStatic
                                                               && candidate.ParamSig[0].Type == baseType);

                return compilation.Builder.CreateCall(method, [left, intExponent]);
            }
        }

        binary.AddError(
            $"No operator '**' for '{left.ResultType.Name}' and '{right.ResultType.Name}'; use i32, i64 or a float");

        return new Undef(PrimType.Void);
    }

    // The remainder of two numbers of one type: a float uses the floating-point remainder, an unsigned integer the
    // unsigned one, and every other integer the signed one, as `%` of C# does.
    private static BinaryOp RemainderOf(TypeDesc type) => type switch
    {
        PrimType prim when prim.IsFloat() => BinaryOp.FRem,
        PrimType prim when ImplicitTypeCastTable.IsUnsigned(prim) => BinaryOp.URem,
        _ => BinaryOp.SRem
    };

    // `a..b` and `a..<b` as a value: an array with the values between the bounds, in the direction they give. Both
    // bounds are read once, the length follows their distance, and the two directions only differ in the step.
    private static Value CreateRangeArray(BinaryOperatorExpression range, Value start, Value end,
        BodyCompilation compilation, bool inclusive, TypeDesc? expected = null)
    {
        var builder = compilation.Builder;
        var type = start.ResultType!;
        var scope = compilation.Method.Body!;

        var from = scope.CreateVar(type, Utils.GenerateIdentifier());
        var to = scope.CreateVar(type, Utils.GenerateIdentifier());
        var step = scope.CreateVar(type, Utils.GenerateIdentifier());
        var count = scope.CreateVar(type, Utils.GenerateIdentifier());
        var array = scope.CreateVar(type.CreateArray(), Utils.GenerateIdentifier());
        var index = scope.CreateVar(PrimType.Int32, Utils.GenerateIdentifier());

        builder.CreateStore(from, start);
        builder.CreateStore(to, end);

        // `a..b` holds the upper bound as well, `a..<b` stops one step earlier.
        var extra = inclusive ? 1 : 0;

        var ascend = builder.Method.CreateBlock();
        ascend.SetName("rangeAscend");
        var descend = builder.Method.CreateBlock();
        descend.SetName("rangeDescend");
        var begin = builder.Method.CreateBlock();
        begin.SetName("rangeBegin");

        var ascending = builder.CreateCmp(CompareOp.Sle, builder.CreateLoad(from), builder.CreateLoad(to));
        builder.Block.SetBranch(new BranchInst(ascending, ascend, descend));

        builder.SetPosition(ascend);
        builder.CreateStore(step, ConstInt.Create(type, 1));
        builder.CreateStore(count, builder.CreateAdd(
            builder.CreateSub(builder.CreateLoad(to), builder.CreateLoad(from)), ConstInt.Create(type, extra)));
        builder.Block.SetBranch(begin);

        builder.SetPosition(descend);
        builder.CreateStore(step, ConstInt.Create(type, -1));
        builder.CreateStore(count, builder.CreateAdd(
            builder.CreateSub(builder.CreateLoad(from), builder.CreateLoad(to)), ConstInt.Create(type, extra)));
        builder.Block.SetBranch(begin);

        builder.SetPosition(begin);
        builder.CreateStore(array, builder.CreateNewArray(type, ConvertTo(builder.CreateLoad(count), PrimType.Int32,
            compilation)));
        builder.CreateStore(index, ConstInt.CreateI(0));

        var cond = builder.Method.CreateBlock();
        cond.SetName("rangeCond");
        var body = builder.Method.CreateBlock();
        body.SetName("rangeBody");
        var after = builder.Method.CreateBlock();
        after.SetName("rangeAfter");

        builder.Block.SetBranch(cond);

        builder.SetPosition(cond);
        var more = builder.CreateCmp(CompareOp.Slt, builder.CreateLoad(index), builder.CreateLoad(count));
        cond.SetBranch(new BranchInst(more, body, after));

        builder.SetPosition(body);
        var value = builder.CreateAdd(builder.CreateLoad(from),
            builder.CreateMul(builder.CreateLoad(index), builder.CreateLoad(step)));

        builder.CreateArrayStore(builder.CreateLoad(array), builder.CreateLoad(index), value, type, false);
        builder.CreateStore(index, builder.CreateAdd(builder.CreateLoad(index), ConstInt.CreateI(1)));
        builder.Block.SetBranch(cond);

        // The array is the value of the expression, so following instructions belong to the block after the loop.
        builder.SetPosition(after);

        return ArrayExpressionResult(builder.CreateLoad(array), type, expected, compilation);
    }

    // A decimal literal is built from its digits: the mantissa becomes a `System.Decimal` through its `long`
    // constructor, and a scale is applied by dividing by the matching power of ten. Both steps are exact for a written
    // number, and the value does not depend on the culture of the machine that compiles or runs it.
    private static Value CreateDecimalLiteral(decimal value, BodyCompilation compilation)
    {
        var bits = decimal.GetBits(value);
        var scale = (bits[3] >> 16) & 0xFF;
        var negative = (bits[3] & unchecked((int)0x80000000)) != 0;

        // The mantissa is the number without its decimal point: shifting it by the scale makes it an integer.
        long mantissa;
        try
        {
            mantissa = checked((long)decimal.Truncate(value * PowerOfTen(scale)));
        }
        catch (OverflowException)
        {
            return new Undef(PrimType.Void);
        }

        var resolver = compilation.Driver.Compilation.Module.Resolver;
        var decimalType = resolver.FindType("System.Decimal");

        if (decimalType is null)
        {
            return new Undef(PrimType.Void);
        }

        var fromLong = decimalType.FindMethod(".ctor",
            new MethodSig(PrimType.Void, [new TypeSig(PrimType.Int64)]));

        var parts = compilation.Builder.CreateNewObj(fromLong, ConstInt.CreateL(mantissa));

        if (scale == 0)
        {
            return parts;
        }

        var divisor = (long)PowerOfTen(scale);
        var divisorValue = compilation.Builder.CreateNewObj(fromLong, ConstInt.CreateL(divisor));

        // A decimal is divided by its own operator, not by the float division the IR offers.
        if (!decimalType.TryGetOperator("/", out var divide, decimalType, decimalType))
        {
            return new Undef(PrimType.Void);
        }

        return compilation.Builder.CreateCall(divide!, parts, divisorValue);
    }

    private static decimal PowerOfTen(int exponent)
    {
        var result = 1m;
        for (var i = 0; i < exponent; i++)
        {
            result *= 10m;
        }

        return result;
    }

    private static Value CreateUnary(UnaryOperatorExpression unary, BodyCompilation compilation)
    {
        var left = CreateValue(unary.Operand, compilation);
        if (OperatorOverloadingHelpers.TryGetOperatorAt(unary, left.ResultType, unary.Operator, out var method, left.ResultType))
        {
            return compilation.Builder.CreateCall(method!, left);
        }

        return unary.Operator switch
        {
            "+" => left,
            "-" when left.ResultType.IsInt() && unary.Kind == UnaryOperatorKind.Prefix => compilation.Builder.Emit(
                new UnaryInst(UnaryOp.Neg, left)),
            "-" when left.ResultType.IsFloat() && unary.Kind == UnaryOperatorKind.Prefix => compilation.Builder.Emit(
                new UnaryInst(UnaryOp.FNeg, left)),
            // A bool is stored as an integer, so a bitwise not would produce an int. Negating it as a comparison keeps
            // the result a bool, which a condition requires.
            "!" when unary.Kind == UnaryOperatorKind.Prefix && left.ResultType == PrimType.Bool =>
                compilation.Builder.CreateEq(left, ConstInt.Create(PrimType.Bool, 0)),
            "!" when unary.Kind == UnaryOperatorKind.Prefix => compilation.Builder.Emit(
                new UnaryInst(UnaryOp.Not, left)),
            // A bitwise not flips every bit of an integer and keeps its type, so `~0u8` is 255 and not an int.
            "~" when unary.Kind == UnaryOperatorKind.Prefix && left.ResultType.IsInt() => compilation.Builder.Emit(
                new UnaryInst(UnaryOp.Not, left)),
            // `*ptr` reads the element the pointer points at, the same as `ptr[0]`.
            "*" when unary.Kind == UnaryOperatorKind.Prefix && left.ResultType is PointerType dereferenced =>
                Emitted(compilation.Builder.CreateLoad(left, dereferenced.ElemType, PointerFlags.None), compilation),
            // The built-in postfix percentage: `x%` is `x / 100`, as in the earlier macro. A type with its own
            // `percentage` operator is asked above first.
            "%" when unary.Kind == UnaryOperatorKind.Suffix && left.ResultType is PrimType number
                     && ImplicitTypeCastTable.IsNumeric(number) => compilation.Builder.CreateFDiv(left,
                ConvertTo(ConstInt.Create(PrimType.Int32, 100), number, compilation)),
            _ => throw new InvalidOperationException()
        };
    }
}

