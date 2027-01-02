using System.Text.Json;
using System.Text.Json.Serialization;

namespace Socordia.CodeAnalysis.Mixins;

public sealed record ExpansionSourceSpan(string Document, int StartLine, int StartColumn, int EndLine, int EndColumn, string? Text);
public sealed record ExpansionRuleTrace(ExpansionSourceSpan? Rule, string Selector, bool Considered, bool Selected, string Reason);
public sealed record ExpansionEvent(string Kind, ExpansionSourceSpan? Source, string? Name, string? Value, string? Rendered);
public sealed record ExpansionTargetTrace(ExpansionSourceSpan? Target, IReadOnlyList<ExpansionRuleTrace> Rules, IReadOnlyList<ExpansionEvent> Events, GeneratedSource GeneratedSource, IReadOnlyList<string> Diagnostics);
public sealed record ExpansionTrace(string Project, ExpansionSourceSpan? Mixin, IReadOnlyList<ExpansionTargetTrace> Targets)
{
    public static string ToJson(ExpansionTrace trace) => JsonSerializer.Serialize(trace, new JsonSerializerOptions { WriteIndented = true, DefaultIgnoreCondition = JsonIgnoreCondition.Never });
    public string ToText(bool verbose = false)
    {
        var text = $"Mixin expansion trace: {Project}{Environment.NewLine}";
        foreach (var target in Targets)
        {
            text += $"Target: {target.GeneratedSource.Target}{Environment.NewLine}";
            text += $"  Mixin: {target.GeneratedSource.Mixin}{Environment.NewLine}";
            foreach (var rule in target.Rules.Where(r => verbose || r.Selected))
                text += $"  Rule: {rule.Selector} {(rule.Selected ? "selected" : rule.Reason)}{Environment.NewLine}";
            foreach (var evt in target.Events)
                text += $"  {evt.Kind}{(evt.Name is null ? "" : $" {evt.Name}")}{(evt.Value is null ? "" : $" = {evt.Value}")}{Environment.NewLine}";
            text += "  Generated source:" + Environment.NewLine + target.GeneratedSource.Source + Environment.NewLine;
        }
        return text;
    }
}
public sealed record GeneratedSource(string Target, string Mixin, string Source);
