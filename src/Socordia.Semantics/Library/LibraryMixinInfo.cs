using Socordia.Core.CompilerService;
using Socordia.Core.CompilerService.Templates;

namespace Socordia.Semantics.Library;

/// <summary>
/// A mixin a referenced library declares. The compiler marks the mixin's generated type with MixinAttribute, and its
/// <c>Describe</c> method returns the template the editor shows and applies.
/// </summary>
/// <param name="Name">The mixin name.</param>
/// <param name="Namespace">The namespace that declares the mixin, when there is one.</param>
/// <param name="Kinds">The target kinds the mixin applies to.</param>
/// <param name="Template">The template exposed by the mixin, when it has one.</param>
/// <param name="AssemblyPath">The path of the assembly that declares the mixin, when known.</param>
public sealed record LibraryMixinInfo(string Name, string? Namespace, MixinKinds Kinds, MixinTemplate? Template,
    string? AssemblyPath = null);
