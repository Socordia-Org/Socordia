using Socordia.CodeAnalysis;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.Parsing;
using Socordia.Core.CompilerService;
using Socordia.Core.CompilerService.Templates;
using Socordia.LSP.Core;
using Socordia.Semantics.Binding;
using Socordia.Semantics.Library;
using Socordia.Semantics.Modules;
using Socordia.Semantics.Symbols;
using ClrType = System.Type;

namespace Socordia.Semantics;

/// <summary>
/// The semantic view of one document at one position: what a name refers to, what type an expression has, which
/// members a receiver offers and which overload a call binds to. Queries never throw on incomplete code; they answer
/// with the part that is known and mark the result incomplete or failed.
/// </summary>
public sealed class SemanticModel
{
    private readonly TypeResolver _resolver;
    private readonly ExpressionBinder _binder;
    private readonly OverloadResolver _overloads;
    private readonly CancellationToken _cancellation;

    internal SemanticModel(ISemanticCompilation compilation, CompilationUnit unit, IReadOnlyList<AstNode> matchings,
        int offset, CancellationToken cancellationToken = default)
    {
        Compilation = compilation;
        Unit = unit;
        Matchings = matchings;
        Offset = offset;
        _cancellation = cancellationToken;
        _resolver = new TypeResolver(compilation.Units, compilation.Assemblies);
        _binder = new ExpressionBinder(compilation.Units, _resolver);
        _overloads = new OverloadResolver(_binder, _resolver);
    }

    /// <summary>
    /// Gets the token that cancels queries on this model.
    /// </summary>
    public CancellationToken CancellationToken => _cancellation;

    /// <summary>
    /// Gets the compilation this model belongs to.
    /// </summary>
    public ISemanticCompilation Compilation { get; }

    /// <summary>
    /// Gets the compilation unit this model binds.
    /// </summary>
    public CompilationUnit Unit { get; }

    /// <summary>
    /// Gets the identifier of the document behind <see cref="Unit"/>.
    /// </summary>
    public DocumentId Document => DocumentId.Of(Unit);

    /// <summary>
    /// Gets the declarations the cursor position sits in, innermost first, as the language server finds them for a
    /// completion request. They decide whether a private member is visible and which implement block is open.
    /// </summary>
    public IReadOnlyList<AstNode> Matchings { get; }

    /// <summary>
    /// Gets the offset of the cursor in the document.
    /// </summary>
    public int Offset { get; }

    /// <summary>
    /// Gets the symbol information for a syntax node, resolving calls to their selected overload.
    /// </summary>
    /// <param name="node">The node to resolve, or <see langword="null"/>.</param>
    public SymbolInfo GetSymbolInfo(AstNode? node)
    {
        _cancellation.ThrowIfCancellationRequested();
        if (node is null)
            return SymbolInfo.None;

        switch (node)
        {
            case CallExpression call:
            {
                var result = _overloads.ResolveAt(call, Unit, call.Arguments.Count(),
                    OverloadResolver.ArgumentNames(call));
                return new SymbolInfo(result.Selected, result.Candidates, result.Result);
            }
            case Declaration declaration:
            {
                var symbol = SymbolOf(new BoundNode(Unit, declaration, DeclarationNames.Of(declaration) ?? string.Empty));
                return new SymbolInfo(symbol, CandidatesOf(new BoundNode(Unit, declaration, symbol.Name), symbol),
                    BindingResult.Success);
            }
            case Identifier or BinaryOperatorExpression:
            {
                var name = node switch
                {
                    Identifier identifier => identifier.Name,
                    BinaryOperatorExpression binary => AstShapes.MemberNameOf(binary.Right),
                    _ => null
                };

                return name is null ? SymbolInfo.None : ResolveName(node, name);
            }
            default:
                return SymbolInfo.None;
        }
    }

