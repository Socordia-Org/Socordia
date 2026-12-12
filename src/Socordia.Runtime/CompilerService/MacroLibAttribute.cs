namespace Socordia.Core.CompilerService;

// Marks an assembly that carries macro source. The source is stored in the assembly, so a program that references
// it gets the macros without passing the file to the compiler.
public class MacroLibAttribute : Attribute
{
    public MacroLibAttribute(string source)
    {
        Source = source;
    }

    public string Source { get; }
}