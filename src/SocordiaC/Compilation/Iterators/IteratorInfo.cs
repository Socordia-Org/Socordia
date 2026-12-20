using Cilica.AsmIO;

namespace SocordiaC.Compilation.Iterators;

// The shape of an iterator's declared return type: what it produces, and whether it is itself an enumerator
// (IEnumerator<T>/IEnumerator) or an enumerable whose GetEnumerator returns one (IEnumerable<T>/IEnumerable).
public sealed class IteratorInfo
{
    public required TypeDesc ReturnType { get; init; }
    public required TypeDesc ElementType { get; init; }
    public required bool IsEnumerator { get; init; }
    public required bool IsGeneric { get; init; }
    public required bool IsAsync { get; init; }
}