    /// <summary>
    /// Resolves a name written at a cursor node: a local or parameter in scope, a member of a receiver, a top-level
    /// declaration, an alias or a type. Incomplete code yields an incomplete result rather than an exception.
    /// </summary>
    /// <param name="cursorNode">The node at the cursor position, when there is one.</param>
    /// <param name="name">The name to resolve.</param>
    public SymbolInfo ResolveName(AstNode? cursorNode, string name)
    {
        _cancellation.ThrowIfCancellationRequested();
        if (string.IsNullOrEmpty(name))
            return SymbolInfo.None;

        var bound = _binder.Resolve(Unit,
            cursorNode is Identifier identifier ? AstShapes.CursorOf(identifier) : cursorNode, name);

        if (bound is not null)
        {
            var symbol = SymbolOf(bound);
            return new SymbolInfo(symbol, CandidatesOf(bound, symbol), BindingResult.Success);
        }

        if (PrintAliases.Is(name))
        {
            var aliases = PrintAliases.Symbols(name);
            return new SymbolInfo(aliases.FirstOrDefault(), aliases, BindingResult.Success);
        }

        // A type name written in an expression or a signature does not bind to a local declaration, so the
        // type is looked up directly; a library type has no declaration in the documents at all.
        if (_resolver.FindTypeDeclaration(Unit, name) is { } type)
        {
            var symbol = SymbolFactory.FromDeclaration(type.Node, type.Unit, _resolver);
            return new SymbolInfo(symbol, [symbol], BindingResult.Success);
        }

        if (LibraryIndex.LibraryTypeNamed(name, _resolver.Assemblies) is { } clr)
            return new SymbolInfo(
                new Symbol(name, SymbolKind.Type, type: TypeResolver.FromClrType(clr)), [], BindingResult.Success);

        return new SymbolInfo(null, [], BindingResult.Incomplete);
    }

    /// <summary>
    /// Gets the type of a syntax node, resolving both declared types and expression types.
    /// </summary>
    /// <param name="node">The node to inspect, or <see langword="null"/>.</param>
    public TypeInfo GetTypeInfo(AstNode? node)
    {
        _cancellation.ThrowIfCancellationRequested();
        if (node is null)
            return TypeInfo.None;

        if (node is Declaration declaration)
        {
            if (declaration is VariableStatement variable && AstShapes.TypeDisplay(variable.Type) is null)
            {
                var inferred = TypeOfExpression(variable.Initializer, out var inferenceResult);
                return new TypeInfo(inferred, inferred, inferenceResult);
            }

            var bound = new BoundNode(Unit, declaration, DeclarationNames.Of(declaration) ?? string.Empty);
            return TypeInfo.Of(_resolver.CreateSymbolOrNull(_binder.DeclaredTypeOf(bound), Unit));
        }

        var type = TypeOfExpression(node, out var bindingResult);
        if (type is null)
            return new TypeInfo(null, null, bindingResult);

        var expected = ContextualTypes.Expected(node, Unit, _binder, _resolver, call => GetOverloads(call));
        return TypeInfo.Of(type, bindingResult, expected is not null && SemanticTypeRules.CanAssignTo(type, expected)
            ? expected : null);
    }

    private TypeSymbol? TypeOfExpression(AstNode node, out BindingResult result)
    {
        var call = node switch
        {
            CallExpression direct => direct,
            BinaryOperatorExpression { Operator: "." or "::", Right: CallExpression memberCall } => memberCall,
            _ => null
        };
        if (call is not null)
        {
            var binding = GetOverloads(call);
            if (binding.Selected?.Type is { } returnType && binding.Result == BindingResult.Success)
            {
                result = BindingResult.Success;
                return returnType;
            }
            if (binding.Candidates.Count != 0 && binding.Result != BindingResult.Success)
            {
                result = binding.Result;
                return null;
            }
        }

        var fallback = _resolver.CreateSymbolOrNull(_binder.TypeOf(node, Unit), Unit);
        result = fallback is null ? BindingResult.Error : BindingResult.Success;
        return fallback;
    }

