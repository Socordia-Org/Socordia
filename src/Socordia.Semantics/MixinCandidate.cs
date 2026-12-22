using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.Core.CompilerService;
using Socordia.Core.CompilerService.Templates;

namespace Socordia.Semantics;

// A mixin that fits in an `includes` clause: one the open documents declare or one a referenced library carries.
public sealed record MixinCandidate(string Name, string? Namespace, MixinKinds Kinds, bool IsLibrary,
    MixinDeclaration? Declaration = null, MixinTemplate? Template = null);
