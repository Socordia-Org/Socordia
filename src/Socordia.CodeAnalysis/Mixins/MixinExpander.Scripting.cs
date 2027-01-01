using MrKWatkins.Ast.Position;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.Mixins.Scripting;
using Socordia.CodeAnalysis.Mixins.Templates;
using Socordia.CodeAnalysis.Parsing;

namespace Socordia.CodeAnalysis.Mixins;

// Mixins with parameterized quotes: a member that splices is run as a script that can ask about any type.
public sealed partial class MixinExpander
{
    private static bool IsScriptQuote(IReadOnlyList<TemplateFragment> body) =>
        body is [TemplateLiteral literal] && MixinTemplateModelBuilder.IsParameterizedQuote(literal.Text);

    private static bool IsScriptMember(IReadOnlyList<TemplateFragment> body) =>
        body is [TemplateLiteral literal] && literal.Text.Contains("$splice(", StringComparison.Ordinal);

    private ScriptContext? ScriptContextOf(MixinTemplateModel template, string target, Declaration? declaration,
        MixinReference reference, TextFile? document, IReadOnlyDictionary<string, string> arguments)
    {
        var quotes = new Dictionary<string, ScriptQuote>(StringComparer.Ordinal);
        var context = new ScriptContext(target, declaration, reference, document, arguments, template.TypeParameters,
            quotes);

        foreach (var member in template.Members.Where(member => IsScriptQuote(member.Body)))
        {
            try
            {
                var quote = ScriptParser.ParseQuote(MixinTemplateRenderer.Render(member.Body));
                quotes[quote.Name] = quote;
            }
            catch (ScriptException exception)
            {
                ReportScript(context, $"Mixin '{reference.Name}': {exception.Message}", null, warning: false);
            }
        }

        return quotes.Count == 0 ? null : context;
    }

    private string RunScript(ScriptContext context, IReadOnlyList<TemplateFragment> body)
    {
        var scope = new ScriptScope();
        var names = new Dictionary<string, string>(StringComparer.Ordinal) { ["SELF"] = context.Target };

        foreach (var (name, value) in context.Arguments)
        {
            scope.Declare(name, value);

            if (context.TypeParameters.Contains(name))
                names[name] = value;
        }

        scope.Declare("SELF", context.Target);

        try
        {
            var runner = new ScriptRunner(context.Quotes, names, ScriptFunctions(context));
            return runner.Run(MixinTemplateRenderer.Render(body), scope);
        }
        catch (Exception exception) when (exception is ScriptException or FormatException or OverflowException)
        {
            ReportScript(context, $"Mixin '{context.Reference.Name}': {exception.Message}", null, warning: false);
            return string.Empty;
        }
    }

    // A script runs once per rendering, so a message that is already there is not added again.
    private void ReportScript(ScriptContext context, string text, object? at, bool warning)
    {
        if (messages.Any(message => message.Text == text))
            return;

        var position = at is ReflectedAttribute attribute ? PositionOf(attribute.Node, context.Document) : null;
        position ??= PositionOf(context.Reference, context.Document);

        messages.Add(position is null
            ? warning ? Message.Warning(text) : Message.Error(text)
            : warning ? Message.Warning(text, position) : Message.Error(text, position));
    }

    private sealed record ScriptContext(string Target, Declaration? Declaration, MixinReference Reference,
        TextFile? Document, IReadOnlyDictionary<string, string> Arguments, IReadOnlyCollection<string> TypeParameters,
        IReadOnlyDictionary<string, ScriptQuote> Quotes);
}