    /// <summary>
    /// Gets the type a receiver expression written in the source has: <c>p</c> for a <c>Point p</c>, <c>Point</c>
    /// for <c>Point</c>, and the element type of a <c>for</c> loop variable.
    /// </summary>
    /// <param name="receiver">The receiver text.</param>
    /// <param name="offset">The cursor offset to resolve at, or the model offset when omitted.</param>
    public TypeSymbol? GetReceiverType(string receiver, int? offset = null)
    {
        _cancellation.ThrowIfCancellationRequested();
        return _resolver.CreateSymbolOrNull(_binder.ReceiverTypeText(Unit, receiver, Matchings, offset ?? Offset), Unit);
    }

    /// <summary>
    /// Gets the names visible at a position: bindings of the enclosing scopes already declared, the fields of the
    /// enclosing type and the declarations of the document. Imported documents are passed in by the caller because
    /// the import rules live with the language server.
    /// </summary>
    /// <param name="position">The offset in the document to find the symbols at.</param>
    /// <param name="filter">The completion filter applied to the symbols.</param>
    /// <param name="imported">The callback supplying symbols from imported documents, when there are any.</param>
    public IReadOnlyList<Symbol> GetSymbolsInScope(int position, CompletionFilter filter = CompletionFilter.All,
        Func<CompilationUnit, IEnumerable<Symbol>>? imported = null)
    {
        _cancellation.ThrowIfCancellationRequested();
        return ScopeBuilder.SymbolsInScope(Unit, position, filter, imported);
    }

    /// <summary>
    /// Gets the named elements of a tuple type, in order, with the type of each element. The list is empty for a type
    /// that is not a tuple, and for a tuple whose elements have no names.
    /// </summary>
    /// <param name="tupleType">The type to read the element names from.</param>
    public IReadOnlyList<(string Name, string Type)> GetTupleElements(TypeSymbol? tupleType)
    {
        _cancellation.ThrowIfCancellationRequested();
        return ExpressionBinder.NamedTupleElements(tupleType?.Display);
    }

    /// <summary>
    /// Whether a type is a sequence a query can read. A type is one when it has the `Where` and `Select` methods a query
    /// calls, or when it is one of the known sequence types, such as an array, an ImmutableArray or an IEnumerable.
    /// </summary>
    /// <param name="type">The type to check.</param>
    public bool IsSequenceType(TypeSymbol? type)
    {
        _cancellation.ThrowIfCancellationRequested();
        if (type is null)
            return false;

        if (KnownSequenceTypes.Contains(SequenceTypeName(type.Display)))
            return true;

        var members = GetMembers(type).Members;
        return members.Any(member => member.Kind == SymbolKind.Method && member.Name == "Where")
               && members.Any(member => member.Kind == SymbolKind.Method && member.Name == "Select");
    }

    // The known sequence types by their generic name, without the type arguments and the namespace.
    private static readonly HashSet<string> KnownSequenceTypes =
        ["[]", "IEnumerable", "IEnumerator", "List", "IList", "ICollection", "IReadOnlyList", "IReadOnlyCollection", "ImmutableArray"];

    // The name of a display type without its type arguments, so `List<i32>` is `List`. An array `i32[]` is an array.
    private static string SequenceTypeName(string display)
    {
        if (display.EndsWith("[]", StringComparison.Ordinal))
            return "[]";

        var open = display.IndexOf('<', StringComparison.Ordinal);
        return open < 0 ? display : display[..open];
    }

