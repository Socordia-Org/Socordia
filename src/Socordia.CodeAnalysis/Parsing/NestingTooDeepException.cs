namespace Socordia.CodeAnalysis.Parsing;

// One declaration nests deeper than allowed. The parser skips it and continues with the next one.
internal sealed class NestingTooDeepException(int limit)
    : Exception($"The code is nested too deeply (limit: {limit} levels)");
