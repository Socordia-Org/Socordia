namespace Socordia.Core.CompilerService.Templates;

// What a mixin declaration compiles to, read from the mixin's type. The declaration leaves the compilation, and its
// members are expanded into every type that includes the mixin, so this description is what remains of it: a tool or
// another compilation reads it instead of the source.
public sealed class MixinTemplate(
    string name,
    MixinKinds kinds,
    MixinParameter[] parameters,
    string[] requirements,
    string[] implementations,
    string[] annotations,
    MixinMember[] members,
    MixinRule[] rules)
{
    public string Name { get; } = name;

    // The kinds of type the `for` clause names, or Any.
    public MixinKinds Kinds { get; } = kinds;

    public MixinParameter[] Parameters { get; } = parameters;

    // What the target must already provide, as written.
    public string[] Requirements { get; } = requirements;

    // The interfaces the target gains by including the mixin.
    public string[] Implementations { get; } = implementations;

    // The annotations the target gains, as written.
    public string[] Annotations { get; } = annotations;

    // The members the target gains, in the order the mixin declares them.
    public MixinMember[] Members { get; } = members;

    // The code a `$code` placeholder needs, by side and declared type.
    public MixinRule[] Rules { get; } = rules;
}