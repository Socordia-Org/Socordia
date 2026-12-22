using Socordia.Core.CompilerService;
using Socordia.Core.CompilerService.Templates;

namespace Socordia.Semantics.Library;

// A mixin a referenced library declares. The compiler marks the mixin's generated type with MixinAttribute, and
// its `Describe` method returns the template the editor shows and applies.
public sealed record LibraryMixinInfo(string Name, string? Namespace, MixinKinds Kinds, MixinTemplate? Template,
    string? AssemblyPath = null);
