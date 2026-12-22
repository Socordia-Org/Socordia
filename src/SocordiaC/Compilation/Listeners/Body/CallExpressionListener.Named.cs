using Cilica.AsmIO;
using Cilica.IR;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.TypeNames;
using Socordia.Semantics.Binding;
using Socordia.Semantics.Library;
using SocordiaC.Compilation.Scoping;
using System.Collections.Immutable;
using System.Reflection;

namespace SocordiaC.Compilation.Listeners.Body;

public partial class CallExpressionListener
{
    private sealed record NamedBoundCandidate(MethodDesc Method, ArgumentBinding Binding, int ReceiverCount);

    private sealed class NamedResolution
    {
        public int RawCount { get; set; }
        public List<NamedBoundCandidate> Bound { get; } = [];
        public List<(MethodDesc Method, IReadOnlyList<ArgumentBindingFailure> Failures)> BindingFailures { get; } = [];
        public int TypeFailures { get; set; }
    }

    private void ListenToNamedCall(BodyCompilation context, CallExpression node)
    {
        var arguments = node.Arguments.ToList();
        var access = node.Parent is BinaryOperatorExpression binary && ReferenceEquals(binary.Right, node)
            ? binary
            : null;

        Value? receiver = null;
        if (access is { Operator: "." } && access.Left is not SuperExpression)
        {
            receiver = Utils.CreateValue(access.Left, context);
            EmitUnattached(context, receiver);
        }

        var expectedArguments = ExpectedNamedArgumentTypes(context, node, arguments, access, receiver);
        var sourceValues = new Value[arguments.Count];

        for (var source = 0; source < arguments.Count; source++)
        {
            var valueNode = arguments[source] is NamedArgument named ? named.Value : arguments[source];
            var expectedSource = expectedArguments is { } expected && source < expected.Length
                ? expected[source]
                : null;
            var value = Utils.CreateValue(valueNode, context, expected: expectedSource);
            EmitUnattached(context, value);
            sourceValues[source] = value;
        }

        if (access is { Operator: "::" })
        {
            CompileNamedStaticExternal(context, node, arguments, access, sourceValues);
            return;
        }

        if (access is { Operator: "." })
        {
            if (access.Left is SuperExpression)
            {
                CompileNamedSuper(context, node, arguments, access, sourceValues);
            }
            else
            {
                CompileNamedInstance(context, node, arguments, access, receiver!, sourceValues);
            }

            return;
        }

        CompileNamedFreeFunction(context, node, arguments, sourceValues);
    }

    private static void EmitUnattached(BodyCompilation context, Value value)
    {
        if (value is Instruction { Block: null } instruction)
        {
            context.Builder.Emit(instruction);
        }
    }

