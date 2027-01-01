namespace Socordia.CodeAnalysis.Parsing;

// The parse exceeded a budget and can not continue.
internal sealed class ParseAbortedException(string message) : Exception(message);
