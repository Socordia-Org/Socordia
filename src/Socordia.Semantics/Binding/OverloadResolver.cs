using System.Reflection;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.LSP.Core;
using Socordia.Semantics.Library;
using Socordia.Semantics.Symbols;

namespace Socordia.Semantics.Binding;

// Collects the overloads a call can bind to and picks the one its arguments fit. Uses the same core argument-binding,
// applicability, exactness and strict selection primitives as the compiler. An argument list that is still being typed
// or contains an argument whose type is unknown leaves the result incomplete rather than failed or guessed.
internal sealed class OverloadResolver
{
    private readonly ExpressionBinder _binder;
    private readonly TypeResolver _resolver;

    private sealed record BoundCandidate(Symbol Symbol, ArgumentBinding Binding, bool UsesParamsExpandedForm,
        int OmittedOptionalCount);

    public OverloadResolver(ExpressionBinder binder, TypeResolver resolver)
    {
        _binder = binder;
        _resolver = resolver;
    }

    // The member overloads of a receiver type: the source methods of a declared type, or the reflected public methods
    // of a library type, filtered by whether the call goes through an instance or a static type.
    public IReadOnlyList<Symbol> MemberOverloads(string? receiverTypeName, string name,
        MemberAccessKind access = MemberAccessKind.All, CompilationUnit? context = null)
    {
        if (receiverTypeName is null)
            return [];

        var lookup = context is not null
            ? _resolver.FindTypeDeclaration(context, receiverTypeName)
            : _resolver.FindType(receiverTypeName);

        if (lookup is { } type && type.Node is Declaration declaration)
        {
            var containing = _resolver.CreateSymbol(receiverTypeName, context ?? type.Unit);
            var staticType = declaration.HasModifier(Modifier.Static);

            return TypeMembers.FunctionsOf(declaration, _binder.Units, receiverTypeName)
                .Where(function => function is not ConstructorDefinition and not DestructorDefinition
                    and not FinalizerDefinition)
                .Where(function => function.Signature.Name.Name == name)
                .Select(function => SymbolFactory.FromDeclaration(function, type.Unit, _resolver, containing))
                .Where(symbol => access == MemberAccessKind.All
                    || (symbol.IsStatic || staticType) == (access == MemberAccessKind.Static))
                .ToList();
        }

        var members = new List<Symbol>();
        var libraryContaining = _resolver.CreateSymbol(receiverTypeName, context);

        if (access is MemberAccessKind.All or MemberAccessKind.Instance)
            members.AddRange(LibraryMethodSymbols(receiverTypeName, name, isStatic: false, libraryContaining));

        if (access is MemberAccessKind.All or MemberAccessKind.Static)
            members.AddRange(LibraryMethodSymbols(receiverTypeName, name, isStatic: true, libraryContaining));

        return members;
    }

    private IEnumerable<Symbol> LibraryMethodSymbols(string receiverTypeName, string name, bool isStatic,
        TypeSymbol containing)
    {
        var methods = LibraryIndex.MethodsOf(receiverTypeName, name, isStatic, _resolver.Assemblies)
            .Where(method => !method.IsSpecialName && !method.IsGenericMethodDefinition)
            .DistinctBy(method => string.Join(",", method.GetParameters().Select(parameter => parameter.ParameterType)));

        foreach (var method in methods)
        {
            var declaring = method.DeclaringType;
            var returnType = method.ReturnType == typeof(void) ? null : TypeResolver.FromClrType(method.ReturnType);

            yield return new MemberSymbol(method.Name, SymbolKind.Method,
                isStatic ? MemberAccessKind.Static : MemberAccessKind.Instance, containing,
                type: returnType, clrType: declaring, clrMember: method,
                parameters: PrintAliases.ParametersOf(method));
        }
    }