    private static TypeDesc?[]? ExpectedNamedArgumentTypes(BodyCompilation context, CallExpression node,
        IReadOnlyList<AstNode> arguments, BinaryOperatorExpression? access, Value? receiver)
    {
        if (access is { Operator: "::" })
        {
            var type = ResolveType(access.Left, context);
            if (type is null)
            {
                return null;
            }

            IEnumerable<MethodDesc> members = type is GenericParamType parameter
                ? ConstraintStaticMethods(parameter, node.Callee.Name)
                : type is TypeDefOrSpec declared ? TypeMethods(declared) : [];
            if (node.Callee.Name == "new")
            {
                return FindExpectedNamedTypes(context, node, arguments,
                    members.Where(method => method.IsConstructor), 1);
            }

            var statics = members.Where(method => method.Name == node.Callee.Name && method.IsStatic).ToList();
            var expected = FindExpectedNamedTypes(context, node, arguments, statics, 0);
            if (expected is not null)
            {
                return expected;
            }

            if (type is GenericParamType)
            {
                return null;
            }

            var extensions = ExtensionMethods.Named(node.Callee.Name)
                .Where(method => Utils.IsExtensionInScope(node, method.DeclaringType.Namespace)
                                 && method.ParamSig.Count > 0 && method.ParamSig[0].Type == type);
            return FindExpectedNamedTypes(context, node, arguments, extensions, 0);
        }

        if (access is { Operator: "." })
        {
            if (access.Left is SuperExpression)
            {
                var baseType = Utils.BaseTypeForSuper(access.Left, context);
                if (baseType is null)
                {
                    return null;
                }

                return FindExpectedNamedTypes(context, node, arguments, Utils.InstanceMethods(baseType)
                    .Where(method => method.Name == node.Callee.Name && !method.IsStatic && !method.IsConstructor), 1);
            }

            if (receiver is not null && RuntimeTypeOf(receiver, context) is { } type)
            {
                var instanceMethods = Utils.InstanceMethods(type)
                    .Where(method => method.Name == node.Callee.Name && !method.IsStatic && !method.IsConstructor);
                var expected = FindExpectedNamedTypes(context, node, arguments, instanceMethods, 1);
                if (expected is not null)
                {
                    return expected;
                }
            }

            var extensions = ExtensionMethods.Named(node.Callee.Name)
                .Where(method => Utils.IsExtensionInScope(node, method.DeclaringType.Namespace));
            return FindExpectedNamedTypes(context, node, arguments, extensions, 1);
        }

        var containing = context.ContainingType.Methods
            .Where(method => method.Name == node.Callee.Name && method.IsStatic);
        var freeExpected = FindExpectedNamedTypes(context, node, arguments, containing, 0);
        if (freeExpected is not null)
        {
            return freeExpected;
        }

        var module = context.Driver.Compilation.Module;
        var referenced = Utils.VisibleNamespaces(node)
            .Select(ns => module.Resolver.FindType($"{ns}.Globals"))
            .OfType<TypeDef>()
            .SelectMany(type => type.Methods.Where(method => method.Name == node.Callee.Name && method.IsStatic));
        freeExpected = FindExpectedNamedTypes(context, node, arguments, referenced, 0);
        if (freeExpected is not null)
        {
            return freeExpected;
        }

        if (PrintAliases.TryGetTarget(node.Callee.Name, out var aliasType, out var aliasTarget)
            && module.Resolver.FindType(aliasType) is TypeDef console)
        {
            return FindExpectedNamedTypes(context, node, arguments,
                console.Methods.Where(method => method.Name == aliasTarget && method.IsStatic), 0);
        }

        return null;
    }

    private static TypeDesc?[]? FindExpectedNamedTypes(BodyCompilation context, CallExpression node,
        IReadOnlyList<AstNode> arguments, IEnumerable<MethodDesc> methods, int receiverCount)
    {
        foreach (var candidate in ExpectedCandidates(node, methods, context))
        {
            if (!NamedArgumentBinder.TryBind(candidate, arguments, receiverCount, out var binding, out _))
            {
                continue;
            }

            var expected = new TypeDesc?[arguments.Count];
            for (var source = 0; source < arguments.Count; source++)
            {
                var index = binding.ParameterOf[source] + receiverCount;
                if (index < 0 || index >= candidate.ParamSig.Count)
                {
                    continue;
                }

                var type = candidate.ParamSig[index].Type;
                if (binding.Kinds[source] == ArgumentBindingKind.ParamsElement && type is ArrayType array)
                {
                    type = array.ElemType;
                }
                else if (binding.Kinds[source] == ArgumentBindingKind.ParamsElement && type is MDArrayType mdArray)
                {
                    type = mdArray.ElemType;
                }

                expected[source] = type;
            }

            return expected;
        }

        return null;
    }

