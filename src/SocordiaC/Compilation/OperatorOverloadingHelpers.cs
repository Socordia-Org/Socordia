using Cilica.AsmIO;
using Socordia.CodeAnalysis.AST;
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
        ["<<"] = "op_LeftShift",
        [">>"] = "op_RightShift",
        ["**"] = "op_Exponentiation",
        ["=="] = "op_Equality",
        ["!="] = "op_Inequality",
        ["~=="] = "op_ApproxEquality",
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
        ["?"] = "op_Unpacking",
        ["implicit"] = "op_Implicit",
        ["explicit"] = "op_Explicit"
    }.ToImmutableDictionary();

    private static readonly ImmutableDictionary<string, string> nullaryMap = new Dictionary<string, string>
    {
        ["default"] = "op_Default",
        ["none"] = "op_None"
    }.ToImmutableDictionary();

    // The operator of the type itself, or else one that an `implement` block of this assembly or an extension class of a
    // reference adds to a type of another assembly. The extension operator is found by its operand types alone, so it
    // also works for a primitive on the left, as in `2 * vector`.
    // `at` is the operation the operator is used in. Its extension operators are filtered by import like any extension
    // method; without it, every extension operator in the compilation and its references is considered.
    public static bool TryGetOperator(this TypeDesc type, string op, out MethodDesc? opMethod, params TypeDesc[] args)
        => TryGetOperatorAt(null, type, op, out opMethod, args);

    public static bool TryGetOperatorAt(AstNode? at, TypeDesc type, string op, out MethodDesc? opMethod,
        params TypeDesc[] args)
    {
        if (TryGetDeclaredOperator(type, op, out opMethod, args))
        {
            return true;
        }

        // A primitive on the left takes a user type's operator on the right, as in `3 % duration`. A user type on the
        // right is asked only when the left side has no operator of its own.
        if (type is PrimType && args.Length == 2 && args[1] is TypeDefOrSpec
            && TryGetDeclaredOperator(args[1], op, out opMethod, args))
        {
            return true;
        }

        return TryGetExtensionOperator(at, op, out opMethod, args);
    }

    private static bool TryGetExtensionOperator(AstNode? at, string op, out MethodDesc? opMethod, TypeDesc[] args)
    {
        opMethod = null;

        var nameMap = args.Length switch
        {
            1 => unMap,
            2 => binMap,
            _ => null
        };

        if (nameMap is null || !nameMap.TryGetValue(op, out var cilName))
        {
            return false;
        }

        MethodDesc? first = null;
        var others = new List<MethodDesc>();
        // The same operator can be listed more than once; it is one candidate, counted by its definition.
        var seen = new HashSet<MethodDef>(ReferenceEqualityComparer.Instance);

        foreach (var method in ExtensionMethods.OperatorsNamedInScope(cilName, at))
        {
            // A generic operator binds its type parameters from the operands, then must match them exactly.
            if (ExtensionMethods.SpecializeForOperands(method, args) is not { } specialized
                || !seen.Add(method))
            {
                continue;
            }

            if (first is null)
            {
                first = specialized;
            }
            else
            {
                others.Add(specialized);
            }
        }

        if (first is null)
        {
            return false;
        }

        // Two operators that fit the same operands are ambiguous, as two extension methods are.
        if (others.Count > 0 && at is not null)
        {
            at.AddError($"Ambiguous operator '{op}': {string.Join(" and ", new[] { first }.Concat(others).Select(m => $"{m.DeclaringType.Namespace}.{m.DeclaringType.Name}"))} both fit");
        }

        opMethod = first;
        return true;

        return false;
    }

    private static bool TryGetDeclaredOperator(TypeDesc type, string op, out MethodDesc? opMethod,
        params TypeDesc[] args)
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