    // The constructors of a declared class or a library type. An enum has no constructor, so only classes and
    // library types are looked at here.
    public IReadOnlyList<Symbol> ConstructorOverloads(string typeName, CompilationUnit? context = null)
    {
        var lookup = context is not null
            ? _resolver.FindTypeDeclaration(context, typeName)
            : _resolver.FindType(typeName);

        if (lookup is { } found)
        {
            if (found.Node is not Declaration type ||
                found.Node is not (ClassDeclaration or StructDeclaration))
                return [];

            var containing = _resolver.CreateSymbol(typeName, context ?? found.Unit);

            return TypeMembers.FunctionsOf(type, _binder.Units, typeName)
                .OfType<ConstructorDefinition>()
                .Select(function => (Symbol)new MemberSymbol(function.Signature.Name.Name, SymbolKind.Constructor,
                    MemberAccessKind.Static, containing, function, found.Unit,
                    parameters: SymbolFactory.ParametersOf(function.Signature, _resolver, found.Unit)))
                .ToList();
        }

        var libraryContaining = _resolver.CreateSymbol(typeName, context);
        return LibraryIndex.ConstructorsOf(typeName, _resolver.Assemblies)
            .Select(constructor => (Symbol)new MemberSymbol(".ctor", SymbolKind.Constructor,
                MemberAccessKind.Static, libraryContaining,
                type: constructor.DeclaringType is { } declaring ? TypeResolver.FromClrType(declaring) : null,
                clrType: constructor.DeclaringType, clrMember: constructor,
                parameters: PrintAliases.ParametersOf(constructor)))
            .ToList();
    }

    // The top-level functions of the documents with that name, the print and println aliases, and the free
    // functions the libraries carry for the namespaces in scope.
    public IReadOnlyList<Symbol> FunctionOverloads(string name, IEnumerable<string>? libraryNamespaces = null)
    {
        var symbols = new List<Symbol>();

        foreach (var unit in _binder.Units)
        {
            foreach (var function in unit.Declarations.Children.OfType<FunctionDefinition>())
            {
                if (function is ConstructorDefinition or DestructorDefinition or FinalizerDefinition)
                    continue;

                if (function.Signature.Name.Name == name)
                    symbols.Add(SymbolFactory.FromDeclaration(function, unit, _resolver));
            }
        }

        symbols.AddRange(PrintAliases.Symbols(name));

        if (libraryNamespaces is not null)
        {
            foreach (var method in LibraryFunctionsIn(libraryNamespaces, name))
                symbols.Add(FreeFunctionSymbol(method));
        }

        return symbols;
    }

    public IReadOnlyList<MethodInfo> LibraryFunctionsIn(IEnumerable<string> libraryNamespaces, string? name = null)
    {
        var methods = new List<MethodInfo>();

        foreach (var @namespace in libraryNamespaces.Distinct(StringComparer.Ordinal))
        {
            var found = name is null
                ? LibraryIndex.FreeFunctionsIn(@namespace, _resolver.Assemblies)
                : LibraryIndex.FreeFunctionMethods(@namespace, name, _resolver.Assemblies);

            methods.AddRange(found.DistinctBy(method => method.Name + "/" + method.GetParameters().Length
                + ":" + string.Join(",",
                    method.GetParameters().Select(parameter => parameter.ParameterType.FullName))));
        }

        return methods;
    }

    public Symbol FreeFunctionSymbol(MethodInfo method)
    {
        var returnType = method.ReturnType == typeof(void)
            ? null
            : TypeResolver.FromClrType(method.ReturnType);

        return new Symbol(method.Name, SymbolKind.Function, type: returnType, isStatic: true,
            clrType: method.DeclaringType, clrMember: method,
            parameters: PrintAliases.ParametersOf(method));
    }

