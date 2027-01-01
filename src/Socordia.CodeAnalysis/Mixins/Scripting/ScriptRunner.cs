using System.Text;

namespace Socordia.CodeAnalysis.Mixins.Scripting;

// Runs a scripted member: copies its code and runs the `$` constructs in it. `names` are replaced in copied code.
internal sealed class ScriptRunner(
    IReadOnlyDictionary<string, ScriptQuote> quotes,
    IReadOnlyDictionary<string, string> names,
    IReadOnlyDictionary<string, ScriptFunction> functions)
{
    private const int MaxSpliceDepth = 64;
    private const int MaxSteps = 1_000_000;
    private const int MaxOutput = 2_000_000;
    private readonly StringBuilder _output = new();
    private int _depth;
    private int _steps;

    public string Run(string source, ScriptScope scope)
    {
        Execute(ScriptParser.Parse(source), scope);
        return _output.ToString();
    }

    private void Execute(IReadOnlyList<ScriptNode> nodes, ScriptScope scope)
    {
        foreach (var node in nodes)
        {
            if (++_steps > MaxSteps || _output.Length > MaxOutput)
                throw new ScriptException("The expansion is too large.");

            switch (node)
            {
                case ScriptText text:
                    WriteCode(text.Text);
                    break;
                case ScriptInterpolation interpolation:
                    _output.Append(ScriptEvaluator.Text(Evaluate(interpolation.Expression, scope)));
                    break;
                case ScriptDeclare declare:
                    scope.Declare(declare.Name, Evaluate(declare.Expression, scope));
                    break;
                case ScriptAssign assign:
                    scope.Assign(assign.Name, Evaluate(assign.Expression, scope));
                    break;
                case ScriptCall call:
                    Evaluate(call.Expression, scope);
                    break;
                case ScriptIf condition:
                    Execute(ScriptEvaluator.Truthy(Evaluate(condition.Condition, scope))
                        ? condition.Then
                        : condition.Else, new ScriptScope(scope));
                    break;
                case ScriptFor loop:
                    if (Evaluate(loop.Expression, scope) is not System.Collections.IEnumerable items)
                        throw new ScriptException($"'{loop.Expression}' is no list.");

                    foreach (var item in items)
                    {
                        var inner = new ScriptScope(scope);
                        inner.Declare(loop.Variable, item);
                        Execute(loop.Body, inner);
                    }

                    break;
                case ScriptSplice splice:
                    Splice(splice, scope);
                    break;
            }
        }
    }

    private void Splice(ScriptSplice splice, ScriptScope scope)
    {
        if (!quotes.TryGetValue(splice.Quote, out var quote))
            throw new ScriptException($"There is no quoted fragment named '{splice.Quote}'.");

        if (quote.Parameters.Count != splice.Arguments.Count)
            throw new ScriptException($"'{quote.Name}' takes {quote.Parameters.Count} argument(s), "
                                      + $"but {splice.Arguments.Count} were given.");

        var inner = new ScriptScope(scope);
        for (var index = 0; index < quote.Parameters.Count; index++)
            inner.Declare(quote.Parameters[index], Evaluate(splice.Arguments[index], scope));

        if (++_depth > MaxSpliceDepth)
            throw new ScriptException($"'{quote.Name}' splices itself more than {MaxSpliceDepth} times.");

        Execute(quote.Body, inner);
        _depth--;
    }

    // Copies code, with `SELF` and the type parameters of the mixin replaced by what they stand for.
    private void WriteCode(string code)
    {
        var index = 0;

        while (index < code.Length)
        {
            if (!char.IsLetter(code[index]) && code[index] != '_')
            {
                _output.Append(code[index++]);
                continue;
            }

            var end = index;
            while (end < code.Length && (char.IsLetterOrDigit(code[end]) || code[end] == '_'))
                end++;

            var word = code[index..end];
            _output.Append(names.GetValueOrDefault(word, word));
            index = end;
        }
    }

    private object? Evaluate(string expression, ScriptScope scope) =>
        ScriptEvaluator.Evaluate(expression, scope, functions);
}
