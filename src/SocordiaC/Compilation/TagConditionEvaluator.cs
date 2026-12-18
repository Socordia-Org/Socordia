using Cilica.AsmIO;
using Cilica.IR;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Literals;
using System.Globalization;
using System.Reflection;

namespace SocordiaC.Compilation;

// Evaluates a tag condition at compile time against a constant value. The condition uses the tag's value parameter
// name directly, with comparisons, arithmetic and boolean operators.
public static class TagConditionEvaluator
{
    public static bool IsSupported(AstNode node, string parameterName) => node switch
    {
        LiteralNode or NoneLiteral => true,
        Identifier id => id.Name == parameterName,
        UnaryOperatorExpression unary =>
            (unary.Operator is "!" or "-" or "+") && IsSupported(unary.Operand, parameterName),
        BinaryOperatorExpression { Operator: "." } access =>
            IsSupported(access.Left, parameterName) && access.Right is Identifier,
        BinaryOperatorExpression binary =>
            (binary.Operator is "+" or "-" or "*" or "/" or "%"
                or "==" or "!=" or "<" or ">" or "<=" or ">="
                or "&&" or "||" or "and" or "or")
            && IsSupported(binary.Left, parameterName) && IsSupported(binary.Right, parameterName),
        _ => false
    };

    // Reads a constant instruction into the ordinary value the evaluator works with. Non-constants return false.
    public static bool TryGetConstant(Value value, out object? constant)
    {
        switch (value)
        {
            case ConstInt integer when integer.ResultType == PrimType.Bool:
                constant = integer.Value != 0;
                return true;
            case ConstInt integer:
                constant = integer.IsUnsigned ? (decimal)integer.UValue : (decimal)integer.Value;
                return true;
            case ConstFloat real:
                constant = real.Value;
                return true;
            case ConstString text:
                constant = text.Value;
                return true;
            case ConstNull:
                constant = null;
                return true;
            default:
                constant = null;
                return false;
        }
    }

    // Evaluates the tag condition for a constant value of its base type. False means the evaluator does not cover the
    // condition or the value, so the caller emits a runtime check instead.
    public static bool TryEvaluateTag(TagDefinition tag, TypeDesc baseType, object? value, out bool result)
    {
        if (tag.StandardKind is { } kind)
        {
            return TryEvaluateStandard(kind, baseType, value, out result);
        }

        if (tag.Condition is not null
            && TryEvaluate(tag.Condition, tag.ParameterName, value, out var evaluated) && evaluated is bool matched)
        {
            result = matched;
            return true;
        }

        if (tag.ClrType is { } clrType)
        {
            return TryEvaluateByReflection(clrType, baseType, value, out result);
        }

        result = false;
        return false;
    }

    // A tag of a referenced library evaluates its condition through the static `Evaluate` method of the emitted type.
    private static bool TryEvaluateByReflection(Type clrType, TypeDesc baseType, object? constant, out bool result)
    {
        result = false;
        if (!TryClrType(baseType, out var argumentType))
        {
            return false;
        }

        foreach (var method in clrType.GetMethods(BindingFlags.Public | BindingFlags.Static))
        {
            if (method.Name != "Evaluate" || method.IsGenericMethod)
            {
                continue;
            }

            var parameters = method.GetParameters();
            if (parameters.Length != 1 || parameters[0].ParameterType != argumentType)
            {
                continue;
            }

            object? argument;
            try
            {
                argument = ConvertConstant(constant, argumentType);
            }
            catch (Exception)
            {
                continue;
            }

            try
            {
                if (method.Invoke(null, [argument]) is bool matched)
                {
                    result = matched;
                    return true;
                }
            }
            catch (Exception)
            {
                return false;
            }
        }

        return false;
    }

    private static bool TryClrType(TypeDesc type, out Type clrType)
    {
        clrType = typeof(object);

        if (type is TypeDefOrSpec declared && declared.Namespace == "System" && declared.Name == "Decimal")
        {
            clrType = typeof(decimal);
            return true;
        }

        if (type is not PrimType primitive)
        {
            return false;
        }

        if (primitive == PrimType.SByte) clrType = typeof(sbyte);
        else if (primitive == PrimType.Byte) clrType = typeof(byte);
        else if (primitive == PrimType.Int16) clrType = typeof(short);
        else if (primitive == PrimType.UInt16) clrType = typeof(ushort);
        else if (primitive == PrimType.Int32) clrType = typeof(int);
        else if (primitive == PrimType.UInt32) clrType = typeof(uint);
        else if (primitive == PrimType.Int64) clrType = typeof(long);
        else if (primitive == PrimType.UInt64) clrType = typeof(ulong);
        else if (primitive == PrimType.Single) clrType = typeof(float);
        else if (primitive == PrimType.Double) clrType = typeof(double);
        else if (primitive == PrimType.Bool) clrType = typeof(bool);
        else if (primitive == PrimType.Char) clrType = typeof(char);
        else if (primitive == PrimType.String) clrType = typeof(string);
        else if (primitive == PrimType.Object) clrType = typeof(object);
        else return false;

        return true;
    }