    // The overloads a call or a name binds against: a member call resolves on the receiver's type, a free call over
    // the visible top-level functions and the aliases.
    public OverloadResult ResolveAt(AstNode node, CompilationUnit unit, int? argumentCount = null,
        IReadOnlyList<string?>? argumentNames = null, IReadOnlyList<TypeSymbol?>? argumentTypes = null,
        HashSet<AstNode>? visiting = null)
    {
        var name = node switch
        {
            CallExpression call => call.Callee.Name,
            Identifier identifier => identifier.Name,
            BinaryOperatorExpression binary => AstShapes.MemberNameOf(binary.Right),
            FunctionDefinition function => function.Signature.Name.Name,
            _ => null
        };

        if (name is null)
            return OverloadResult.None();

        if (node is FunctionDefinition functionNode)
            return new OverloadResult(
                SymbolFactory.FromDeclaration(functionNode, unit, _resolver), [], [], BindingResult.Success, []);

        var (receiver, accessKind) = ReceiverOf(node, unit);

        IReadOnlyList<Symbol> candidates = accessKind switch
        {
            ReceiverAccess.Free => VisibleFunctionOverloads(unit, name),
            ReceiverAccess.StaticType when receiver is not null && name == "new" => ConstructorOverloads(receiver, unit),
            ReceiverAccess.StaticType => MemberOverloads(receiver, name, MemberAccessKind.Static, unit),
            _ => MemberOverloads(receiver, name, MemberAccessKind.Instance, unit)
        };

        if (node is CallExpression callNode)
        {
            var effectiveCount = argumentCount ?? callNode.Arguments.Count();
            var effectiveNames = argumentNames ?? ArgumentNames(callNode);
            var effectiveTypes = argumentTypes ?? (argumentCount is null || argumentCount.Value == callNode.Arguments.Count()
                ? ArgumentTypes(callNode, unit, visiting ?? new HashSet<AstNode>(ReferenceEqualityComparer.Instance))
                : null);

            return Resolve(candidates, effectiveCount, name, effectiveNames, effectiveTypes, unit,
                preferCurrentModule: accessKind == ReceiverAccess.Free);
        }

        return Resolve(candidates, argumentCount, name, argumentNames, argumentTypes, unit,
            preferCurrentModule: accessKind == ReceiverAccess.Free);
    }

    // Resolves a call strictly against an explicit set of candidate symbols, using the call's argument names and types.
    public OverloadResult ResolveCall(CallExpression call, IEnumerable<Symbol> candidates, CompilationUnit unit,
        bool preferCurrentModule = false) =>
        Resolve([.. candidates], call.Arguments.Count(), call.Callee.Name, ArgumentNames(call),
            ArgumentTypes(call, unit, new HashSet<AstNode>(ReferenceEqualityComparer.Instance)), unit,
            preferCurrentModule);

    private IReadOnlyList<Symbol> VisibleFunctionOverloads(CompilationUnit unit, string name)
    {
        var currentModule = ModuleNames.Of(unit);
        var imports = ModuleNames.AllImportPathsOf(unit);

        return FunctionOverloads(name)
            .Where(symbol => symbol.Unit is null || IsVisible(symbol.Unit, currentModule, imports))
            .ToList();
    }

    private static bool IsVisible(CompilationUnit declaring, string? currentModule,
        IReadOnlyList<(string Path, bool Wildcard)> imports)
    {
        var module = ModuleNames.Of(declaring);
        return string.IsNullOrEmpty(module)
               || string.Equals(module, currentModule, StringComparison.Ordinal)
               || imports.Any(import => ModuleNames.Covers(import, module));
    }

