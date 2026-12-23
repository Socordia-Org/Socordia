using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.Core.CompilerService;
using Socordia.Core.CompilerService.Templates;

namespace Socordia.Semantics;

/// <summary>
/// A mixin that fits in an <c>includes</c> clause: one the open documents declare or one a referenced library
/// carries.
/// </summary>
/// <param name="Name">The name of the mixin.</param>
/// <param name="Namespace">The library namespace that declares the mixin, or <see langword="null"/> for a source mixin.</param>
/// <param name="Kinds">The target kinds the mixin supports.</param>
/// <param name="IsLibrary"><see langword="true"/> when the mixin comes from a referenced library.</param>
/// <param name="Declaration">The source mixin declaration, when the mixin is declared in an open document.</param>
/// <param name="Template">The template the library mixin describes for the editor.</param>
/// <param name="Unit">The source unit that declares the mixin, when the mixin is declared in an open document.</param>
public sealed record MixinCandidate(string Name, string? Namespace, MixinKinds Kinds, bool IsLibrary,
    MixinDeclaration? Declaration = null, MixinTemplate? Template = null, CompilationUnit? Unit = null);
