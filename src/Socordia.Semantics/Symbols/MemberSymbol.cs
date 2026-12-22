using System.Reflection;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using ClrType = System.Type;

namespace Socordia.Semantics.Symbols;

// A member of a type: a field, property, event, method or constructor, whether declared in source or reflected from a
// library. Extension members come from an implement block of the type.
public sealed class MemberSymbol : Symbol
{
    public MemberSymbol(string name, SymbolKind kind, MemberAccessKind access, TypeSymbol? containingType,
        AstNode? declaration = null, CompilationUnit? unit = null, TypeSymbol? type = null, bool isPrivate = false,
        MixinDeclaration? mixin = null, ClrType? clrType = null, MemberInfo? clrMember = null,
        IReadOnlyList<ParameterSymbol>? parameters = null, bool isExtension = false)
        : base(name, kind, declaration, unit, type, containingType, access == MemberAccessKind.Static, isPrivate,
            mixin, clrType, clrMember, parameters)
    {
        Access = access;
        IsExtension = isExtension;
    }

    public MemberAccessKind Access { get; }

    // True for a member an implement block adds to a type declared elsewhere.
    public bool IsExtension { get; }
}