    // The receiver type name and the kind of access a call or access is made on, for `receiver.Method(...)` or
    // `Type::Method(...)`. A call on the left side of `.` (`make().GetV()`) is a free call, not a member of itself.
    private (string? Receiver, ReceiverAccess Access) ReceiverOf(AstNode node, CompilationUnit unit)
    {
        AstNode? access = node;
        if (node is CallExpression call)
        {
            access = call.Parent;
            if (access is BinaryOperatorExpression memberAccess && !ReferenceEquals(memberAccess.Right, call))
                return (null, ReceiverAccess.Free);
        }

        if (access is BinaryOperatorExpression { Operator: "." } instance)
            return (_binder.TypeOf(instance.Left, unit), ReceiverAccess.Instance);

        if (access is BinaryOperatorExpression { Operator: "::" } staticAccess)
        {
            var typeName = AstShapes.TypeNameText(staticAccess.Left);
            return typeName is null ? (null, ReceiverAccess.Free) : (typeName, ReceiverAccess.StaticType);
        }

        return (null, ReceiverAccess.Free);
    }

    public OverloadResult Resolve(IReadOnlyList<Symbol> candidates, int? argumentCount, string name,
        IReadOnlyList<string?>? argumentNames = null, IReadOnlyList<TypeSymbol?>? argumentTypes = null,
        CompilationUnit? context = null, bool preferCurrentModule = false)
    {
        if (argumentCount is null)
            return new OverloadResult(null, candidates, [], BindingResult.Incomplete, []);

        if (candidates.Count == 0)
            return new OverloadResult(null, [], [], BindingResult.Error,
                [new SemanticDiagnostic("SM0001", $"No declaration of '{name}' is in scope.")]);

        var count = argumentCount.Value;
        var names = NormalizeArgumentNames(count, argumentNames);

        var shapeMatches = new List<BoundCandidate>();
        foreach (var candidate in candidates)
        {
            if (TryBindShape(candidate, names, out var binding))
            {
                var omitted = CountOmittedOptionals(candidate, binding);
                shapeMatches.Add(new BoundCandidate(candidate, binding,
                    UsesParamsExpandedForm(candidate, binding, argumentTypes), omitted));
            }
        }

        if (shapeMatches.Count == 0)
            return new OverloadResult(null, candidates, [], BindingResult.Error,
                [new SemanticDiagnostic("SM0002", $"No overload of '{name}' takes {count} arguments.")]);

        var shapeSymbols = shapeMatches.Select(match => match.Symbol).ToList();

        // Without argument types, we can only resolve unambiguously when exactly one candidate matches the call shape.
        if (argumentTypes is null || argumentTypes.Count < count)
        {
            if (shapeMatches.Count == 1)
            {
                var only = shapeMatches[0];
                return new OverloadResult(only.Symbol, shapeSymbols, Map(only.Symbol, only.Binding, names),
                    BindingResult.Success, []);
            }

            if (preferCurrentModule && context is not null)
            {
                var currentModule = ModuleNames.Of(context);
                var own = shapeMatches
                    .Where(match => match.Symbol.Unit is { } candidateUnit
                                    && string.Equals(ModuleNames.Of(candidateUnit), currentModule, StringComparison.Ordinal))
                    .ToList();
                if (own.Count == 1)
                {
                    return new OverloadResult(own[0].Symbol, own.Select(match => match.Symbol).ToList(),
                        Map(own[0].Symbol, own[0].Binding, names), BindingResult.Success, []);
                }
            }

            return new OverloadResult(null, shapeSymbols, [], BindingResult.Incomplete, []);
        }

        var hasUnknownType = false;
        for (var i = 0; i < count; i++)
        {
            if (argumentTypes[i] is not { } argType || SemanticTypeRules.IsUnbound(argType))
            {
                hasUnknownType = true;
                break;
            }
        }

        if (hasUnknownType)
            return new OverloadResult(null, shapeSymbols, [], BindingResult.Incomplete, []);

        var resolvedTypes = new TypeSymbol[count];
        for (var i = 0; i < count; i++)
            resolvedTypes[i] = argumentTypes[i]!;

        var applicable = shapeMatches
            .Where(match => IsApplicable(match.Symbol, match.Binding, resolvedTypes, context))
            .Select(match => match with
            {
                UsesParamsExpandedForm = UsesParamsExpandedForm(match.Symbol, match.Binding, resolvedTypes)
            })
            .ToList();

        if (applicable.Count == 0)
            return new OverloadResult(null, candidates, [], BindingResult.Error,
                [new SemanticDiagnostic("SM0003", $"No overload of '{name}' matches the given argument types.")]);

        if (preferCurrentModule && context is not null)
        {
            var currentModule = ModuleNames.Of(context);
            var own = applicable
                .Where(match => match.Symbol.Unit is { } candidateUnit
                                && string.Equals(ModuleNames.Of(candidateUnit), currentModule, StringComparison.Ordinal))
                .ToList();
            if (own.Count > 0)
                applicable = own;
        }

        var selection = OverloadPicker.SelectStrict(
            applicable,
            match => IsExact(match.Symbol, match.Binding, resolvedTypes),
            match => (match.UsesParamsExpandedForm ? 1 : 0, match.OmittedOptionalCount));

        if (selection.Result == BindingResult.Success && selection.Selected is { } winner)
        {
            return new OverloadResult(winner.Symbol, applicable.Select(match => match.Symbol).ToList(),
                Map(winner.Symbol, winner.Binding, names, resolvedTypes), BindingResult.Success, []);
        }

        var tied = selection.Matches.Select(match => match.Symbol).ToList();
        return new OverloadResult(null, tied, [], BindingResult.Ambiguous,
            [new SemanticDiagnostic("SM0004", $"Call to '{name}' is ambiguous between multiple overloads.")]);
    }

