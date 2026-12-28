using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.TypeNames;
using Socordia.LSP.Core;
using Socordia.Semantics.Library;
using Socordia.Semantics.Symbols;
using Socordia.Semantics.Types;
using ClrType = System.Type;

namespace Socordia.Semantics.Binding;

// Turns type names into type symbols and looks type declarations up across the documents of a snapshot.
internal sealed class TypeResolver
{
    private readonly IReadOnlyList<CompilationUnit> _units;
    private readonly IReadOnlyList<string> _assemblies;

    public TypeResolver(IReadOnlyList<CompilationUnit> units, IReadOnlyList<string> assemblies)
    {
        _units = units;
        _assemblies = assemblies;
    }

    public IReadOnlyList<CompilationUnit> Units => _units;
    public IReadOnlyList<string> Assemblies => _assemblies;

    // Prefer the current module to imports; a qualified name must match its module exactly.
    public BoundNode? FindTypeDeclaration(CompilationUnit? current, string typeName)
    {
        var (name, qualifier) = TypeNameSyntax.SplitQualifiedName(AstShapes.WithoutTypeArguments(typeName));
        if (name.Length == 0)
            return null;

        var module = current is null ? null : ModuleNames.Of(current);
        var imports = current is null ? [] : ModuleNames.AllImportPathsOf(current);
        var arity = NameText.TryGetTypeArguments(typeName, out var arguments) ? arguments.Count : (int?)null;
        var matches = _units.SelectMany(unit => unit.Declarations.Children.OfType<Declaration>()
                .Where(declaration => AstShapes.IsTypeDeclaration(declaration) && DeclarationNames.Of(declaration) == name
                    && (arity is null || AcceptsArity(declaration, arity.Value)))
                .Select(declaration => (Module: ModuleNames.Of(unit), Bound: new BoundNode(unit, declaration, name))))
            .ToList();

        var candidates = qualifier is not null ? matches.Where(match => match.Module == qualifier).ToList()
            : matches.Where(match => match.Module == module).ToList();
        if (qualifier is null && candidates.Count == 0)
            candidates = matches.Where(match => imports.Any(import => ModuleNames.Covers(import, match.Module))).ToList();

        return candidates.Count == 1 ? candidates[0].Bound : null;
    }

    public BoundNode? FindType(string typeName) => FindTypeDeclaration(_units.FirstOrDefault(), typeName);

    // The document that declares the type of a name, and the module name that goes with it.
    public CompilationUnit? UnitOf(AstNode declaration) =>
        _units.FirstOrDefault(unit => unit.Declarations.Children.Contains(declaration));

    public TypeSymbol CreateSymbol(string display, CompilationUnit? current = null) =>
        CreateSymbol(display, current, completeDefaults: true);

    private TypeSymbol CreateSymbol(string display, CompilationUnit? current, bool completeDefaults)
    {
        var disjunctionDisplay = DisjunctionTypeNames.StripParentheses(display);
        if (DisjunctionTypeNames.TryParse(disjunctionDisplay, out var memberNames))
        {
            var members = memberNames
                .Select(name => CreateSymbol(DisjunctionTypeNames.StripParentheses(name), current, completeDefaults))
                .ToList();
            return new TypeSymbol(disjunctionDisplay, TypeSymbolKind.Disjunction, members: members);
        }

        if (display.StartsWith("unit ", StringComparison.Ordinal))
            return new TypeSymbol(display, TypeSymbolKind.Unit, units: [display["unit ".Length..]]);

        var bracket = display.LastIndexOf('[');
        if (bracket > 0 && display.EndsWith(']') && display[(bracket + 1)..^1].All(character => character == ','))
        {
            var element = display[..bracket].TrimEnd();
            var mutable = element.StartsWith("mut ", StringComparison.Ordinal);
            if (mutable)
                element = element[4..];
            var shape = (mutable ? "mut " : string.Empty) + display[bracket..];
            return new TypeSymbol(display, typeArguments: [CreateSymbol(element, current, completeDefaults)],
                definitionName: shape);
        }

        var (simple, qualifier) = TypeNameSyntax.SplitQualifiedName(AstShapes.WithoutTypeArguments(display));
        var arguments = NameText.TryGetTypeArguments(display, out var names)
            ? names.Select(name => CreateSymbol(name, current, completeDefaults)).ToArray() : [];

        if (qualifier is null && arguments.Length == 0 && AstShapes.IsPrimitiveTypeName(simple))
            return new TypeSymbol(display, TypeSymbolKind.Primitive);

        var declared = FindTypeDeclaration(current, display);
        if (declared is { Node: Declaration declaration })
            return new TypeSymbol(display, KindOf(declaration), ModuleNames.Of(declared.Unit),
                typeArguments: completeDefaults ? CompleteArguments(declaration, declared.Unit, arguments) : arguments,
                declaration: declaration);

        var libraryType = qualifier is null && arguments.Length == 0
            ? LibraryIndex.LibraryTypeNamed(simple, _assemblies)
            : LibraryIndex.LibraryTypesNamed(simple, _assemblies).FirstOrDefault(type =>
                (qualifier is null || type.Namespace == qualifier) && type.GetGenericArguments().Length == arguments.Length);
        if (libraryType is not null)
        {
            if (arguments.Length == 0)
                return FromClrType(libraryType, display);

            return new TypeSymbol(display, TypeSymbolKind.LibraryType, libraryType.Namespace,
                libraryType.Assembly.FullName, arguments, libraryType);
        }

        return new TypeSymbol(display, TypeSymbolKind.Unknown);
    }

