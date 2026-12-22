using System.Reflection;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.LSP.Core;
using Socordia.Semantics.Library;
using Socordia.Semantics.Symbols;
using ClrType = System.Type;

namespace Socordia.Semantics.Binding;

// Collects the overloads a call can bind to and picks the one its arguments fit. An argument list that is still
// being typed leaves the result incomplete rather than failed, because the numbers that would decide are not there yet.
internal sealed class OverloadResolver
{
    private readonly ExpressionBinder _binder;
    private readonly TypeResolver _resolver;

    public OverloadResolver(ExpressionBinder binder, TypeResolver resolver)
    {
        _binder = binder;
        _resolver = resolver;
    }

    // The member overloads of a receiver type: the source methods of a declared type, or the reflected public methods
    // of a library type, filtered by whether the call goes through an instance or a static type.
    public IReadOnlyList<Symbol> MemberOverloads(string? receiverTypeName, string name,
        MemberAccessKind access = MemberAccessKind.All)
    {
        if (receiverTypeName is null)
            return [];

        if (_resolver.FindType(receiverTypeName) is { } type && type.Node is Declaration declaration)
        {
            var containing = _resolver.CreateSymbol(receiverTypeName, type.Unit);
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
        var libraryContaining = _resolver.CreateSymbol(receiverTypeName);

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
    public IReadOnlyList<Symbol> ConstructorOverloads(string typeName)
    {
        if (_resolver.FindType(typeName) is { } found)
        {
            if (found.Node is not ClassDeclaration type)
                return [];

            var containing = _resolver.CreateSymbol(typeName, found.Unit);

            return TypeMembers.FunctionsOf(type, _binder.Units, typeName)
                .OfType<ConstructorDefinition>()
                .Select(function => (Symbol)new MemberSymbol(function.Signature.Name.Name, SymbolKind.Constructor,
                    MemberAccessKind.Static, containing, function, found.Unit,
                    parameters: SymbolFactory.ParametersOf(function.Signature, _resolver, found.Unit)))
                .ToList();
        }

        var libraryContaining = _resolver.CreateSymbol(typeName);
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
    // the top-level functions and the aliases.
    public OverloadResult ResolveAt(AstNode node, CompilationUnit unit, int? argumentCount = null,
        IReadOnlyList<string?>? argumentNames = null)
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
            ReceiverAccess.Free => FunctionOverloads(name),
            ReceiverAccess.StaticType when receiver is not null && name == "new" => ConstructorOverloads(receiver),
            ReceiverAccess.StaticType => MemberOverloads(receiver, name, MemberAccessKind.Static),
            _ => MemberOverloads(receiver, name, MemberAccessKind.Instance)
        };

        return Resolve(candidates, argumentCount, name, argumentNames);
    }

    // The receiver type name and the kind of access a call or access is made on, for `receiver.Method(...)` or
    // `Type::Method(...)`.
    private (string? Receiver, ReceiverAccess Access) ReceiverOf(AstNode node, CompilationUnit unit)
    {
        AstNode? access = node;
        if (node is CallExpression call)
            access = call.Parent;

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
        IReadOnlyList<string?>? argumentNames = null)
    {
        if (argumentCount is null)
            return new OverloadResult(null, candidates, [], BindingResult.Incomplete, []);

        if (candidates.Count == 0)
            return new OverloadResult(null, [], [], BindingResult.Error,
                [new SemanticDiagnostic("SM0001", $"No declaration of '{name}' is in scope.")]);

        var matching = candidates.Where(candidate => Accepts(candidate, argumentCount.Value)).ToList();
        if (matching.Count == 0)
            return new OverloadResult(null, candidates, [], BindingResult.Error,
                [new SemanticDiagnostic("SM0002", $"No overload of '{name}' takes {argumentCount.Value} arguments.")]);

        var selected = matching.OrderBy(candidate => candidate.Parameters.Count).First();
        return new OverloadResult(selected, matching, Map(selected, argumentCount.Value, argumentNames),
            BindingResult.Success, []);
    }

    public static IReadOnlyList<string?> ArgumentNames(CallExpression call) =>
        call.Arguments.Select(argument => argument is NamedArgument named ? named.Name : null).ToList();

    private static bool Accepts(Symbol candidate, int count)
    {
        var parameters = candidate.Parameters;
        var hasParams = parameters.Any(parameter => parameter.IsParams);
        var required = parameters.Count(parameter => !parameter.IsOptional && !parameter.IsParams);

        return ArgumentBinder.AcceptsArgumentCount(required, parameters.Count, hasParams, count);
    }

    private static IReadOnlyList<ArgumentMapping> Map(Symbol selected, int count, IReadOnlyList<string?>? names)
    {
        var argumentNames = new string?[count];
        for (var i = 0; i < count; i++)
            argumentNames[i] = names is not null && i < names.Count ? names[i] : null;

        var parameters = selected.Parameters.OrderBy(parameter => parameter.Position).ToArray();
        var shapes = parameters
            .Select(parameter => new ArgumentParameter(parameter.Name,
                !parameter.IsOptional && !parameter.IsParams, parameter.IsParams))
            .ToArray();
        var hasParameterNames = shapes.All(shape => !string.IsNullOrEmpty(shape.Name));

        if (ArgumentBinder.TryBind(argumentNames, shapes, hasParameterNames, out var binding, out _))
        {
            return Enumerable.Range(0, count)
                .Select(index => new ArgumentMapping(index, parameters[binding.ParameterOf[index]],
                    argumentNames[index]))
                .ToList();
        }

        // Keep the best-effort map for invalid calls, so language-server features can still highlight partial input.
        var mapping = new List<ArgumentMapping>(count);
        var position = 0;

        for (var i = 0; i < count; i++)
        {
            var named = argumentNames[i];
            var parameter = named is not null
                ? selected.Parameters.FirstOrDefault(candidate => candidate.Name == named)
                : selected.Parameters.FirstOrDefault(candidate => !candidate.IsParams && candidate.Position == position)
                  ?? selected.Parameters.FirstOrDefault(candidate => candidate.IsParams && position >= candidate.Position);

            mapping.Add(new ArgumentMapping(i, parameter, named));
            if (named is null)
                position++;
        }

        return mapping;
    }
}