    public static IReadOnlyList<string?> ArgumentNames(CallExpression call) =>
        call.Arguments.Select(argument => argument is NamedArgument named ? named.Name : null).ToList();

    private IReadOnlyList<TypeSymbol?> ArgumentTypes(CallExpression call, CompilationUnit unit,
        HashSet<AstNode> visiting)
    {
        var types = new List<TypeSymbol?>();
        foreach (var argument in call.Arguments)
        {
            var valueNode = argument is NamedArgument named ? named.Value : argument;
            types.Add(ArgumentTypeOf(valueNode, unit, visiting));
        }

        return types;
    }

    // Resolves nested calls through ResolveAt rather than ExpressionBinder's first-by-name lookup so outer overloads
    // see the selected inner overload's return type. Cycles and unresolved inner calls return null (Incomplete).
    private TypeSymbol? ArgumentTypeOf(AstNode valueNode, CompilationUnit unit, HashSet<AstNode> visiting)
    {
        var nestedCall = valueNode switch
        {
            CallExpression call => call,
            BinaryOperatorExpression { Operator: "." or "::", Right: CallExpression memberCall } => memberCall,
            _ => null
        };

        if (nestedCall is not null)
        {
            if (!visiting.Add(nestedCall))
                return null;

            try
            {
                var nested = ResolveAt(nestedCall, unit, visiting: visiting);
                if (nested.Result != BindingResult.Success || nested.Selected is not { } selected)
                    return null;

                return selected.Kind == SymbolKind.Constructor
                    ? selected.Type ?? selected.ContainingType
                    : selected.Type;
            }
            finally
            {
                visiting.Remove(nestedCall);
            }
        }

        var display = _binder.TypeOf(valueNode, unit);
        return _resolver.CreateSymbolOrNull(display, unit);
    }

    private static string?[] NormalizeArgumentNames(int count, IReadOnlyList<string?>? argumentNames)
    {
        var names = new string?[count];
        for (var i = 0; i < count; i++)
            names[i] = argumentNames is not null && i < argumentNames.Count ? argumentNames[i] : null;
        return names;
    }

    private static bool TryBindShape(Symbol candidate, string?[] argumentNames, out ArgumentBinding binding)
    {
        var parameters = OrderedParameters(candidate);
        var shapes = parameters
            .Select(parameter => new ArgumentParameter(parameter.Name,
                !parameter.IsOptional && !parameter.IsParams, parameter.IsParams))
            .ToArray();
        var hasParameterNames = shapes.All(shape => !string.IsNullOrEmpty(shape.Name));

        return ArgumentBinder.TryBind(argumentNames, shapes, hasParameterNames, out binding, out _);
    }

