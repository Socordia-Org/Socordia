using System.Collections;
using System.Globalization;
using System.Reflection;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Literals;
using Socordia.CodeAnalysis.AST.Patterns;
using Socordia.CodeAnalysis.AST.TypeNames;

namespace Socordia.CodeAnalysis.Macros;

// Matches a pattern against an AST node at macro expansion time. Node patterns use the AST node types and their
// public properties, so a macro can match a call, an identifier's name or a nested argument without walking children
// by hand.
internal sealed class NodePatternMatcher
{
    private readonly MacroArgumentExpression _argument;
    private readonly Dictionary<string, string> _bindings;

    public NodePatternMatcher(MacroArgumentExpression argument, Dictionary<string, string> bindings)
    {
        _argument = argument;
        _bindings = bindings;
    }

    public bool Match(AstNode node, Pattern pattern) => MatchNode(node, pattern);

    private bool MatchNode(AstNode node, Pattern pattern)
    {
        switch (pattern)
        {
            case DiscardPattern:
                return true;

            case BindingPattern binding:
                _bindings[binding.Name.Name] = _argument.SourceOf(node);
                return true;

            case ConstantPattern constant:
                return ConstantEquals(ConstantValue(node), ConstantValue(constant.Value));

            case NamePattern name:
                return TypeMatches(node, name.Name);

            case TypePattern type:
                if (!TypeMatches(node, type.Type))
                {
                    return false;
                }

                if (type.Binding is { } bindingName)
                {
                    _bindings[bindingName.Name] = _argument.SourceOf(node);
                }

                return true;

            case PropertyPattern property:
                return MatchPropertyPattern(node, property);

            case PositionalPattern positional:
                return MatchPositional(node, positional);

            case TuplePattern tuple:
                return MatchChildren(node, tuple.Elements);

            case RangePattern range:
                return MatchRangeNode(node, range);

            default:
                return false;
        }
    }

    private bool MatchPropertyPattern(AstNode node, PropertyPattern pattern)
    {
        if (pattern.HasType && !TypeMatches(node, pattern.Type!))
        {
            return false;
        }

        foreach (var subpattern in pattern.Subpatterns)
        {
            if (!TryGetProperty(node, subpattern.Name.Name, out var value)
                || !MatchValue(value, subpattern.Pattern))
            {
                return false;
            }
        }

        return true;
    }

    private bool MatchPositional(AstNode node, PositionalPattern pattern)
    {
        if (!TypeMatches(node, pattern.Type))
        {
            return false;
        }

        var children = node.Children.ToList();
        var elements = pattern.Elements;
        if (children.Count != elements.Count)
        {
            return false;
        }

        for (var i = 0; i < elements.Count; i++)
        {
            if (!MatchNode(children[i], elements[i]))
            {
                return false;
            }
        }

        return true;
    }

    private bool MatchChildren(AstNode node, IReadOnlyList<Pattern> patterns)
    {
        var children = node.Children.ToList();
        if (children.Count != patterns.Count)
        {
            return false;
        }

        for (var i = 0; i < patterns.Count; i++)
        {
            if (!MatchNode(children[i], patterns[i]))
            {
                return false;
            }
        }

        return true;
    }

    private bool MatchValue(object? value, Pattern pattern)
    {
        switch (pattern)
        {
            case DiscardPattern:
                return true;

            case BindingPattern binding:
                _bindings[binding.Name.Name] = value is AstNode boundNode
                    ? _argument.SourceOf(boundNode)
                    : SourceOfValue(value);
                return true;

            case ConstantPattern constant:
                return ConstantEquals(UnwrapValue(value), ConstantValue(constant.Value));

            case RangePattern range:
                return MatchRangeValue(value, range);

            case NamePattern name:
                if (value is AstNode node)
                {
                    return TypeMatches(node, name.Name);
                }

                return value is not null
                       && string.Equals(UnwrapValue(value)?.ToString(), TypeText(name.Name), StringComparison.Ordinal);

            case TypePattern type:
                return value is AstNode typedNode && MatchNode(typedNode, type);

            case PropertyPattern property:
                return value is AstNode propertyNode && MatchPropertyPattern(propertyNode, property);

            case PositionalPattern positional:
                return value is AstNode positionalNode && MatchPositional(positionalNode, positional);

            case TuplePattern tuple:
                return MatchTupleValue(value, tuple);

            default:
                return false;
        }
    }