    private static object? ConvertConstant(object? constant, Type target)
    {
        if (constant is null)
        {
            return target.IsValueType ? throw new InvalidOperationException() : null;
        }

        if (target == typeof(string))
        {
            return constant as string ?? throw new InvalidOperationException();
        }

        if (target == typeof(bool))
        {
            return constant is bool flag ? flag : Convert.ToBoolean(constant, CultureInfo.InvariantCulture);
        }

        return Convert.ChangeType(constant, target, CultureInfo.InvariantCulture);
    }

    public static bool TryEvaluateStandard(StandardTagKind kind, TypeDesc baseType, object? value, out bool result)
    {
        switch (kind)
        {
            case StandardTagKind.NotNull:
                result = TagRules.IsValueType(baseType) || value is not null;
                return true;

            case StandardTagKind.NonEmpty:
                result = value is string text && text.Length > 0;
                return true;

            case StandardTagKind.Empty:
                result = value is null || (value is string empty && empty.Length == 0);
                return true;

            case StandardTagKind.Finite:
                if (value is double real)
                {
                    result = double.IsFinite(real);
                    return true;
                }

                result = false;
                return false;
        }

        if (value is decimal integer)
        {
            result = kind switch
            {
                StandardTagKind.NonZero => integer != 0,
                StandardTagKind.Positive => integer > 0,
                StandardTagKind.NonNegative => integer >= 0,
                StandardTagKind.Negative => integer < 0,
                StandardTagKind.NonPositive => integer <= 0,
                StandardTagKind.Even => integer % 2 == 0,
                StandardTagKind.Odd => integer % 2 != 0,
                _ => false
            };

            return kind is not (StandardTagKind.Finite or StandardTagKind.NonEmpty or StandardTagKind.Empty
                or StandardTagKind.NotNull);
        }

        if (value is double number)
        {
            result = kind switch
            {
                StandardTagKind.NonZero => !double.IsNaN(number) && number != 0,
                StandardTagKind.Positive => !double.IsNaN(number) && number > 0,
                StandardTagKind.NonNegative => !double.IsNaN(number) && number >= 0,
                StandardTagKind.Negative => !double.IsNaN(number) && number < 0,
                StandardTagKind.NonPositive => !double.IsNaN(number) && number <= 0,
                _ => false
            };

            return kind is StandardTagKind.NonZero or StandardTagKind.Positive or StandardTagKind.NonNegative
                or StandardTagKind.Negative or StandardTagKind.NonPositive;
        }

        result = false;
        return false;
    }

    public static bool TryEvaluate(AstNode node, string parameterName, object? bound, out object? result)
    {
        switch (node)
        {
            case LiteralNode literal:
                result = Normalize(literal.Value);
                return true;

            case NoneLiteral:
                result = null;
                return true;

            case Identifier id when id.Name == parameterName:
                result = bound;
                return true;

            case UnaryOperatorExpression unary:
                if (!TryEvaluate(unary.Operand, parameterName, bound, out var operand))
                {
                    result = null;
                    return false;
                }

                return TryEvaluateUnary(unary.Operator, operand, out result);

            case BinaryOperatorExpression binary:
                if (!TryEvaluate(binary.Left, parameterName, bound, out var left)
                    || !TryEvaluate(binary.Right, parameterName, bound, out var right))
                {
                    result = null;
                    return false;
                }

                return TryEvaluateBinary(binary.Operator, left, right, out result);

            default:
                result = null;
                return false;
        }
    }

    private static bool TryEvaluateUnary(string op, object? operand, out object? result)
    {
        result = null;

        switch (op)
        {
            case "!" when operand is bool flag:
                result = !flag;
                return true;
            case "+":
                result = operand;
                return true;
            case "-" when operand is decimal integer:
                result = -integer;
                return true;
            case "-" when operand is double number:
                result = -number;
                return true;
            default:
                return false;
        }
    }

