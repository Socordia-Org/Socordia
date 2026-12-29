using Attribute = Socordia.CodeAnalysis.AST.Attribute;
using Cilica.AsmIO;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Literals;
using Socordia.CodeAnalysis.AST.TypeNames;
using System.Globalization;

namespace SocordiaC.Compilation;

public static partial class Utils
{
    public static void EmitAttribute(Driver driver, Attribute attribute, ModuleEntity entity, TypeDef containingType,
        AstNode reportTo)
    {
        AppendAttributeToName();

        // The declaration is the lookup context, so an import in its document makes the attribute's namespace visible.
        var type = TryGetTypeFromNode(attribute.Name, containingType, reportTo);
        if (type == null)
        {
            // The attribute is held in the declaration's properties, not among its children, so an error on the
            // attribute itself would never reach the message list: it goes on the declaration.
            reportTo.AddError($"Attribute type '{attribute.Name}' not found");
            return;
        }

        // A positional argument is a constant passed to the constructor. A named argument `Name = constant` sets the
        // property of that name after the constructor has run, as C# does for attribute properties.
        List<object?> arguments = [];
        List<CustomAttribProp> properties = [];
        foreach (var child in attribute.Children)
        {
            if (child is BinaryOperatorExpression { Operator: "=", Left: Identifier { Name: var propertyName }, Right: var propertyValue })
            {
                // The property's type comes from the attribute type, since the metadata describes that property.
                var setter = type.Methods.FirstOrDefault(method => method.Name == $"set_{propertyName}");
                var propertyType = setter is null || setter.ParamSig.Count == 0 ? null : setter.ParamSig[^1].Type;
                if (propertyType is null)
                {
                    reportTo.AddError($"Attribute '{attribute.Name}' has no property '{propertyName}'");
                    return;
                }

                if (!TryFoldAttributeArgument(driver, propertyValue, containingType, reportTo, out var propertyFolded))
                {
                    return;
                }

                properties.Add(new CustomAttribProp
                {
                    Name = propertyName,
                    Type = propertyType,
                    Value = propertyFolded,
                    IsField = false
                });
                continue;
            }

            if (!TryFoldAttributeArgument(driver, child, containingType, reportTo, out var argument))
            {
                return;
            }

            arguments.Add(argument);
        }

        // Every constructor is an instance method, so its first signature parameter is the receiver.
        const int ConstructorReceiver = 1;

        var constructor = type.Methods
            .Where(method => method.IsConstructor && !method.IsStatic)
            .FirstOrDefault(method => AcceptsArgumentCount(method, arguments.Count, ConstructorReceiver));

        if (constructor is null)
        {
            reportTo.AddError($"No constructor of '{type.Name}' matches the attribute arguments");
            return;
        }

        // A parameter the attribute leaves out takes its default, so `@TestMethod` works although the constructor of
        // MSTest's attribute declares its caller info as optional parameters.
        for (var index = arguments.Count; index + ConstructorReceiver < constructor.ParamSig.Count; index++)
        {
            if (!TryGetDefaultValue(constructor, index + ConstructorReceiver, out var fallback))
            {
                reportTo.AddError($"No constructor of '{type.Name}' matches the attribute arguments");
                return;
            }

            arguments.Add(fallback);
        }

        // A folded integer is written in the width of its parameter, so `@Permission(Limit)` for a byte parameter is a byte.
        for (var index = 0; index < arguments.Count; index++)
        {
            arguments[index] = ConvertRawValue(arguments[index], constructor.ParamSig[index + ConstructorReceiver].Type.Kind);
        }

        // Cilica cannot write named arguments into the metadata yet (CustomAttrib.EncodeNamedArgs is not implemented), so an
        // attribute with a named argument is not emitted. Its arguments are still checked and folded above.
        if (properties.Count > 0)
        {
            return;
        }

        var attrib = new CustomAttrib(constructor, [.. arguments]);
        entity.GetCustomAttribs(false).Add(attrib);
        return;

        void AppendAttributeToName()
        {
            if (LastNameSegment(attribute) is SimpleTypeName simple && !simple.Name.EndsWith("Attribute"))
            {
                simple.Name += "Attribute";
            }
        }
    }

    // The value of an enum member: a literal, or a constant expression folded to the enum's underlying type. A member
    // without a value is filled in by the caller and never reaches this method.
    internal static object? EnumMemberValue(Driver driver, AstNode value, TypeDef enumType)
    {
        if (value is LiteralNode literal)
        {
            return literal.Value;
        }

