using System.Reflection;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using ClrType = System.Type;

namespace Socordia.Semantics.Symbols;

/// <summary>
/// A declared or library symbol. Source symbols carry the declaration they were read from, so a hover or a
/// definition can map them back to a document and a span; members generated from a mixin also carry that mixin.
/// </summary>
public class Symbol
{
    /// <summary>
    /// Creates a symbol.
    /// </summary>
    /// <param name="name">The symbol name.</param>
    /// <param name="kind">The kind of symbol.</param>
    /// <param name="declaration">The source declaration, when the symbol comes from a document.</param>
    /// <param name="unit">The compilation unit that contains the declaration.</param>
    /// <param name="type">The type of a value or callable symbol.</param>
    /// <param name="containingType">The type that declares the symbol, when it is a member.</param>
    /// <param name="isStatic">Whether the symbol is static.</param>
    /// <param name="isPrivate">Whether the symbol is private to its declaring type.</param>
    /// <param name="mixin">The mixin that generated the symbol, when it came from a mixin.</param>
    /// <param name="clrType">The library type the symbol represents or targets.</param>
    /// <param name="clrMember">The reflected library member the symbol represents.</param>
    /// <param name="parameters">The parameters of a callable symbol.</param>
    public Symbol(string name, SymbolKind kind, AstNode? declaration = null, CompilationUnit? unit = null,
        TypeSymbol? type = null, TypeSymbol? containingType = null, bool isStatic = false, bool isPrivate = false,
        MixinDeclaration? mixin = null, ClrType? clrType = null, MemberInfo? clrMember = null,
        IReadOnlyList<ParameterSymbol>? parameters = null)
    {
        Name = name;
        Kind = kind;
        Declaration = declaration;
        Unit = unit;
        Type = type;
        ContainingType = containingType;
        IsStatic = isStatic;
        IsPrivate = isPrivate;
        MixinOrigin = mixin;
        ClrType = clrType;
        ClrMember = clrMember;
        Parameters = parameters ?? [];
    }

    /// <summary>The name of the symbol.</summary>
    public string Name { get; }

    /// <summary>The kind of the symbol.</summary>
    public SymbolKind Kind { get; }

    /// <summary>The source declaration the symbol was read from, when it is a source symbol.</summary>
    public AstNode? Declaration { get; }

    /// <summary>The compilation unit that contains the source declaration, when there is one.</summary>
    public CompilationUnit? Unit { get; }

    /// <summary>The type of the symbol, for values and callables.</summary>
    public TypeSymbol? Type { get; }

    /// <summary>The type that declares the symbol, when it is a member.</summary>
    public TypeSymbol? ContainingType { get; }

    /// <summary>Whether the symbol is static.</summary>
    public bool IsStatic { get; }

    /// <summary>Whether the symbol is private to its declaring type.</summary>
    public bool IsPrivate { get; }

    /// <summary>
    /// The mixin a generated member came from, or <see langword="null"/> for a declaration written in the document itself.
    /// </summary>
    public MixinDeclaration? MixinOrigin { get; }

    /// <summary>
    /// The library type or member this symbol stands for, when the symbol is or targets a referenced library.
    /// </summary>
    public ClrType? ClrType { get; }

    /// <summary>
    /// The reflected library member this symbol stands for, when the symbol is a library member.
    /// </summary>
    public MemberInfo? ClrMember { get; }

    /// <summary>The parameters of a callable symbol.</summary>
    public IReadOnlyList<ParameterSymbol> Parameters { get; }

    /// <summary>Whether the symbol comes from or targets a referenced library.</summary>
    public bool IsLibrary => ClrMember is not null || ClrType is not null;

    /// <summary>Whether the symbol is declared in a source document.</summary>
    public bool IsSource => Declaration is not null;

    /// <summary>Whether the declaration is generated from another source node, as a mixin expansion is.</summary>
    public bool IsGenerated => Declaration is not null && (Declaration.Span is null && Declaration.Origin is not null);

    /// <summary>The document that contains the symbol, when it is a source symbol.</summary>
    public DocumentId? Document => Unit is null ? null : new DocumentId(Unit.Document.Name);

    /// <summary>
    /// The span of the declaration, or of the original node a generated declaration came from.
    /// </summary>
    public SourceSpan? Span
    {
        get
        {
            var span = Declaration?.Span ?? Declaration?.Origin?.Span;
            return span is { } range && Unit is not null
                ? new SourceSpan(Unit.Document.Name, range.Start, range.End)
                : null;
        }
    }

    /// <summary>
    /// Returns the symbol name.
    /// </summary>
    public override string ToString() => Name;
}