    /// <summary>
    /// Gets the members a receiver of that type offers: fields, properties, events and methods of a source type
    /// together with the extension members an implement block adds to it, or the reflected members of a library type.
    /// </summary>
    /// <param name="receiver">The receiver type.</param>
    /// <param name="access">The access kind to include.</param>
    public MemberResult GetMembers(TypeSymbol? receiver, MemberAccessKind access = MemberAccessKind.Instance)
    {
        _cancellation.ThrowIfCancellationRequested();
        if (receiver is null)
            return MemberResult.None;

        var typeName = receiver.Display;
        var simple = AstShapes.SimpleTypeNameOf(typeName);
        var found = receiver.IsLibrary ? null : receiver.Declaration is Declaration bound && _resolver.UnitOf(bound) is { } owner
            ? new BoundNode(owner, bound, simple) : _resolver.FindTypeDeclaration(Unit, typeName);
        var implementations = TypeMembers.ImplementationsOf(_resolver.Units, typeName)
            .Where(implementation =>
            {
                var context = _resolver.UnitOf(implementation);
                var target = _resolver.CreateSymbol(implementation.Target.ToString(), context);
                return found is not null ? ReferenceEquals(target.Declaration, found.Node)
                    : receiver.IsLibrary && target.Equals(receiver);
            }).ToList();
        var inImplement = Matchings.OfType<ImplementationDeclaration>().Any(implementations.Contains);

        var members = new List<MemberSymbol>();
        var typeIsStatic = found?.Node is ClassDeclaration classDeclaration
                           && classDeclaration.HasModifier(Modifier.Static);

        if (found?.Node is Declaration type)
        {
            foreach (var member in type.Children.OfType<Declaration>())
                AddMember(members, member, found.Unit, receiver, access, inImplement, isExtension: false,
                    typeIsStatic);
        }

        foreach (var implementation in implementations)
        {
            var implementationUnit = _resolver.UnitOf(implementation) ?? Unit;
            foreach (var member in implementation.Members.OfType<Declaration>())
                AddMember(members, member, implementationUnit, receiver, access, inImplement, isExtension: true,
                    typeIsStatic);
        }

        if (found is null)
            AddLibraryMembers(members, receiver, typeName, simple, access);

        var distinct = members.DistinctBy(member =>
            (member.Name, member.Kind, member.Access, member.IsExtension, member.Declaration)).ToList();
        return new MemberResult(distinct, receiver, access,
            distinct.Count > 0 ? BindingResult.Success : BindingResult.Error);
    }

    /// <summary>
    /// Gets the overloads of a member of a type, as signature help and overload completion need them. A declared type
    /// offers its source members and modern library types offer their reflected public methods.
    /// </summary>
    /// <param name="receiverTypeName">The written receiver type name.</param>
    /// <param name="name">The member name.</param>
    /// <param name="access">The access kind to include.</param>
    public IReadOnlyList<Symbol> GetMemberOverloads(string? receiverTypeName, string name,
        MemberAccessKind access = MemberAccessKind.All)
    {
        _cancellation.ThrowIfCancellationRequested();
        return _overloads.MemberOverloads(receiverTypeName, name, access, Unit);
    }

    /// <summary>
    /// Gets the top-level functions with that name together with the <c>print</c> and <c>println</c> aliases, and
    /// the free functions a referenced library carries for the namespaces in scope.
    /// </summary>
    /// <param name="name">The function name.</param>
    /// <param name="libraryNamespaces">The library namespaces in scope, when there are any.</param>
    public IReadOnlyList<Symbol> GetFunctionOverloads(string name, IEnumerable<string>? libraryNamespaces = null)
    {
        _cancellation.ThrowIfCancellationRequested();
        return _overloads.FunctionOverloads(name, libraryNamespaces);
    }

    /// <summary>
    /// Gets the free functions a referenced library carries for the namespaces in scope, together with the print
    /// aliases the completion catalog offers.
    /// </summary>
    /// <param name="libraryNamespaces">The library namespaces in scope, when there are any.</param>
    public IReadOnlyList<Symbol> GetLibraryFunctions(IEnumerable<string>? libraryNamespaces = null)
    {
        _cancellation.ThrowIfCancellationRequested();
        var symbols = new List<Symbol>();
        symbols.AddRange(PrintAliases.Symbols("print"));
        symbols.AddRange(PrintAliases.Symbols("println"));

        if (libraryNamespaces is not null)
            symbols.AddRange(_overloads.LibraryFunctionsIn(libraryNamespaces).Select(_overloads.FreeFunctionSymbol));

        return symbols;
    }