    private static NamedResolution ResolveNamedCandidates(CallExpression node,
        IReadOnlyList<MethodDesc> rawMethods, IReadOnlyList<AstNode> arguments,
        IReadOnlyList<Value> sourceValues, BodyCompilation context, int receiverCount,
        Value? extensionReceiver = null)
    {
        var resolution = new NamedResolution();

        foreach (var raw in rawMethods)
        {
            resolution.RawCount++;

            if (!NamedArgumentBinder.TryBind(raw, arguments, receiverCount, out var binding, out var failures))
            {
                resolution.BindingFailures.Add((raw, failures));
                continue;
            }

            var genericParameters = Utils.MethodTypeParameters(raw);
            MethodDesc? candidate = raw;

            if (genericParameters.Count > 0)
            {
                candidate = node.TypeArguments.Count == 0 || node.TypeArguments.Count < genericParameters.Count
                    ? SpecializeNamedInferred(node, raw, binding, sourceValues, context, receiverCount,
                        WrittenTypeArguments(node, context), extensionReceiver)
                    : SpecializeExplicit(node, raw, context, reportErrors: false);
            }
            else if (node.TypeArguments.Count > 0)
            {
                candidate = null;
            }

            if (candidate is null
                || !Utils.AcceptsNamedArguments(candidate, binding, sourceValues, receiverCount,
                    extensionReceiver))
            {
                resolution.TypeFailures++;
                continue;
            }

            resolution.Bound.Add(new NamedBoundCandidate(candidate, binding, receiverCount));
        }

        return resolution;
    }