    private static bool TryEvaluateBinary(string op, object? left, object? right, out object? result)
    {
        result = null;

        if (op is "&&" or "and")
        {
            if (left is bool leftFlag && right is bool rightFlag)
            {
                result = leftFlag && rightFlag;
                return true;
            }

            return false;
        }

        if (op is "||" or "or")
        {
            if (left is bool leftFlag && right is bool rightFlag)
            {
                result = leftFlag || rightFlag;
                return true;
            }

            return false;
        }

        if (op is "==" or "!=")
        {
            if (!TryEqual(left, right, out var equal))
            {
                return false;
            }

            result = op == "==" ? equal : !equal;
            return true;
        }

        if (op is "<" or ">" or "<=" or ">=")
        {
            if (!TryCompare(left, right, out var comparison))
            {
                return false;
            }

            result = op switch
            {
                "<" => comparison < 0,
                ">" => comparison > 0,
                "<=" => comparison <= 0,
                ">=" => comparison >= 0,
                _ => false
            };
            return true;
        }

        if (op is "+" or "-" or "*" or "/" or "%")
        {
            return TryArithmetic(op, left, right, out result);
        }

        return false;
    }

    private static bool TryEqual(object? left, object? right, out bool equal)
    {
        if (left is null || right is null)
        {
            equal = left is null && right is null;
            return true;
        }

        if (left is string leftText && right is string rightText)
        {
            equal = leftText == rightText;
            return true;
        }

        if (left is bool leftFlag && right is bool rightFlag)
        {
            equal = leftFlag == rightFlag;
            return true;
        }

        if (left is decimal leftDecimal && right is decimal rightDecimal)
        {
            equal = leftDecimal == rightDecimal;
            return true;
        }

        if (IsNumber(left) && IsNumber(right))
        {
            var x = ToDouble(left);
            var y = ToDouble(right);
            equal = x == y;
            return true;
        }

        equal = false;
        return false;
    }

    private static bool TryCompare(object? left, object? right, out int comparison)
    {
        comparison = 0;

        if (left is decimal leftDecimal && right is decimal rightDecimal)
        {
            comparison = leftDecimal.CompareTo(rightDecimal);
            return true;
        }

        if (IsNumber(left) && IsNumber(right))
        {
            var x = ToDouble(left);
            var y = ToDouble(right);
            comparison = x.CompareTo(y);
            return true;
        }

        if (left is string leftText && right is string rightText)
        {
            comparison = string.CompareOrdinal(leftText, rightText);
            return true;
        }

        return false;
    }

    private static bool TryArithmetic(string op, object? left, object? right, out object? result)
    {
        result = null;

        if (left is decimal leftDecimal && right is decimal rightDecimal)
        {
            if (op is "/" or "%" && rightDecimal == 0)
            {
                return false;
            }

            result = op switch
            {
                "+" => leftDecimal + rightDecimal,
                "-" => leftDecimal - rightDecimal,
                "*" => leftDecimal * rightDecimal,
                "/" => leftDecimal / rightDecimal,
                "%" => leftDecimal % rightDecimal,
                _ => null
            };
            return result is not null;
        }

        if (IsNumber(left) && IsNumber(right))
        {
            var x = ToDouble(left);
            var y = ToDouble(right);
            if (op is "/" or "%" && y == 0)
            {
                return false;
            }

            result = op switch
            {
                "+" => x + y,
                "-" => x - y,
                "*" => x * y,
                "/" => x / y,
                "%" => x % y,
                _ => null
            };
            return result is not null;
        }

        return false;
    }

    private static bool IsNumber(object? value) => value is decimal or double;

    private static double ToDouble(object? value) => value switch
    {
        double real => real,
        decimal integer => (double)integer,
        _ => 0
    };

    private static object? Normalize(object? value) => value switch
    {
        null => null,
        bool flag => flag,
        string text => text,
        decimal number => number,
        byte b => (decimal)b,
        sbyte sb => (decimal)sb,
        short s => (decimal)s,
        ushort us => (decimal)us,
        int i => (decimal)i,
        uint ui => (decimal)ui,
        long l => (decimal)l,
        ulong ul => (decimal)ul,
        float f => (double)f,
        double d => d,
        char c => (decimal)c,
        _ => throw new NotSupportedException($"Unsupported literal type {value.GetType().Name}")
    };
}
