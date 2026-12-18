using Cilica.AsmIO;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.TypeNames;

namespace SocordiaC.Compilation;

// A named value condition. A standard tag has a `StandardKind` and applies to the base types of that kind; a custom
// tag names one concrete base type (or a `_` pattern for a generic collection or an array) and carries its condition.
public sealed class TagDefinition
{
    public required string Name { get; init; }

    public required string ParameterName { get; init; }

    public IReadOnlyList<string> TypeParameters { get; init; } = [];

    public StandardTagKind? StandardKind { get; init; }

    public TypeName? BaseTypeName { get; init; }

    // The condition AST and declaration exist for tags of this compilation; a referenced library's tag is evaluated
    // through the `Evaluate` method of its emitted type instead.
    public AstNode? Condition { get; init; }

    public TagDeclaration? Declaration { get; init; }

    // The type this declaration emitted, used for the `Evaluate` call at a runtime check.
    public TypeDefOrSpec? TagType { get; set; }

    // The `Evaluate` method emitted for this overload in this compilation; null for a referenced library's tag.
    public MethodDef? EvaluateMethod { get; set; }

    // The reflection type of a referenced library's tag, so a constant can be checked by calling its `Evaluate`.
    public Type? ClrType { get; init; }

    public bool IsStandard => StandardKind is not null;
}
