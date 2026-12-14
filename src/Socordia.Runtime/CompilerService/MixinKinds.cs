namespace Socordia.Core.CompilerService;

// The kinds of type a mixin's `for` clause can name. It is one flags value, because an attribute argument cannot be a
// list and a mixin usually fits several kinds. `for` without a kind fits every kind, which is what Any says.
[Flags]
public enum MixinKinds
{
    None = 0,
    Class = 1,
    Struct = 2,
    Union = 4,
    Enum = 8,
    Interface = 16,
    Any = Class | Struct | Union | Enum | Interface
}
