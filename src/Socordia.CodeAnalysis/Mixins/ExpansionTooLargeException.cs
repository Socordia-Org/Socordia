namespace Socordia.CodeAnalysis.Mixins;

internal sealed class ExpansionTooLargeException(int limit)
    : Exception($"The expansion generates more than {limit} characters and was stopped");