    /// <summary>
    /// Gets the mixins the open documents declare and the mixins the referenced libraries carry. A source mixin wins
    /// over a library mixin with the same name, because the compiler expands that one.
    /// </summary>
    public IReadOnlyList<MixinCandidate> GetMixins()
    {
        _cancellation.ThrowIfCancellationRequested();
        var items = new Dictionary<string, MixinCandidate>(StringComparer.Ordinal);

        foreach (var unit in Compilation.Units)
        {
            foreach (var mixin in unit.Declarations.Children.OfType<MixinDeclaration>())
            {
                var kinds = MixinKinds.None;
                foreach (var kind in mixin.TargetKinds)
                    kinds |= MixinKindNames.Parse(kind);

                items[mixin.Name] = new MixinCandidate(mixin.Name, null, kinds, false, mixin, Unit: unit);
            }
        }

        foreach (var mixin in LibraryIndex.MixinTypes(Compilation.Assemblies))
        {
            if (!items.ContainsKey(mixin.Name))
                items[mixin.Name] = new MixinCandidate(mixin.Name, mixin.Namespace, mixin.Kinds, true,
                    Template: mixin.Template);
        }

        return items.Values.OrderBy(mixin => mixin.Name, StringComparer.Ordinal).ToList();
    }

    /// <summary>
    /// Gets the unit types and unit groups visible in this document: those of the visible open documents and those
    /// the referenced libraries declare in a module the document imports.
    /// </summary>
    public IReadOnlyList<UnitCandidate> GetUnits()
    {
        _cancellation.ThrowIfCancellationRequested();
        var currentModule = ModuleNames.Of(Unit);
        var imports = ModuleNames.ImportedModules(Unit, Compilation.Units, Compilation.Assemblies);
        var units = new List<UnitCandidate>();

        foreach (var unit in Compilation.Units)
        {
            if (!IsVisible(unit, currentModule, imports))
                continue;

            foreach (var declaration in unit.Declarations.Children)
            {
                switch (declaration)
                {
                    case UnitDeclaration unitDeclaration:
                        units.Add(new UnitCandidate(unitDeclaration.Name, ModuleNames.Of(unit), false,
                            $"unit {unitDeclaration.Name} of {unitDeclaration.Type}"));
                        break;

                    case UnitGroupDeclaration group:
                        units.Add(new UnitCandidate(group.Name, ModuleNames.Of(unit), true,
                            $"unit_group {group.Name} of {group.UnderlyingType}"));
                        break;
                }
            }
        }

        foreach (var unit in LibraryIndex.UnitTypes(Compilation.Assemblies))
        {
            if (IsVisible(unit.Namespace, currentModule, imports))
                units.Add(new UnitCandidate(unit.Name, unit.Namespace, unit.IsGroup, unit.Declaration));
        }

        return units
            .DistinctBy(unit => unit.Name)
            .OrderBy(unit => unit.Name, StringComparer.Ordinal)
            .ToList();
    }

    private static bool IsVisible(CompilationUnit declaring, string? currentModule, IReadOnlySet<string> imports)
    {
        var module = ModuleNames.Of(declaring);
        return string.IsNullOrEmpty(module)
               || string.Equals(module, currentModule, StringComparison.Ordinal)
               || imports.Contains(module);
    }

    private static bool IsVisible(string? module, string? currentModule, IReadOnlySet<string> imports) =>
        string.IsNullOrEmpty(module)
        || string.Equals(module, currentModule, StringComparison.Ordinal)
        || imports.Contains(module);

    /// <summary>
    /// Gets the constructors of a declared class or a library type.
    /// </summary>
    /// <param name="typeName">The written type name.</param>
    public IReadOnlyList<Symbol> GetConstructorOverloads(string typeName)
    {
        _cancellation.ThrowIfCancellationRequested();
        return _overloads.ConstructorOverloads(typeName, Unit);
    }

    /// <summary>
    /// Resolves the overloads for a call node or other bindable node at the current position.
    /// </summary>
    /// <param name="node">The node to resolve, or <see langword="null"/>.</param>
    /// <param name="argumentCount">The argument count to use, or the node's own argument count when omitted.</param>
    public OverloadResult GetOverloads(AstNode? node, int? argumentCount = null)
    {
        _cancellation.ThrowIfCancellationRequested();
        if (node is null)
            return OverloadResult.None();

        if (node is CallExpression call)
            return _overloads.ResolveAt(call, Unit, argumentCount ?? call.Arguments.Count(),
                OverloadResolver.ArgumentNames(call));

        return _overloads.ResolveAt(node, Unit, argumentCount);
    }

