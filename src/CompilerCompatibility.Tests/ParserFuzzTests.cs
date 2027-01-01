using MrKWatkins.Ast.Position;
using Socordia.CodeAnalysis.Parsing;
using Xunit;

namespace CompilerCompatibility.Tests;

// Damages every `.scs` file of the repository in seeded ways. A new language feature adds a fixture and is thereby
// fuzzed as well.
public class ParserFuzzTests
{
    private static readonly string[] UnknownTokens =
        ["..", "...", "$", "$unknown {", "<", ">", "{", "}", "(", ")", "#", "@", "`", "\"", "'", "/*", "1", "?", "::"];

    // Messages that mean an exception was caught by a boundary, so the code behind it has a bug.
    private static readonly string[] InternalFailures =
        ["The parser failed", "could not be applied", "could not be read:", "could not be expanded"];

    public static TheoryData<int> Shards => [0, 1, 2, 3, 4, 5, 6, 7];

    [Theory]
    [MemberData(nameof(Shards))]
    public void DamagedSources_AreSurvived(int shard)
    {
        var root = SourceRoot();
        List<string> files = [.. Directory.EnumerateFiles(root, "*.scs", SearchOption.AllDirectories)
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")
                           && !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
            .Order(StringComparer.Ordinal)];
        List<string> libraries = [.. files.Where(file => file.Contains($"Mixins{Path.DirectorySeparatorChar}"))
            .Where(file => file.Contains("Socordia.Base"))
            .Select(File.ReadAllText)];

        Assert.NotEmpty(files);
        var failures = new List<string>();

        for (var index = shard; index < files.Count; index += Shards.Count)
        {
            var random = new Random(index);
            var source = File.ReadAllText(files[index]);

            foreach (var (kind, damaged) in Damage(source, random))
            {
                var messages = ResilientParsingHarness.Run(damaged, libraries);

                if (messages.FirstOrDefault(message => InternalFailures.Any(message.Contains)) is { } internalFailure)
                    failures.Add($"{Path.GetRelativePath(root, files[index])} ({kind}): {internalFailure}");
            }
        }

        Assert.True(failures.Count == 0, string.Join("\n", failures.Take(30)));
    }

    private static IEnumerable<(string Kind, string Source)> Damage(string source, Random random)
    {
        List<Token> tokens = [.. new Lexer().Tokenize(new TextFile("fuzz.scs", source))
            .Where(token => token.Start >= 0 && token.End > token.Start && token.End <= source.Length)];

        if (tokens.Count < 2)
            yield break;

        for (var round = 0; round < 3; round++)
        {
            var first = tokens[random.Next(tokens.Count)];
            var second = tokens[random.Next(tokens.Count)];
            var unknown = UnknownTokens[random.Next(UnknownTokens.Length)];

            yield return ("prefix", source[..first.End]);
            yield return ("deleted", source[..first.Start] + source[first.End..]);
            yield return ("duplicated", source[..first.End] + " " + source[first.Start..]);
            yield return ("replaced", source[..first.Start] + unknown + source[first.End..]);
            yield return ("unknown", source[..first.Start] + unknown + " " + source[first.Start..]);

            var (left, right) = first.Start <= second.Start ? (first, second) : (second, first);

            if (left.End <= right.Start)
            {
                yield return ("swapped", source[..left.Start] + source[right.Start..right.End]
                    + source[left.End..right.Start] + source[left.Start..left.End] + source[right.End..]);
            }
        }
    }

    private static string SourceRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null && !Directory.Exists(Path.Combine(directory.FullName, "Socordia.Base")))
            directory = directory.Parent;

        return directory?.FullName ?? throw new InvalidOperationException("The source folder was not found.");
    }
}
