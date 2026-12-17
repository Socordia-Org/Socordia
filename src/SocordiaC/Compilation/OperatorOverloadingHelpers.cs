using Cilica.AsmIO;
using System.Collections.Immutable;
using System.Reflection;

namespace SocordiaC.Compilation;

public static class OperatorOverloadingHelpers
{
    private static readonly ImmutableDictionary<string, string> binMap = new Dictionary<string, string>
    {
        ["+"] = "op_Addition",
        ["/"] = "op_Division",
        ["-"] = "op_Subtraction",
        ["*"] = "op_Multiply",
        ["%"] = "op_Modulus",
        ["&"] = "op_BitwiseAnd",
        ["|"] = "op_BitwiseOr",
        ["^"] = "op_ExclusiveOr",
        ["=="] = "op_Equality",
        ["!="] = "op_Inequality",
        ["<"] = "op_LessThan",
        [">"] = "op_GreaterThan",
        ["<="] = "op_LessThanOrEqual",
        [">="] = "op_GreaterThanOrEqual",
        // `and`/`or` are written either as words or as `&&`/`||`, and both must find the same overloads.
        ["and"] = "op_BitwiseAnd",
        ["&&"] = "op_BitwiseAnd",
        ["or"] = "op_BitwiseOr",
        ["||"] = "op_BitwiseOr"
    }.ToImmutableDictionary();

    private static readonly ImmutableDictionary<string, string> unMap = new Dictionary<string, string>
    {
        ["!"] = "op_LogicalNot",
        ["-"] = "op_UnaryNegation",
        ["~"] = "op_OnesComplement",
        ["*"] = "op_Deref",
        ["&"] = "op_AddressOf",
        ["%"] = "op_Percentage",
        ["suf?"] = "op_Unpacking",
        ["implicit"] = "op_Implicit",
        ["explicit"] = "op_Explicit"
    }.ToImmutableDictionary();

    private static readonly ImmutableDictionary<string, string> nullaryMap = new Dictionary<string, string>
    {
        ["default"] = "op_Default"
    }.ToImmutableDictionary();

    public static bool TryGetOperator(this TypeDesc type, string op, out MethodDesc? opMethod, params TypeDesc[] args)
    {
        if (type is PrimType)
        {
            opMethod = null;
            return false;
        }

        var possibleMethods = type.Methods
            .Where(_ => _ is { IsStatic: true, IsConstructor: false, IsDestructor: false, IsPublic: true }
                        && _.Attribs.HasFlag(MethodAttributes.SpecialName)
            );

        // `default` takes no operand: `default(T)` calls the operator of T with nothing applied to it.
        var nameMap = args.Length switch
        {
            0 => nullaryMap,
            1 => unMap,
            2 => binMap,
            _ => throw new Exception("Invalid number of arguments for operator")
        };

        // An operator the language does not overload keeps its built-in behaviour instead of throwing.
        if (!nameMap.TryGetValue(op, out var cilName))
        {
            opMethod = null;
            return false;
        }

        possibleMethods = possibleMethods.Where(m => m.Name.ToString() == cilName);

        foreach (var method in possibleMethods)
        {
            // An operator takes exactly the operands it is applied to. A declaration with another count is not a
            // candidate at all - reading its parameters would leave the bounds of the signature.
            if (method.ParamSig.Count != args.Length)
                continue;

            for (var i = 0; i < args.Length; i++)
            {
                var arg = args[i];
                var param = method.ParamSig[i].Type;

                if (arg != param)
                {
                    goto nextMethod;
                }
            }

            opMethod = method;
            return true;

            nextMethod: ;
        }

        opMethod = null;
        return false;
    }
}