    /// <summary>
    /// Resolves a call expression strictly against the supplied candidate symbols using the shared argument-binding,
    /// applicability, exactness and ranking rules.
    /// </summary>
    /// <param name="call">The call expression to resolve.</param>
    /// <param name="candidates">The candidate symbols in scope for the call.</param>
    /// <param name="preferCurrentModule">
    /// Whether applicable candidates declared in the current module shadow imported applicable candidates.
    /// </param>
    public OverloadResult GetOverloads(CallExpression call, IEnumerable<Symbol> candidates,
        bool preferCurrentModule = false)
    {
        _cancellation.ThrowIfCancellationRequested();
        return _overloads.ResolveCall(call, candidates, Unit, preferCurrentModule);
    }

    /// <summary>
    /// Gets the explicit module declaration of this document, or <see langword="null"/> when it declares none.
    /// </summary>
    public ModuleSymbol? GetDeclaredModule()
    {
        _cancellation.ThrowIfCancellationRequested();
        return ModuleResolution.GetDeclaredModule(Unit);
    }

    /// <summary>
    /// Gets the explicit import directives of this document in source order.
    /// </summary>
    public IReadOnlyList<ModuleImportInfo> GetImports()
    {
        _cancellation.ThrowIfCancellationRequested();
        return ModuleResolution.GetImports(Unit);
    }

    /// <summary>
    /// Resolves the single document declaring an exact import path, or <see langword="null"/> if wildcard, missing, or ambiguous.
    /// </summary>
    /// <param name="import">The import directive to resolve.</param>
    public CompilationUnit? ResolveImportTarget(ModuleImportInfo import)
    {
        _cancellation.ThrowIfCancellationRequested();
        return ModuleResolution.ResolveUniqueImportTarget(import.Path, import.Wildcard, Compilation.Units);
    }

    /// <summary>
    /// Gets the diagnostics recorded on the bound compilation unit.
    /// </summary>
    public IReadOnlyList<SemanticDiagnostic> Diagnostics
    {
        get
        {
            _cancellation.ThrowIfCancellationRequested();
            var diagnostics = new List<SemanticDiagnostic>();

            foreach (var message in Unit.Messages)
            {
                var severity = message.Severity switch
                {
                    MessageSeverity.Error => SemanticDiagnosticSeverity.Error,
                    MessageSeverity.Warning => SemanticDiagnosticSeverity.Warning,
                    _ => SemanticDiagnosticSeverity.Info
                };

                SourceSpan? span = message.Range is { } range
                    ? new SourceSpan(range.File.Name, range.StartIndex, range.StartIndex + range.Length)
                    : null;

                diagnostics.Add(new SemanticDiagnostic(message.Code ?? "SC", message.Text, severity, span));
            }

            return diagnostics;
        }
    }

    private void AddMember(List<MemberSymbol> members, Declaration member, CompilationUnit unit, TypeSymbol receiver,
        MemberAccessKind access, bool inImplement, bool isExtension, bool typeIsStatic)
    {
        var kind = member switch
        {
            FunctionDefinition function
                when function is ConstructorDefinition or DestructorDefinition or FinalizerDefinition => (SymbolKind?)null,
            FunctionDefinition => SymbolKind.Method,
            VariableStatement => SymbolKind.Field,
            PropertyDeclaration => SymbolKind.Property,
            EventDeclaration => SymbolKind.Event,
            EnumMemberDeclaration => SymbolKind.EnumMember,
            _ => null
        };

        if (kind is null)
            return;

        var symbol = SymbolFactory.FromDeclaration(member, unit, _resolver, receiver, typeIsStatic);
        if (symbol.IsPrivate && !inImplement)
            return;

        var memberAccess = symbol.IsStatic || kind.Value == SymbolKind.EnumMember
            ? MemberAccessKind.Static
            : MemberAccessKind.Instance;

        if (access != MemberAccessKind.All && memberAccess != access)
            return;

        members.Add(new MemberSymbol(symbol.Name, kind.Value, memberAccess, receiver, member, unit, symbol.Type,
            symbol.IsPrivate, symbol.MixinOrigin, symbol.ClrType, symbol.ClrMember, symbol.Parameters, isExtension));
    }

