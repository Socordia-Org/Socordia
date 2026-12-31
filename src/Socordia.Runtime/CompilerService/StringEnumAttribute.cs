namespace Socordia.Core.CompilerService;

// Marks a class as a string enum, so a match over it can check that every member has an arm. The compiler puts it on
// each class it generates from an enum with `string` as its base type.
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class StringEnumAttribute : Attribute
{
}