    private bool MatchTupleValue(object? value, TuplePattern pattern)
    {
        if (value is AstNode node)
        {
            return MatchChildren(node, pattern.Elements);
        }

        if (value is null || value is string || value is not IEnumerable enumerable)
        {
            return false;
        }

        var items = enumerable.Cast<object?>().ToList();
        if (items.Count != pattern.Elements.Count)
        {
            return false;
        }

        for (var i = 0; i < items.Count; i++)
        {
            if (!MatchValue(items[i], pattern.Elements[i]))
            {
                return false;
            }
        }

        return true;
    }

    private bool MatchRangeNode(AstNode node, RangePattern range)
    {
        return MatchRangeValue(ConstantValue(node), range);
    }

    private static bool MatchRangeValue(object? value, RangePattern range)
    {
        if (!TryGetNumber(UnwrapValue(value), out var number))
        {
            return false;
        }

        if (range.HasStart)
        {
            if (!TryGetNumber(ConstantValue(range.Start!), out var start) || number < start)
            {
                return false;
            }
        }

        if (range.HasEnd)
        {
            if (!TryGetNumber(ConstantValue(range.End!), out var end))
            {
                return false;
            }

            if (range.ExclusiveEnd ? number >= end : number > end)
            {
                return false;
            }
        }

        return range.HasStart || range.HasEnd;
    }

    private static bool TryGetProperty(AstNode node, string name, out object? value)
    {
        value = null;
        try
        {
            var property = node.GetType().GetProperty(name,
                BindingFlags.Public | BindingFlags.Instance);
            if (property is null || property.GetIndexParameters().Length > 0)
            {
                return false;
            }

            value = property.GetValue(node);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static bool TypeMatches(AstNode node, TypeName patternType)
    {
        var wanted = TypeText(patternType);
        if (wanted.Length == 0)
        {
            return false;
        }

        for (var type = node.GetType(); type is not null; type = type.BaseType)
        {
            if (TypeHasName(type, wanted))
            {
                return true;
            }
        }

        return node.GetType().GetInterfaces().Any(interfaceType => TypeHasName(interfaceType, wanted));
    }

    private static bool TypeHasName(Type type, string wanted)
    {
        return wanted.Contains('.')
            ? string.Equals(type.FullName, wanted, StringComparison.Ordinal)
            : string.Equals(type.Name, wanted, StringComparison.Ordinal);
    }

    private static string TypeText(TypeName typeName)
    {
        return typeName switch
        {
            SimpleTypeName simple => simple.Name,
            QualifiedTypeName qualified => qualified.FullName,
            _ => typeName.ToString() ?? string.Empty
        };
    }

    private static object? UnwrapValue(object? value)
    {
        return value switch
        {
            LiteralNode literal => literal.Value,
            NoneLiteral => null,
            _ => value
        };
    }

    private static object? ConstantValue(AstNode node)
    {
        switch (node)
        {
            case LiteralNode literal:
                return literal.Value;

            case NoneLiteral:
                return null;

            case UnaryOperatorExpression { Operator: "-" } unary:
                var operand = ConstantValue(unary.Operand);
                return operand is null ? null : Negate(operand);

            default:
                return null;
        }
    }

    private static object? Negate(object value)
    {
        try
        {
            return value switch
            {
                sbyte number => -number,
                byte number => -number,
                short number => -number,
                ushort number => -number,
                int number => -number,
                uint number => -number,
                long number => -number,
                ulong number => -(decimal)number,
                float number => -number,
                double number => -number,
                decimal number => -number,
                _ => value
            };
        }
        catch (OverflowException)
        {
            return value;
        }
    }

    private static bool ConstantEquals(object? left, object? right)
    {
        left = UnwrapValue(left);
        right = UnwrapValue(right);

        if (left is null || right is null)
        {
            return left is null && right is null;
        }

        if (TryGetNumber(left, out var leftNumber) && TryGetNumber(right, out var rightNumber))
        {
            return leftNumber.Equals(rightNumber);
        }

        return Equals(left, right) || string.Equals(left.ToString(), right.ToString(), StringComparison.Ordinal);
    }

    private static bool TryGetNumber(object? value, out double number)
    {
        number = 0;
        switch (value)
        {
            case sbyte or byte or short or ushort or int or uint or long or ulong or float or double or decimal:
                number = Convert.ToDouble(value, CultureInfo.InvariantCulture);
                return true;
            default:
                return false;
        }
    }

    private static string SourceOfValue(object? value)
    {
        return value switch
        {
            null => "null",
            string text => "\"" + text.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"",
            char character => "'" + character + "'",
            bool flag => flag ? "true" : "false",
            IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture) ?? string.Empty,
            _ => value.ToString() ?? string.Empty
        };
    }
}