    private bool IsApplicable(Symbol candidate, ArgumentBinding binding, IReadOnlyList<TypeSymbol> sourceTypes,
        CompilationUnit? context)
    {
        var parameters = OrderedParameters(candidate);
        var paramsParameter = parameters.LastOrDefault(parameter => parameter.IsParams);
        var typeParameters = TypeParameterNamesOf(candidate);

        return ArgumentTypeRules.AcceptsBoundArguments(
            binding,
            sourceTypes.Count,
            source =>
            {
                var index = binding.ParameterOf[source];
                return index >= 0 && index < parameters.Length ? parameters[index].Type : null;
            },
            paramsParameter?.Type,
            source => sourceTypes[source],
            (source, target) => SemanticTypeRules.CanAssignTo(
                source,
                target,
                isDeclaredSubtype: (src, dst) => IsDeclaredSubtype(src, dst, context),
                isTypeParameter: type => typeParameters.Contains(type.Display.Trim())),
            SemanticTypeRules.TryGetParamsElementType);
    }

    private static bool IsExact(Symbol candidate, ArgumentBinding binding, IReadOnlyList<TypeSymbol> sourceTypes)
    {
        var parameters = OrderedParameters(candidate);
        var paramsParameter = parameters.LastOrDefault(parameter => parameter.IsParams);
        var normalFormSource = paramsParameter?.Type is { } paramsType
            ? ArgumentBinder.SingleParamsArraySource(binding, source =>
                SemanticTypeRules.CanAssignTo(sourceTypes[source], paramsType))
            : -1;

        return ArgumentTypeRules.IsExactBoundArguments(
            sourceTypes.Count,
            source =>
            {
                var index = binding.ParameterOf[source];
                if (index < 0 || index >= parameters.Length)
                    return null;

                var parameterType = parameters[index].Type;
                if (parameterType is null)
                    return null;

                if (binding.Kinds[source] == ArgumentBindingKind.ParamsElement
                    && source != normalFormSource
                    && SemanticTypeRules.TryGetParamsElementType(parameterType, out var elementType))
                {
                    return elementType;
                }

                return parameterType;
            },
            source => sourceTypes[source],
            SemanticTypeRules.IsExact);
    }

    private bool IsDeclaredSubtype(TypeSymbol source, TypeSymbol target, CompilationUnit? context)
    {
        var found = source.Declaration is Declaration declaredSource
            ? new BoundNode(_resolver.UnitOf(declaredSource) ?? context ?? _resolver.Units.First(), declaredSource, source.Name)
            : (context is not null
                ? _resolver.FindTypeDeclaration(context, source.Display)
                : _resolver.FindType(source.Display));

        if (found is null)
            return false;

        var visited = new HashSet<AstNode>(ReferenceEqualityComparer.Instance);
        return InheritsOrImplements(found, target, visited);
    }

    private bool InheritsOrImplements(BoundNode current, TypeSymbol target, HashSet<AstNode> visited)
    {
        if (!visited.Add(current.Node))
            return false;

        if (current.Node is ClassDeclaration classDeclaration)
        {
            if (classDeclaration.BaseType is { } baseType)
            {
                var baseSymbol = _resolver.CreateSymbol(baseType.ToString(), current.Unit);
                if (SemanticTypeRules.IsExact(baseSymbol, target))
                    return true;

                if (_resolver.FindTypeDeclaration(current.Unit, baseType.ToString()) is { } baseNode
                    && InheritsOrImplements(baseNode, target, visited))
                    return true;
            }
        }

        return false;
    }

    private static HashSet<string> TypeParameterNamesOf(Symbol candidate)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        if (candidate.Declaration is FunctionDefinition function)
        {
            foreach (var typeParameter in function.Signature.TypeParameters)
                names.Add(typeParameter);
        }

