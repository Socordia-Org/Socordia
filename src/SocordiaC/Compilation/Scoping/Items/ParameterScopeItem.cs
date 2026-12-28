using Cilica.AsmIO;
using Cilica.IR;
using System.Reflection;

namespace SocordiaC.Compilation.Scoping.Items;

public class ParameterScopeItem : ScopeItem
{
    public required Argument Arg { get; init; }

    public override TypeDesc Type => Arg.ResultType;

    // The element names of a declared tuple type, in order, or null when the parameter is not a named tuple.
    public List<string?>? ElementNames { get; init; }

    public bool IsOut => Parameter.Attribs.HasFlag(ParameterAttributes.Out);
    public required ParamDef Parameter { get; init; }

    public void Deconstruct(out string name, out Argument parameter, out TypeDesc type, out bool isOut)
    {
        name = Name;
        parameter = Arg;
        type = Type;
        isOut = IsOut;
    }
}