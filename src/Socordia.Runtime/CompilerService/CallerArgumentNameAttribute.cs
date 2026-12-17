namespace Socordia.Core.CompilerService;

// Marks a string parameter whose omitted value is the name of the argument named by `Parameter`: a plain identifier, or the
// last member of a direct member access. A Socordia extension of caller information; C# does not fill this parameter, so
// the marker is kept as Socordia metadata and read by Socordia callers in other assemblies.
[AttributeUsage(AttributeTargets.Parameter)]
public class CallerArgumentNameAttribute : Attribute
{
    public CallerArgumentNameAttribute(string parameter)
    {
        Parameter = parameter;
    }

    public string Parameter { get; }
}