        for (var parent = candidate.Declaration is { HasParent: true } node ? node.Parent : null;
             parent is not null;
             parent = parent.HasParent ? parent.Parent : null)
        {
            switch (parent)
            {
                case ClassDeclaration classDeclaration:
                    foreach (var typeParameter in classDeclaration.TypeParameters)
                        names.Add(typeParameter);
                    break;
                case UnionDeclaration unionDeclaration:
                    foreach (var typeParameter in unionDeclaration.TypeParameters)
                        names.Add(typeParameter);
                    break;
            }
        }

        return names;
    }

    private static bool UsesParamsExpandedForm(Symbol candidate, ArgumentBinding binding,
        IReadOnlyList<TypeSymbol?>? sourceTypes)
    {
        var parameters = OrderedParameters(candidate);
        var paramsIndex = Array.FindLastIndex(parameters, parameter => parameter.IsParams);
        if (paramsIndex < 0)
            return false;

        var elementSources = ArgumentBinder.ParamsElementSources(binding);
        if (elementSources.Count == 0)
        {
            // An omitted params argument (not passed by name or position) still binds in expanded empty-array form.
            for (var source = 0; source < binding.ParameterOf.Length; source++)
            {
                if (binding.ParameterOf[source] == paramsIndex)
                    return false;
            }

            return true;
        }

        if (sourceTypes is not null && parameters[paramsIndex].Type is { } paramsType)
        {
            var normalForm = ArgumentBinder.SingleParamsArraySource(binding, source =>
                source < sourceTypes.Count
                && sourceTypes[source] is { } sourceType
                && SemanticTypeRules.CanAssignTo(sourceType, paramsType));
            if (normalForm >= 0)
                return false;
        }

        return true;
    }

    private static int CountOmittedOptionals(Symbol candidate, ArgumentBinding binding)
    {
        var parameters = OrderedParameters(candidate);
        var bound = new bool[parameters.Length];

        foreach (var index in binding.ParameterOf)
        {
            if (index >= 0 && index < bound.Length)
                bound[index] = true;
        }

        var omitted = 0;
        for (var index = 0; index < parameters.Length; index++)
        {
            if (!bound[index] && parameters[index].IsOptional && !parameters[index].IsParams)
                omitted++;
        }

        return omitted;
    }

    private static ParameterSymbol[] OrderedParameters(Symbol candidate) =>
        candidate.Parameters.OrderBy(parameter => parameter.Position).ToArray();

    private static IReadOnlyList<ArgumentMapping> Map(Symbol selected, ArgumentBinding binding, string?[] names,
        IReadOnlyList<TypeSymbol>? sourceTypes = null)
    {
        var parameters = OrderedParameters(selected);
        var paramsParameter = parameters.LastOrDefault(parameter => parameter.IsParams);
        var normalFormSource = sourceTypes is not null && paramsParameter?.Type is { } paramsType
            ? ArgumentBinder.SingleParamsArraySource(binding, source =>
                SemanticTypeRules.CanAssignTo(sourceTypes[source], paramsType))
            : -1;

        var result = new List<ArgumentMapping>(names.Length);
        for (var index = 0; index < names.Length; index++)
        {
            var parameterIndex = binding.ParameterOf[index];
            var parameter = parameterIndex >= 0 && parameterIndex < parameters.Length
                ? parameters[parameterIndex]
                : null;
            var isParamsElement = binding.Kinds[index] == ArgumentBindingKind.ParamsElement
                                  && index != normalFormSource;
            var targetType = parameter?.Type;

            if (isParamsElement && targetType is not null
                && SemanticTypeRules.TryGetParamsElementType(targetType, out var elementType))
            {
                targetType = elementType;
            }

            result.Add(new ArgumentMapping(index, parameter, names[index], targetType, isParamsElement));
        }

        return result;
    }
}