        if (!TryFoldConstant(driver, value, enumType, value, [], out var folded, out var reason))
        {
            value.AddError(reason ?? "Enum values must be constants.");
            return null;
        }

        return ConvertRawValue(folded, enumType.Fields.Single(field => field.Name == "value__").Type.Kind);
    }

    // Folds one attribute argument to the raw value the attribute blob stores, or reports why it is not a constant.
    private static bool TryFoldAttributeArgument(Driver driver, AstNode node, TypeDef containingType, AstNode reportTo,
        out object? value)
    {
        if (!TryFoldConstant(driver, node, containingType, reportTo, [], out value, out var reason))
        {
            reportTo.AddError(reason ?? "Attribute arguments must be constants.");
            return false;
        }

        return true;
    }

    // Folds a constant expression: literals, enum members, constants, and unary, binary and conditional operators over
    // them. A null reason means the expression is not a constant, and the caller reports the generic message for it.
    // Whether an argument is a compile-time constant, the way an attribute argument is folded. The value is the folded
    // constant, and the reason says why the argument did not fold.
    public static bool TryFoldArgument(Driver driver, AstNode argument, TypeDef containingType, out object? value,
        out string? reason) =>
        TryFoldConstant(driver, argument, containingType, argument, [], out value, out reason);

    private static bool TryFoldConstant(Driver driver, AstNode node, TypeDef containingType, AstNode reportTo,
        HashSet<string> visiting, out object? value, out string? reason)
    {
        value = null;
        reason = null;

        switch (node)
        {
            case LiteralNode literal:
                value = literal.Value;
                return true;

            // An enum constant `Enum::Member` is its raw value, which is how the blob stores an enum argument.
            case BinaryOperatorExpression { Operator: "::" } enumReference:
                return TryGetEnumConstant(enumReference, containingType, reportTo, out value);

            case Identifier identifier:
                return TryFoldNamedConstant(driver, identifier.Name, containingType, reportTo, visiting, out value, out reason);

            case UnaryOperatorExpression unary:
                return TryFoldConstant(driver, unary.Operand, containingType, reportTo, visiting, out var operand, out reason)
                    && TryApplyUnary(unary.Operator, operand, out value, out reason);

            case BinaryOperatorExpression binary:
                if (binary.Operator == "|" && !IsFlagsCombination(driver, binary, containingType, reportTo, out reason))
                {
                    return false;
                }

                return TryFoldConstant(driver, binary.Left, containingType, reportTo, visiting, out var left, out reason)
                    && TryFoldConstant(driver, binary.Right, containingType, reportTo, visiting, out var right, out reason)
                    && TryApplyBinary(binary.Operator, left, right, out value, out reason);

            // `condition ? whenTrue : whenFalse`: only the chosen branch has to be a constant with a value.
            case TernaryExpression ternary:
                if (!TryFoldConstant(driver, ternary.Condition, containingType, reportTo, visiting, out var condition, out reason))
                {
                    return false;
                }

                if (condition is not bool flag)
                {
                    reason = "The condition of a constant conditional must be a bool.";
                    return false;
                }

                return TryFoldConstant(driver, flag ? ternary.WhenTrue : ternary.WhenFalse, containingType, reportTo,
                    visiting, out value, out reason);

            default:
                return false;
        }
    }

    // A constant is a global `let` with an initializer, found by name in the namespace of the attribute's type. Its
    // initializer is folded in place, and a constant that refers back to itself is rejected.
    private static bool TryFoldNamedConstant(Driver driver, string name, TypeDef containingType, AstNode reportTo,
        HashSet<string> visiting, out object? value, out string? reason)
    {
        value = null;
        reason = null;

        var ns = containingType.Namespace;
        if (!driver.ConstantInitializers.TryGetValue((ns, name), out var initializer))
        {
            return false;
        }

        var identity = $"{ns}.{name}";
        if (!visiting.Add(identity))
        {
            reason = $"Constant '{name}' refers to itself.";
            return false;
        }

        var folded = TryFoldConstant(driver, initializer, containingType, reportTo, visiting, out value, out reason);
        visiting.Remove(identity);
        return folded;
    }

