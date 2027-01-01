namespace Socordia.CodeAnalysis.Parsing;

internal sealed class ParseOptionsScope(Action restore) : IDisposable
{
    public void Dispose() => restore();
}
