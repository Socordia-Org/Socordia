namespace Socordia.Core.CompilerService;

// Marks a struct as a union, so a value of one of its case types fits it. The compiler puts it on every declared union,
// and it travels into the assembly, so a program that references the union sees the same mark.
[AttributeUsage(AttributeTargets.Struct, Inherited = false)]
public sealed class UnionAttribute : Attribute
{
}
