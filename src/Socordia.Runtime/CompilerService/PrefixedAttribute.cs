namespace Socordia.Core.CompilerService;

// Marks a unit type of a `prefixed` unit group: a name that starts with a prefix and ends in this unit may name a unit
// of its own (`kW` for `W`). The annotation travels into the assembly, so a program that references the library
// resolves the prefix units of its families the same way.
[AttributeUsage(AttributeTargets.Class)]
public class PrefixedAttribute : Attribute
{
}
