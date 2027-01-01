using Flo;
using Socordia.CodeAnalysis.AST;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace SocordiaC.Stages;

// Show the parser's tree, before mixins, macros and lowering replace any of its nodes.
public sealed class PrintAstStage : IHandler<Driver, Driver>
{
    // Escape control characters in literals, but keep operators like + and < readable in the terminal.
    private static readonly JsonSerializerOptions TextOptions = new()
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public Task<Driver> HandleAsync(Driver context, Func<Driver, Task<Driver>> next)
    {
        foreach (var tree in context.Trees)
        {
            Console.Out.WriteLine($"AST: {tree.Document.Name}");
            Print(tree.Declarations, Console.Out);
        }

        return next(context);
    }

    private static void Print(AstNode root, TextWriter writer)
    {
        var seen = new HashSet<AstNode>(ReferenceEqualityComparer.Instance);
        var pending = new Stack<(AstNode Node, int Depth)>();
        pending.Push((root, 0));

        while (pending.TryPop(out var item))
        {
            var (node, depth) = item;
            var line = new StringBuilder().Append(' ', 2 * depth).Append(node.GetType().Name);
            if (node.Span is { } span)
                line.Append($" [{span.Start}..{span.End}]");

            // Child links can share a node. Show the second occurrence but do not walk it again.
            if (!seen.Add(node))
            {
                writer.WriteLine(line.Append(" (shared)"));
                continue;
            }

            foreach (var (key, value) in node.EnumerateProperties())
            {
                var text = value switch
                {
                    null => "null",
                    string or char => JsonSerializer.Serialize(value, TextOptions),
                    bool flag => flag.ToString(),
                    IFormattable scalar => scalar.ToString(null, CultureInfo.InvariantCulture),
                    _ => null
                };
                if (text is not null)
                    line.Append($" {key}={text}");
            }

            writer.WriteLine(line);
            for (var i = node.Children.Count - 1; i >= 0; i--)
            {
                if (node.Children[i] is { } child)
                    pending.Push((child, depth + 1));
            }
        }
    }
}