    // A `|` may combine enum values only when they all belong to one enum marked `@Flags`. A chain without enum values
    // is an ordinary integer OR and is always allowed.
    private static bool IsFlagsCombination(Driver driver, BinaryOperatorExpression chain, TypeDef containingType,
        AstNode reportTo, out string? reason)
    {
        reason = null;
        var operands = new List<AstNode>();
        CollectOperands(chain, operands);

        var enums = new List<TypeDef?>();
        foreach (var operand in operands)
        {
            if (EnumOf(driver, operand, containingType, reportTo, []) is { } enumOfOperand)
            {
                enums.Add(enumOfOperand);
            }
        }

        if (enums.Count == 0)
        {
            return true;
        }

        if (enums.Count != operands.Count)
        {
            reason = "Enum values can only be combined with `|` with other values of the same enum.";
            return false;
        }

        if (enums.Distinct().ToList() is not [TypeDef single] || !IsFlagsEnum(single))
        {
            reason = "Only values of an enum marked `@Flags` can be combined with `|`.";
            return false;
        }

        return true;
    }

    // The enum an attribute operand has, or null for a plain integer. A member has its enum, a constant has the enum of its
    // initializer, and a shift or bitwise operator keeps the enum of its left operand.
    private static TypeDef? EnumOf(Driver driver, AstNode node, TypeDef containingType, AstNode reportTo,
        HashSet<string> visiting)
    {
        switch (node)
        {
            case BinaryOperatorExpression { Operator: "::" } reference:
                return TypeNameOf(reference.Left) is { } enumName
                    && TryGetTypeFromNode(enumName, containingType, reportTo) is TypeDef { IsEnum: true } enumType
                    ? enumType
                    : null;

            case Identifier identifier:
                var ns = containingType.Namespace;
                if (!driver.ConstantInitializers.TryGetValue((ns, identifier.Name), out var initializer)
                    || !visiting.Add($"{ns}.{identifier.Name}"))
                {
                    return null;
                }

                var constantEnum = EnumOf(driver, initializer, containingType, reportTo, visiting);
                visiting.Remove($"{ns}.{identifier.Name}");
                return constantEnum;

            case BinaryOperatorExpression { Operator: "<<" or ">>" or "&" or "^" or "|" } shifted:
                return EnumOf(driver, shifted.Left, containingType, reportTo, visiting);

            default:
                return null;
        }
    }

    // An enum is a flags enum when it carries `FlagsAttribute`. That covers enums of this compilation, whose attribute is
    // emitted with the type, and enums of referenced libraries such as `AttributeTargets`.
    private static bool IsFlagsEnum(TypeDef enumType) =>
        enumType.GetCustomAttribs().Any(attribute => attribute.Type.Name == nameof(FlagsAttribute));

    // Collects the leaves of a `|` chain, so `A | B | C` yields its three operands.
    private static void CollectOperands(AstNode node, List<AstNode> operands)
    {
        if (node is BinaryOperatorExpression { Operator: "|" } branch)
        {
            CollectOperands(branch.Left, operands);
            CollectOperands(branch.Right, operands);
            return;
        }

        operands.Add(node);
    }

    private static bool TryApplyUnary(string op, object? operand, out object? value, out string? reason)
    {
        value = null;
        reason = null;

        switch (op)
        {
            case "!" when operand is bool flag:
                value = !flag;
                return true;

            case "-" when IsIntegral(operand):
                value = NarrowTo(unchecked(-ToLong(operand)), operand!);
                return true;

            case "~" when IsIntegral(operand):
                value = NarrowTo(~ToLong(operand), operand!);
                return true;

            default:
                return false;
        }
    }

    private static bool TryApplyBinary(string op, object? left, object? right, out object? value, out string? reason)
    {
        value = null;
        reason = null;

        if (left is bool leftFlag && right is bool rightFlag)
        {
            switch (op)
            {
                case "&&" or "and":
                    value = leftFlag && rightFlag;
                    return true;
                case "||" or "or":
                    value = leftFlag || rightFlag;
                    return true;
                case "==":
                    value = leftFlag == rightFlag;
                    return true;
                case "!=":
                    value = leftFlag != rightFlag;
                    return true;
                default:
                    return false;
            }
        }

        if (!IsIntegral(left) || !IsIntegral(right))
        {
            return false;
        }

        var a = ToLong(left);
        var b = ToLong(right);

        // A shift keeps the type of its left operand. Other operators use the type both operands share.
        var sample = op is "<<" or ">>" ? left! : PromotedSample(left!, right!);

        switch (op)
        {
            case "+":
                value = NarrowTo(unchecked(a + b), sample);
                return true;
            case "-":
                value = NarrowTo(unchecked(a - b), sample);
                return true;
            case "*":
                value = NarrowTo(unchecked(a * b), sample);
                return true;
            case "/" or "%" when b == 0:
                reason = "Division by zero in a constant attribute argument.";
                return false;
            case "/":
                value = NarrowTo(b == -1 ? unchecked(-a) : a / b, sample);
                return true;
            case "%":
                value = NarrowTo(b == -1 ? 0 : a % b, sample);
                return true;
            case "&":
                value = NarrowTo(a & b, sample);
                return true;
            case "|":
                value = NarrowTo(a | b, sample);
                return true;
            case "^":
                value = NarrowTo(a ^ b, sample);
                return true;
            case "<<":
                value = NarrowTo(a << (int)b, sample);
                return true;
            case ">>":
                value = NarrowTo(a >> (int)b, sample);
                return true;
            case "<":
                value = a < b;
                return true;
            case "<=":
                value = a <= b;
                return true;
            case ">":
                value = a > b;
                return true;
            case ">=":
                value = a >= b;
                return true;
            case "==":
                value = a == b;
                return true;
            case "!=":
                value = a != b;
                return true;
            default:
                return false;
        }
    }