    public TypeSymbol? CreateSymbolOrNull(string? display, CompilationUnit? current = null) =>
        display is null ? null : CreateSymbol(display, current);

    private IReadOnlyList<TypeSymbol> CompleteArguments(Declaration declaration, CompilationUnit unit,
        TypeSymbol[] supplied)
    {
        var (count, defaults) = ParametersOf(declaration);
        if (supplied.Length >= count || !AcceptsArity(declaration, supplied.Length))
            return supplied;

        return [.. supplied, .. defaults.Skip(supplied.Length).Take(count - supplied.Length)
            .Select(type => CreateSymbol(AstShapes.TypeDisplay(type) ?? string.Empty, unit, completeDefaults: false))];
    }

    private static bool AcceptsArity(Declaration declaration, int supplied)
    {
        var (count, defaults) = ParametersOf(declaration);
        return supplied <= count && Enumerable.Range(supplied, count - supplied)
            .All(index => index < defaults.Count && defaults[index] is not null);
    }

    private static (int Count, IReadOnlyList<TypeName?> Defaults) ParametersOf(Declaration declaration) => declaration switch
        {
            ClassDeclaration type => (type.TypeParameters.Count, type.TypeParameterDefaults),
            UnionDeclaration union => (union.TypeParameters.Count, []),
            DelegateDeclaration @delegate => (@delegate.Signature.TypeParameters.Count, @delegate.Signature.TypeParameterDefaults),
            _ => (0, [])
        };

    public static TypeSymbolKind KindOf(Declaration declaration) => declaration switch
    {
        InterfaceDeclaration => TypeSymbolKind.Interface,
        StructDeclaration => TypeSymbolKind.Struct,
        ClassDeclaration => TypeSymbolKind.Class,
        EnumDeclaration => TypeSymbolKind.Enum,
        UnionDeclaration => TypeSymbolKind.Union,
        BitFieldDeclaration => TypeSymbolKind.BitField,
        UnitDeclaration => TypeSymbolKind.Unit,
        UnitGroupDeclaration => TypeSymbolKind.UnitGroup,
        TypeAliasDeclaration => TypeSymbolKind.TypeAlias,
        DelegateDeclaration => TypeSymbolKind.Delegate,
        MixinDeclaration => TypeSymbolKind.Mixin,
        _ => TypeSymbolKind.Unknown
    };

    public static TypeSymbol FromClrType(ClrType type, string? display = null)
    {
        var name = display ?? LibraryIndex.DisplayOfType(type) ?? type.Name;
        var kind = IsPrimitiveClrType(type) ? TypeSymbolKind.Primitive : TypeSymbolKind.LibraryType;

        var arguments = type.IsGenericType
            ? type.GetGenericArguments().Select(argument => FromClrType(argument)).ToList()
            : null;

        return new TypeSymbol(name, kind, type.Namespace, type.Assembly.FullName, arguments, type);
    }

    private static bool IsPrimitiveClrType(ClrType type) => PrimitiveTypeNames.IsPrimitiveClrType(type);
}
