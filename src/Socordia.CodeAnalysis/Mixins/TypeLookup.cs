using Socordia.CodeAnalysis.AST.Declarations;

namespace Socordia.CodeAnalysis.Mixins;

// The result of looking a type name up: the type, or the full names it could stand for when there is more than one.
internal sealed record TypeLookup(ClassDeclaration? Type, IReadOnlyList<string> Candidates);
