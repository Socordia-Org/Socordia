namespace Socordia.Core.CompilerService;

// Marks the base unit of a `unit_group`: the group name is a type name that stands for this unit, so `let m: mass`
// resolves to the kilogram. The annotation travels into the assembly, so a program that references the library can use
// the group name too, not only the module that declares it.
[AttributeUsage(AttributeTargets.Class, AllowMultiple = true)]
public class UnitGroupAttribute : Attribute
{
    public UnitGroupAttribute(string name)
    {
        Name = name;
    }

    public string Name { get; }
}