    private static bool IsIntegral(object? value) => value is sbyte or byte or short or ushort or int or uint or long or ulong;

    private static long ToLong(object? value) => value is ulong unsigned ? unchecked((long)unsigned) : Convert.ToInt64(value, CultureInfo.InvariantCulture);

    // The type of an integer operation: the shared type of both operands, otherwise a 64-bit or 32-bit integer.
    private static object PromotedSample(object left, object right)
    {
        if (left.GetType() == right.GetType())
        {
            return left;
        }

        return left is long or ulong || right is long or ulong ? 0L : 0;
    }

    // Writes a raw result in the integer type of `sample`, so a byte operand stays a byte.
    private static object NarrowTo(long raw, object sample) => sample switch
    {
        sbyte => unchecked((sbyte)raw),
        byte => unchecked((byte)raw),
        short => unchecked((short)raw),
        ushort => unchecked((ushort)raw),
        int => unchecked((int)raw),
        uint => unchecked((uint)raw),
        ulong => unchecked((ulong)raw),
        _ => raw
    };

    // Converts a folded or literal integer to the integer type of the parameter it is passed to. Other values are kept.
    private static object? ConvertRawValue(object? value, TypeKind kind)
    {
        if (value is null || !IsIntegral(value))
        {
            return value;
        }

        return kind switch
        {
            TypeKind.SByte => unchecked((sbyte)ToLong(value)),
            TypeKind.Byte => unchecked((byte)ToLong(value)),
            TypeKind.Int16 => unchecked((short)ToLong(value)),
            TypeKind.UInt16 => unchecked((ushort)ToLong(value)),
            TypeKind.Int32 => unchecked((int)ToLong(value)),
            TypeKind.UInt32 => unchecked((uint)ToLong(value)),
            TypeKind.Int64 => ToLong(value),
            TypeKind.UInt64 => unchecked((ulong)ToLong(value)),
            _ => value
        };
    }

    /// <summary>
    /// Reads an enum member `Enum::Member` as the raw value of the member, boxed in the enum's underlying type.
    /// </summary>
    private static bool TryGetEnumConstant(BinaryOperatorExpression reference, TypeDef containingType, AstNode reportTo,
        out object? value)
    {
        value = null;

        // The name is looked up from the declaration, whose imports and aliases apply to the attribute.
        var enumType = TypeNameOf(reference.Left) is { } enumName
            ? TryGetTypeFromNode(enumName, containingType, reportTo)
            : null;

        if (enumType is not TypeDef { IsEnum: true } enumDef
            || reference.Right is not Identifier member
            || enumDef.Fields.SingleOrDefault(field => field.Name == member.Name) is not { HasDefaultValue: true } literal)
        {
            return false;
        }

        // The enum stores its raw value in `value__`; the literal already holds that value, so only the boxing type matters.
        var underlying = enumDef.Fields.Single(field => field.Name == "value__").Type;
        value = Convert.ChangeType(literal.DefaultValue,
            underlying.Kind switch
            {
                TypeKind.SByte => TypeCode.SByte,
                TypeKind.Byte => TypeCode.Byte,
                TypeKind.Int16 => TypeCode.Int16,
                TypeKind.UInt16 => TypeCode.UInt16,
                TypeKind.UInt32 => TypeCode.UInt32,
                TypeKind.Int64 => TypeCode.Int64,
                TypeKind.UInt64 => TypeCode.UInt64,
                _ => TypeCode.Int32
            },
            CultureInfo.InvariantCulture);
        return true;
    }
}
