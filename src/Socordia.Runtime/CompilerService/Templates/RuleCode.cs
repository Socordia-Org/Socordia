namespace Socordia.Core.CompilerService.Templates;

// `$code(side, expression)` - the code of the rule of the mixin that fits the declared type of the expression.
public sealed class RuleCode(string side, string expression) : Fragment
{
    public string Side { get; } = side;
    public string Expression { get; } = expression;
}