    private void AddLibraryMembers(List<MemberSymbol> members, TypeSymbol receiver, string typeName, string simple,
        MemberAccessKind access)
    {
        var libraryType = receiver.ClrType ?? LibraryIndex.LibraryTypeNamed(simple, _resolver.Assemblies);
        if (libraryType is null || LibraryIndex.MembersOf(typeName, _resolver.Assemblies) is not { } library)
            return;

        var accesses = access == MemberAccessKind.All
            ? new[] { MemberAccessKind.Instance, MemberAccessKind.Static }
            : new[] { access };

        foreach (var current in accesses)
        {
            var isStatic = current == MemberAccessKind.Static;
            var methods = isStatic ? library.StaticMethods : library.InstanceMethods;
            var values = isStatic ? library.StaticValues : library.InstanceValues;
            var properties = isStatic ? library.StaticProperties : library.InstanceProperties;

            foreach (var name in methods)
                members.Add(new MemberSymbol(name, SymbolKind.Method, current, receiver, clrType: libraryType));

            foreach (var name in values)
            {
                if (members.Any(member => member.Name == name && member.Access == current))
                    continue;

                var kind = properties?.Contains(name) == true ? SymbolKind.Property : SymbolKind.Field;
                var valueType = _resolver.CreateSymbolOrNull(LibraryIndex.ValueType(typeName, name, _resolver.Assemblies), Unit);
                members.Add(new MemberSymbol(name, kind, current, receiver, type: valueType, clrType: libraryType));
            }
        }
    }

    private Symbol SymbolOf(BoundNode bound)
    {
        var containingType = ContainingTypeOf(bound.Node);
        var symbol = SymbolFactory.FromDeclaration(bound.Node, bound.Unit, _resolver, containingType);

        if (symbol.Type is null && _binder.DeclaredTypeOf(bound) is { } display
            && _resolver.CreateSymbolOrNull(display, bound.Unit) is { } type)
            return new Symbol(symbol.Name, symbol.Kind, symbol.Declaration, symbol.Unit, type, symbol.ContainingType,
                symbol.IsStatic, symbol.IsPrivate, symbol.MixinOrigin, symbol.ClrType, symbol.ClrMember,
                symbol.Parameters);

        return symbol;
    }

    private IReadOnlyList<Symbol> CandidatesOf(BoundNode bound, Symbol symbol)
    {
        if (bound.Node is not FunctionDefinition function)
            return [symbol];

        var name = function.Signature.Name.Name;
        if (ContainingTypeOf(function) is { } containing)
        {
            var members = _overloads.MemberOverloads(containing.Display, name);
            return members.Count > 0 ? members : [symbol];
        }

        var functions = _overloads.FunctionOverloads(name);
        return functions.Count > 0 ? functions : [symbol];
    }

    // The type a declaration is a member of: its enclosing type declaration, or the type an implement block extends.
    private TypeSymbol? ContainingTypeOf(AstNode node)
    {
        for (var current = node.HasParent ? node.Parent : null; current is not null;
             current = current.HasParent ? current.Parent : null)
        {
            switch (current)
            {
                case ClassDeclaration or StructDeclaration or InterfaceDeclaration or EnumDeclaration
                    or UnionDeclaration or BitFieldDeclaration:
                    return _resolver.CreateSymbol(DeclarationNames.Of((Declaration)current) ?? "unknown", Unit);
                case ImplementationDeclaration implementation:
                    return _resolver.CreateSymbol(TypeNameSyntax.LastSegment(implementation.Target.ToString()), Unit);
            }
        }

        return null;
    }
}
