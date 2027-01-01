namespace Socordia.CodeAnalysis.Parsing;

internal readonly struct NestingScope(Parser parser) : IDisposable
{
    public void Dispose() => parser.Depth--;
}
