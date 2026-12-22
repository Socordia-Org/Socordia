using System.Reflection;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using ClrType = System.Type;

namespace Socordia.Semantics.Symbols;

// A declared or library symbol. Source symbols carry the declaration they were read from, so a hover or a
// definition can map them back to a document and a span; members generated from a mixin also carry that mixin.
public class Symbol
{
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

    public string Name { get; }
    public SymbolKind Kind { get; }
    public AstNode? Declaration { get; }
    public CompilationUnit? Unit { get; }
    public TypeSymbol? Type { get; }
    public TypeSymbol? ContainingType { get; }
    public bool IsStatic { get; }
    public bool IsPrivate { get; }

    // The mixin a generated member came from, or null for a declaration written in the document itself.
    public MixinDeclaration? MixinOrigin { get; }

    // The library type or member this symbol stands for, when the symbol is or targets a referenced library.
    public ClrType? ClrType { get; }
    public MemberInfo? ClrMember { get; }
    public IReadOnlyList<ParameterSymbol> Parameters { get; }
    public bool IsLibrary => ClrMember is not null || ClrType is not null;
    public bool IsSource => Declaration is not null;
    public bool IsGenerated => Declaration is not null && (Declaration.Span is null && Declaration.Origin is not null);

    public DocumentId? Document => Unit is null ? null : new DocumentId(Unit.Document.Name);

    // The span of the declaration, or of the original node a generated declaration came from.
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

    public override string ToString() => Name;
}