    private static MethodDesc? SpecializeNamedInferred(CallExpression node, MethodDesc method,
        ArgumentBinding binding, IReadOnlyList<Value> sourceValues, BodyCompilation context,
        int receiverCount, IReadOnlyList<TypeDesc>? given = null, Value? extensionReceiver = null)
    {
        var genericParameters = Utils.MethodTypeParameters(method);
        if (genericParameters.Count == 0)
        {
            return method;
        }

        var inferred = new Dictionary<int, TypeDesc>();
        for (var index = 0; given is not null && index < given.Count && index < genericParameters.Count; index++)
        {
            inferred[index] = given[index];
        }

        if (extensionReceiver is not null)
        {
            if (method.ParamSig.Count == 0
                || !TryUnify(method.ParamSig[0].Type, extensionReceiver.ResultType,
                    genericParameters.Count, inferred))
            {
                return null;
            }
        }

        var paramsElementSources = new List<int>();
        for (var source = 0; source < sourceValues.Count; source++)
        {
            if (binding.Kinds[source] == ArgumentBindingKind.ParamsElement)
            {
                paramsElementSources.Add(source);
            }
        }

        for (var source = 0; source < sourceValues.Count; source++)
        {
            var value = sourceValues[source];
            if (value is Undef)
            {
                return null;
            }

            var parameterIndex = binding.ParameterOf[source] + receiverCount;
            if (parameterIndex < 0 || parameterIndex >= method.ParamSig.Count)
            {
                return null;
            }

            var parameterType = method.ParamSig[parameterIndex].Type;
            var pattern = parameterType;

            if (binding.Kinds[source] == ArgumentBindingKind.ParamsElement)
            {
                if (parameterType is not (ArrayType or MDArrayType))
                {
                    return null;
                }

                var normalForm = paramsElementSources.Count == 1
                                 && value.ResultType is ArrayType or MDArrayType
                                 && parameterType is ArrayType or MDArrayType;
                if (!normalForm)
                {
                    pattern = parameterType is ArrayType array ? array.ElemType : ((MDArrayType)parameterType).ElemType;
                }
            }

            if (!TryUnify(pattern, value.ResultType, genericParameters.Count, inferred))
            {
                return null;
            }
        }

        var resolved = ImmutableArray.CreateBuilder<TypeDesc>(genericParameters.Count);
        for (var index = 0; index < genericParameters.Count; index++)
        {
            if (inferred.TryGetValue(index, out var type))
            {
                resolved.Add(type);
                continue;
            }

            var defaultType = Utils.MethodTypeParameterDefault(method, index, resolved,
                context.Builder.Method.Definition.DeclaringType);
            if (defaultType is null)
            {
                return null;
            }

            resolved.Add(defaultType);
        }

        var typeArguments = resolved.ToImmutable();
        if (!Utils.MethodTypeArgumentsSatisfyConstraints(method, typeArguments,
                context.Builder.Method.Definition.DeclaringType.Module, null))
        {
            return null;
        }

        try
        {
            return method.GetSpec(typeArguments);
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    private static bool IsExactNamedCandidate(NamedBoundCandidate candidate, IReadOnlyList<Value> sourceValues,
        Value? extensionReceiver = null)
    {
        if (extensionReceiver is not null)
        {
            if (candidate.Method.ParamSig.Count == 0
                || candidate.Method.ParamSig[0].Type != extensionReceiver.ResultType)
            {
                return false;
            }
        }

        for (var source = 0; source < sourceValues.Count; source++)
        {
            var index = candidate.Binding.ParameterOf[source] + candidate.ReceiverCount;
            if (index < 0 || index >= candidate.Method.ParamSig.Count)
            {
                return false;
            }

            var type = candidate.Method.ParamSig[index].Type;
            if (candidate.Binding.Kinds[source] == ArgumentBindingKind.ParamsElement)
            {
                if (type is ArrayType array)
                {
                    type = array.ElemType;
                }
                else if (type is MDArrayType mdArray)
                {
                    type = mdArray.ElemType;
                }
            }

            if (type != sourceValues[source].ResultType)
            {
                return false;
            }
        }

        return true;
    }

    private static NamedBoundCandidate PickNamedCandidate(IReadOnlyList<NamedBoundCandidate> candidates,
        IReadOnlyList<Value> sourceValues, Value? extensionReceiver = null) =>
        OverloadPicker.PickExactFirst(candidates,
            candidate => IsExactNamedCandidate(candidate, sourceValues, extensionReceiver))!;

    private static void ValidateNamedByref(IReadOnlyList<AstNode> arguments,
        IReadOnlyList<Value> sourceValues, NamedBoundCandidate candidate)
    {
        for (var source = 0; source < sourceValues.Count; source++)
        {
            var index = candidate.Binding.ParameterOf[source] + candidate.ReceiverCount;
            if (index < 0 || index >= candidate.Method.ParamSig.Count)
            {
                continue;
            }

            if (candidate.Method.ParamSig[index].Type is ByrefType
                && sourceValues[source] is not LoadInst
                && sourceValues[source].ResultType is not ByrefType)
            {
                arguments[source].AddError("A value that is not a variable cannot be passed to a reference parameter");
            }
        }
    }

    private static Func<int, Value?> CallerValueProvider(MethodDesc method, CallExpression node,
        IReadOnlyList<AstNode> arguments, int receiverCount)
    {
        return index =>
        {
            if (method is not MethodDef definition || definition.Params.IsDefaultOrEmpty)
            {
                return null;
            }

            var declared = index + receiverCount;
            if (declared < 0 || declared >= definition.Params.Length)
            {
                return null;
            }

            var attribs = definition.Params[declared].GetCustomAttribs(false);
            var list = arguments as List<AstNode> ?? arguments.ToList();

            if (CallerMarker(attribs, "CallerArgumentExpressionAttribute") is { } expressionOf)
            {
                var text = SourceTextBoundTo(definition, expressionOf, list, receiverCount);
                return text is null ? null : Utils.CreateLiteral(text);
            }

            if (CallerMarker(attribs, "CallerArgumentNameAttribute") is { } nameOf)
            {
                var name = NameBoundTo(definition, nameOf, list, receiverCount);
                return name is null ? null : Utils.CreateLiteral(name);
            }

            return null;
        };
    }

    private static void ReportNamedResolutionFailure(NamedResolution resolution, CallExpression node,
        IReadOnlyList<AstNode> arguments, string fallback)
    {
        if (resolution.TypeFailures == 0 && resolution.BindingFailures.Count > 0)
        {
            var best = resolution.BindingFailures
                .Where(failure => failure.Failures.Count > 0)
                .OrderBy(failure => failure.Failures.Count)
                .FirstOrDefault();
            if (best.Failures is not null)
            {
                NamedArgumentBinder.ReportFailures(node, arguments, best.Failures);
                return;
            }
        }

        node.AddError(fallback);
    }

    private void CompileNamedStaticTarget(BodyCompilation context, CallExpression node,
        IReadOnlyList<AstNode> arguments, IReadOnlyList<Value> sourceValues, NamedBoundCandidate chosen)
    {
        ValidateNamedByref(arguments, sourceValues, chosen);
        var converted = Utils.ConvertNamedArguments(chosen.Method, chosen.Binding, sourceValues, context, 0,
            CallerValueProvider(chosen.Method, node, arguments, 0));
        CallInstruction = context.Builder.CreateCall(chosen.Method, converted);
    }

    private void CompileNamedConstrainedStatic(BodyCompilation context, CallExpression node,
        IReadOnlyList<AstNode> arguments, IReadOnlyList<Value> sourceValues, GenericParamType parameter)
    {
        var raw = ConstraintStaticMethods(parameter, node.Callee.Name).ToList();
        var resolution = ResolveNamedCandidates(node, raw, arguments, sourceValues, context, 0);
        if (resolution.Bound.Count > 0)
        {
            var chosen = PickNamedCandidate(resolution.Bound, sourceValues);
            ValidateNamedByref(arguments, sourceValues, chosen);
            var converted = Utils.ConvertNamedArguments(chosen.Method, chosen.Binding, sourceValues, context, 0,
                CallerValueProvider(chosen.Method, node, arguments, 0));
            var call = context.Builder.CreateCall(chosen.Method, converted);
            call.Constraint = parameter;
            CallInstruction = call;
            return;
        }

        if (resolution.RawCount > 0)
        {
            ReportNamedResolutionFailure(resolution, node, arguments,
                $"No matching static function '{node.Callee.Name}' on type parameter '{parameter.Name}'");
        }
        else
        {
            node.AddError($"Type parameter '{parameter.Name}' has no constraint declaring static function " +
                          $"'{node.Callee.Name}'");
        }
    }

    private void CompileNamedFreeFunction(BodyCompilation context, CallExpression node,
        IReadOnlyList<AstNode> arguments, IReadOnlyList<Value> sourceValues)
    {
        var containingType = context.ContainingType;
        var containingRaw = containingType.Methods
            .Where(method => method.Name == node.Callee.Name && method.IsStatic)
            .ToList();
        var containingResolution = ResolveNamedCandidates(node, containingRaw, arguments, sourceValues, context, 0);
        if (containingResolution.Bound.Count > 0)
        {
            CompileNamedStaticTarget(context, node, arguments, sourceValues,
                PickNamedCandidate(containingResolution.Bound, sourceValues));
            return;
        }

        var module = context.Driver.Compilation.Module;
        var referencedRaw = Utils.VisibleNamespaces(node)
            .Select(ns => module.Resolver.FindType($"{ns}.Globals"))
            .OfType<TypeDef>()
            .SelectMany(type => type.Methods.Where(method => method.Name == node.Callee.Name && method.IsStatic))
            .ToList();
        var referencedResolution = ResolveNamedCandidates(node, referencedRaw, arguments, sourceValues, context, 0);
        if (referencedResolution.Bound.Count > 0)
        {
            CompileNamedStaticTarget(context, node, arguments, sourceValues,
                PickNamedCandidate(referencedResolution.Bound, sourceValues));
            return;
        }

        if (PrintAliases.TryGetTarget(node.Callee.Name, out var aliasType, out var aliasTarget)
            && module.Resolver.FindType(aliasType) is TypeDef console)
        {
            var consoleRaw = console.Methods
                .Where(method => method.Name == aliasTarget && method.IsStatic)
                .ToList();
            var consoleResolution = ResolveNamedCandidates(node, consoleRaw, arguments, sourceValues, context, 0);
            if (consoleResolution.Bound.Count > 0)
            {
                CompileNamedStaticTarget(context, node, arguments, sourceValues,
                    PickNamedCandidate(consoleResolution.Bound, sourceValues));
                return;
            }
        }

        if (containingRaw.Count > 0 && MissingTypeArgumentWithoutDefault(node, containingType) is { } missing)
        {
            node.AddError($"Generic function '{node.Callee}' needs {missing.Count} type argument(s); " +
                          $"'{missing.Parameter}' has no default");
            return;
        }

        if (containingResolution.RawCount > 0)
        {
            ReportNamedResolutionFailure(containingResolution, node, arguments,
                $"No matching overload of '{node.Callee}' for the given argument types");
        }
        else if (referencedResolution.RawCount > 0)
        {
            ReportNamedResolutionFailure(referencedResolution, node, arguments,
                $"No matching overload of '{node.Callee}' for the given argument types");
        }
        else
        {
            node.AddError($"Function {node.Callee} not found");
        }
    }

    private void CompileNamedStaticExternal(BodyCompilation context, CallExpression node,
        IReadOnlyList<AstNode> arguments, BinaryOperatorExpression access, IReadOnlyList<Value> sourceValues)
    {
        var type = ResolveType(access.Left, context);
        if (type is null && node.Callee.Name == "new" && Utils.TypeNameOf(access.Left) is not GenericTypeName)
        {
            type = Utils.ResolveUnboundGenericType(access.Left, context, expected, [.. sourceValues]);
        }

        if (type is null)
        {
            if (!access.Left.Errors.Any())
            {
                var typeName = Utils.TypeNameOf(access.Left);
                if (node.Callee.Name == "new" && typeName is not null && typeName is not GenericTypeName
                    && Utils.FindGenericTypeDefinitions(context.Driver.Compilation.Module, access.Left, typeName).Count > 0)
                {
                    access.AddError($"The type arguments of '{access.Left}' cannot be inferred here; write them explicitly");
                }
                else
                {
                    access.AddError($"'{access.Left}' is not a type");
                }
            }

            return;
        }

        if (node.Callee.Name == "new")
        {
            var constructors = type.Methods.Where(method => method.IsConstructor).ToList();
            var resolution = ResolveNamedCandidates(node, constructors, arguments, sourceValues, context, 1);
            if (resolution.Bound.Count > 0)
            {
                var chosen = PickNamedCandidate(resolution.Bound, sourceValues);
                ValidateNamedByref(arguments, sourceValues, chosen);
                var converted = Utils.ConvertNamedArguments(chosen.Method, chosen.Binding, sourceValues, context, 1,
                    CallerValueProvider(chosen.Method, node, arguments, 1));
                CallInstruction = context.Builder.CreateNewObj(chosen.Method, converted);
                return;
            }

            if (sourceValues.Count == 0 && type.IsValueType)
            {
                CallInstruction = context.Builder.CreateDefaultOf(type);
                return;
            }

            ReportNamedResolutionFailure(resolution, node, arguments,
                $"No constructor of '{type}' matches the given arguments");
            return;
        }

        if (type is GenericParamType parameter)
        {
            CompileNamedConstrainedStatic(context, node, arguments, sourceValues, parameter);
            return;
        }

        if (type.IsInterface && type is TypeDefOrSpec declaredInterface
            && TypeMethods(declaredInterface).Any(member => member.IsStatic && member.Name == node.Callee.Name))
        {
            node.AddError($"Cannot call static interface member '{node.Callee.Name}' on interface '{type.Name}'; " +
                          "call it through a type parameter constrained to it");
            return;
        }

        var members = type is TypeDefOrSpec declared ? TypeMethods(declared) : [];
        var staticRaw = members.Where(method => method.Name == node.Callee.Name && method.IsStatic).ToList();
        var staticResolution = ResolveNamedCandidates(node, staticRaw, arguments, sourceValues, context, 0);
        if (staticResolution.Bound.Count > 0)
        {
            CompileNamedStaticTarget(context, node, arguments, sourceValues,
                PickNamedCandidate(staticResolution.Bound, sourceValues));
            return;
        }

        NamedResolution? extensionResolution = null;
        var extensionRaw = ExtensionMethods.Named(node.Callee.Name)
            .Where(method => Utils.IsExtensionInScope(node, method.DeclaringType.Namespace)
                             && method.ParamSig.Count > 0 && method.ParamSig[0].Type == type)
            .ToList();
        if (extensionRaw.Count > 0)
        {
            extensionResolution = ResolveNamedCandidates(node, extensionRaw, arguments, sourceValues, context, 0);
            if (extensionResolution.Bound.Count > 0)
            {
                CompileNamedStaticTarget(context, node, arguments, sourceValues,
                    PickNamedCandidate(extensionResolution.Bound, sourceValues));
                return;
            }
        }

        if (staticResolution.RawCount > 0)
        {
            ReportNamedResolutionFailure(staticResolution, node, arguments,
                $"No matching static function '{node.Callee.Name}' on '{type}'");
        }
        else if (extensionResolution is { RawCount: > 0 })
        {
            ReportNamedResolutionFailure(extensionResolution, node, arguments,
                $"No matching static function '{node.Callee.Name}' on '{type}'");
        }
        else
        {
            node.AddError($"No matching static function '{node.Callee.Name}' on '{type}'");
        }
    }

    private static TypeDesc? RuntimeTypeOf(Value instance, BodyCompilation context)
    {
        if (instance.ResultType is ByrefType byRef)
        {
            return byRef.ElemType is TypeDefOrSpec byRefType
                ? byRefType
                : Utils.ImportRuntimeType(byRef.ElemType, context);
        }

        return instance.ResultType is TypeDefOrSpec type
            ? type
            : Utils.ImportRuntimeType(instance.ResultType, context);
    }

    private void CompileNamedInstance(BodyCompilation context, CallExpression node,
        IReadOnlyList<AstNode> arguments, BinaryOperatorExpression access, Value instance,
        IReadOnlyList<Value> sourceValues)
    {
        var type = RuntimeTypeOf(instance, context);
        NamedResolution? instanceResolution = null;

        if (type is not null)
        {
            var instanceRaw = Utils.InstanceMethods(type)
                .Where(method => method.Name == node.Callee.Name && !method.IsStatic && !method.IsConstructor)
                .ToList();
            instanceResolution = ResolveNamedCandidates(node, instanceRaw, arguments, sourceValues, context, 1);
            if (instanceResolution.Bound.Count > 0)
            {
                var chosen = PickNamedCandidate(instanceResolution.Bound, sourceValues);
                ValidateNamedByref(arguments, sourceValues, chosen);

                var receiver = instance;
                if (type.IsValueType)
                {
                    receiver = Utils.StorageOf(access.Left, context) ?? Spill(context, type, instance);
                }

                var dispatched = type.IsInterface
                    || (!type.IsValueType && chosen.Method.Attribs.HasFlag(MethodAttributes.Virtual));
                var converted = Utils.ConvertNamedArguments(chosen.Method, chosen.Binding, sourceValues, context, 1,
                    CallerValueProvider(chosen.Method, node, arguments, 1));

                CallInstruction = dispatched
                    ? context.Builder.CreateCallVirt(chosen.Method, [receiver, .. converted])
                    : context.Builder.CreateCall(chosen.Method, [receiver, .. converted]);
                return;
            }
        }
        else if (instance.ResultType is not (ArrayType or MDArrayType))
        {
            CompileNamedFreeFunction(context, node, arguments, sourceValues);
            return;
        }

        NamedResolution? extensionResolution = null;
        var extensionRaw = ExtensionMethods.Named(node.Callee.Name)
            .Where(method => Utils.IsExtensionInScope(node, method.DeclaringType.Namespace))
            .ToList();
        if (extensionRaw.Count > 0)
        {
            var receiver = instance.ResultType is ByrefType byRef
                ? context.Builder.CreateLoad(instance, byRef.ElemType, PointerFlags.None)
                : instance;
            extensionResolution = ResolveNamedCandidates(node, extensionRaw, arguments, sourceValues, context, 1,
                receiver);

            if (extensionResolution.Bound.Count > 0)
            {
                var exact = extensionResolution.Bound
                    .Where(candidate => IsExactNamedCandidate(candidate, sourceValues, receiver))
                    .ToList();
                if (exact.Count > 1)
                {
                    node.AddError($"Ambiguous extension method '{node.Callee.Name}': " +
                                  $"{string.Join(" and ", exact.Select(m => $"{m.Method.DeclaringType.Namespace}.{m.Method.DeclaringType.Name}"))} both fit");
                    return;
                }

                var chosen = PickNamedCandidate(extensionResolution.Bound, sourceValues, receiver);
                ValidateNamedByref(arguments, sourceValues, chosen);
                var convertedReceiver = Utils.ConvertToParameter(receiver, chosen.Method.ParamSig[0].Type, context);
                var converted = Utils.ConvertNamedArguments(chosen.Method, chosen.Binding, sourceValues, context, 1,
                    CallerValueProvider(chosen.Method, node, arguments, 1));
                CallInstruction = context.Builder.CreateCall(chosen.Method, [convertedReceiver, .. converted]);
                return;
            }
        }

        if (type is null)
        {
            if (extensionResolution is { RawCount: > 0 })
            {
                ReportNamedResolutionFailure(extensionResolution, node, arguments,
                    $"An array has no member '{node.Callee.Name}'");
            }
            else
            {
                node.AddError($"An array has no member '{node.Callee.Name}'");
            }

            return;
        }

        if (instanceResolution is { RawCount: > 0 })
        {
            ReportNamedResolutionFailure(instanceResolution, node, arguments,
                $"No matching member '{node.Callee.Name}' on '{type.Name}'");
        }
        else if (extensionResolution is { RawCount: > 0 })
        {
            ReportNamedResolutionFailure(extensionResolution, node, arguments,
                $"No matching member '{node.Callee.Name}' on '{type.Name}'");
        }
        else
        {
            node.AddError($"No matching member '{node.Callee.Name}' on '{type.Name}'");
        }
    }

    private void CompileNamedSuper(BodyCompilation context, CallExpression node,
        IReadOnlyList<AstNode> arguments, BinaryOperatorExpression access, IReadOnlyList<Value> sourceValues)
    {
        var baseType = Utils.BaseTypeForSuper(access.Left, context);
        if (baseType is null)
        {
            return;
        }

        var raw = Utils.InstanceMethods(baseType)
            .Where(method => method.Name == node.Callee.Name && !method.IsStatic && !method.IsConstructor)
            .ToList();
        var resolution = ResolveNamedCandidates(node, raw, arguments, sourceValues, context, 1);
        if (resolution.Bound.Count > 0)
        {
            var chosen = PickNamedCandidate(resolution.Bound, sourceValues);
            if (chosen.Method.Attribs.HasFlag(MethodAttributes.Abstract))
            {
                node.AddError($"Cannot call abstract member '{node.Callee.Name}' through 'super'");
                return;
            }

            ValidateNamedByref(arguments, sourceValues, chosen);
            var converted = Utils.ConvertNamedArguments(chosen.Method, chosen.Binding, sourceValues, context, 1,
                CallerValueProvider(chosen.Method, node, arguments, 1));
            CallInstruction = context.Builder.CreateCall(chosen.Method, [context.SelfValue, .. converted]);
            return;
        }

        ReportNamedResolutionFailure(resolution, node, arguments,
            $"No matching member '{node.Callee.Name}' on base type '{baseType.Name}'");
    }
}
