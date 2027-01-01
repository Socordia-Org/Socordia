using System.Globalization;
using System.Text;

namespace Socordia.CodeAnalysis.Mixins.Scripting;

// Evaluates one compile-time expression of a script.
internal sealed class ScriptEvaluator
{
    private readonly string _text;
    private readonly ScriptScope _scope;
    private readonly IReadOnlyDictionary<string, ScriptFunction> _functions;
    private int _position;

    // Set while the right side of `&&` or `||` is only read, because the left side already decides.
    private int _skipping;

    private ScriptEvaluator(string text, ScriptScope scope, IReadOnlyDictionary<string, ScriptFunction> functions)
    {
        _text = text;
        _scope = scope;
        _functions = functions;
    }

    public static object? Evaluate(string text, ScriptScope scope,
        IReadOnlyDictionary<string, ScriptFunction> functions)
    {
        var evaluator = new ScriptEvaluator(text, scope, functions);
        var value = evaluator.Or();
        evaluator.SkipSpaces();

        return evaluator._position < text.Length
            ? throw new ScriptException($"Unexpected '{text[evaluator._position]}' in '{text}'.")
            : value;
    }

    public static bool Truthy(object? value) => value switch
    {
        null => false,
        bool boolean => boolean,
        string text => text.Length > 0,
        int number => number != 0,
        System.Collections.ICollection collection => collection.Count > 0,
        _ => true
    };

    public static string Text(object? value) => value switch
    {
        null => string.Empty,
        bool boolean => boolean ? "true" : "false",
        IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? string.Empty
    };

    private object? Or()
    {
        var left = And();

        while (Consume("||"))
        {
            var decided = Truthy(left);
            _skipping += decided ? 1 : 0;
            var right = And();
            _skipping -= decided ? 1 : 0;
            left = decided || Truthy(right);
        }

        return left;
    }

    private object? And()
    {
        var left = Equality();

        while (Consume("&&"))
        {
            var decided = !Truthy(left);
            _skipping += decided ? 1 : 0;
            var right = Equality();
            _skipping -= decided ? 1 : 0;
            left = !decided && Truthy(right);
        }

        return left;
    }

    private object? Equality()
    {
        var left = Comparison();

        while (true)
        {
            if (Consume("=="))
                left = Equals(left, Comparison());
            else if (Consume("!="))
                left = !Equals(left, Comparison());
            else
                return left;
        }
    }

    private object? Comparison()
    {
        var left = Sum();

        while (true)
        {
            if (Consume("<="))
                left = Number(left) <= Number(Sum());
            else if (Consume(">="))
                left = Number(left) >= Number(Sum());
            else if (Consume("<"))
                left = Number(left) < Number(Sum());
            else if (Consume(">"))
                left = Number(left) > Number(Sum());
            else
                return left;
        }
    }

    private object? Sum()
    {
        var left = Unary();

        while (true)
        {
            if (Consume("+"))
            {
                var right = Unary();
                left = left is int first && right is int second ? first + second : Text(left) + Text(right);
            }
            else if (Consume("-"))
                left = Number(left) - Number(Unary());
            else
                return left;
        }
    }

    private object? Unary()
    {
        System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
        if (Consume("!"))
            return !Truthy(Unary());

        return Consume("-") ? -Number(Unary()) : Postfix();
    }

    private object? Postfix()
    {
        var value = Primary();

        while (Consume("."))
        {
            var property = Word();
            if (_skipping > 0)
                continue;

            if (value is not IScriptObject target || !target.TryGet(property, out value))
                throw new ScriptException($"'{Text(value)}' has no property '{property}'.");
        }

        return value;
    }

    private object? Primary()
    {
        SkipSpaces();
        if (_position >= _text.Length)
            throw new ScriptException($"A value is missing in '{_text}'.");

        var current = _text[_position];

        if (current is '"' or '\'')
            return String(current);

        if (char.IsAsciiDigit(current))
            return int.Parse(Word(), CultureInfo.InvariantCulture);

        if (Consume("("))
        {
            var inner = Or();
            Expect(")");
            return inner;
        }

        Consume("$");
        var name = Word();

        switch (name)
        {
            case "":
                throw new ScriptException($"Unexpected '{current}' in '{_text}'.");
            case "true":
                return true;
            case "false":
                return false;
            case "null":
                return null;
        }

        if (Consume("("))
            return Call(name);

        if (_scope.TryGet(name, out var value))
            return value;

        return _skipping > 0 ? null : throw new ScriptException($"'{name}' is not defined.");
    }

    private object? Call(string name)
    {
        var arguments = new List<object?>();
        object? at = null;

        while (!Consume(")"))
        {
            SkipSpaces();
            var start = _position;

            if (Word() == "at" && Consume(":"))
                at = Or();
            else
            {
                _position = start;
                arguments.Add(Or());
            }

            if (!Consume(","))
            {
                Expect(")");
                break;
            }
        }

        if (!_functions.TryGetValue(name, out var function))
            throw new ScriptException($"Unknown compile-time function '{name}'.");

        return _skipping > 0 ? null : function(arguments, at);
    }

    private string String(char quote)
    {
        var result = new StringBuilder();

        for (_position++; _position < _text.Length && _text[_position] != quote; _position++)
        {
            if (_text[_position] == '\\' && _position + 1 < _text.Length)
                _position++;

            result.Append(_text[_position]);
        }

        _position++;
        return result.ToString();
    }

    private int Number(object? value) => value switch
    {
        int number => number,
        null when _skipping > 0 => 0,
        _ => throw new ScriptException($"'{Text(value)}' is no number.")
    };

    private string Word()
    {
        SkipSpaces();
        var start = _position;
        while (_position < _text.Length && (char.IsLetterOrDigit(_text[_position]) || _text[_position] == '_'))
            _position++;

        return _text[start.._position];
    }

    private bool Consume(string token)
    {
        SkipSpaces();
        if (_position + token.Length > _text.Length
            || string.CompareOrdinal(_text, _position, token, 0, token.Length) != 0)
            return false;

        // `!` must not take the first half of `!=`.
        if (token == "!" && _position + 1 < _text.Length && _text[_position + 1] == '=')
            return false;

        _position += token.Length;
        return true;
    }

    private void Expect(string token)
    {
        if (!Consume(token))
            throw new ScriptException($"'{token}' is missing in '{_text}'.");
    }

    private void SkipSpaces()
    {
        while (_position < _text.Length && char.IsWhiteSpace(_text[_position]))
            _position++;
    }
}
