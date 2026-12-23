using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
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

    // The lookup of member completion: the first class or enum declared with that name.
    public BoundNode? FindTypeInDocuments(string name)
    {
        var simple = AstShapes.SimpleTypeNameOf(name);
        foreach (var unit in _units)
        {
            foreach (var declaration in unit.Declarations.Children.OfType<Declaration>())
            {
                if (declaration is ClassDeclaration or EnumDeclaration && DeclarationNames.Of(declaration) == simple)
                    return new BoundNode(unit, declaration, simple);
            }
        }

        return null;
    }

    // The lookup of hover and resolution: any type declaration with that name, preferring the current document.
    public BoundNode? FindTypeDeclaration(CompilationUnit current, string typeName)
    {
        var name = TypeNameSyntax.LastSegment(typeName);
        if (name.Length == 0)
            return null;

        BoundNode? fallback = null;
        foreach (var unit in _units)
        {
            foreach (var declaration in unit.Declarations.Children.OfType<Declaration>())
            {
                if (!AstShapes.IsTypeDeclaration(declaration) || DeclarationNames.Of(declaration) != name)
                    continue;

                if (ReferenceEquals(unit, current))
                    return new BoundNode(unit, declaration, name);

                fallback ??= new BoundNode(unit, declaration, name);
            }
        }

        return fallback;
    }

    public BoundNode? FindType(string typeName) => FindTypeInDocuments(typeName) ?? FindTypeDeclaration(_units.FirstOrDefault()!, typeName);

    // The document that declares the type of a name, and the module name that goes with it.
    public CompilationUnit? UnitOf(AstNode declaration) =>
        _units.FirstOrDefault(unit => unit.Declarations.Children.Contains(declaration));

    public TypeSymbol CreateSymbol(string display, CompilationUnit? current = null)
    {
        var disjunctionDisplay = DisjunctionTypeNames.StripParentheses(display);
        if (DisjunctionTypeNames.TryParse(disjunctionDisplay, out var memberNames))
        {
            var members = memberNames
                .Select(name => CreateSymbol(DisjunctionTypeNames.StripParentheses(name), current))
                .ToList();
            return new TypeSymbol(disjunctionDisplay, TypeSymbolKind.Disjunction, members: members);
        }

        if (display.StartsWith("unit ", StringComparison.Ordinal))
            return new TypeSymbol(display, TypeSymbolKind.Unit, units: [display["unit ".Length..]]);

        var simple = AstShapes.SimpleTypeNameOf(display);

        var declared = current is null ? FindType(simple) : FindTypeDeclaration(current, display);
        if (declared?.Node is Declaration declaration)
            return new TypeSymbol(display, KindOf(declaration), units: [simple]);

        if (AstShapes.IsPrimitiveTypeName(simple))
            return new TypeSymbol(display, TypeSymbolKind.Primitive);

        if (LibraryIndex.LibraryTypeNamed(simple, _assemblies) is { } libraryType)
            return new TypeSymbol(display, TypeSymbolKind.LibraryType, libraryType.Namespace,
                libraryType.Assembly.GetName().Name, clrType: libraryType);

        return new TypeSymbol(display, TypeSymbolKind.Unknown);
    }

    public TypeSymbol? CreateSymbolOrNull(string? display, CompilationUnit? current = null) =>
        display is null ? null : CreateSymbol(display, current);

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

        return new TypeSymbol(name, kind, type.Namespace, type.Assembly.GetName().Name, arguments, type);
    }

    private static bool IsPrimitiveClrType(ClrType type) => PrimitiveTypeNames.IsPrimitiveClrType(type);
}
