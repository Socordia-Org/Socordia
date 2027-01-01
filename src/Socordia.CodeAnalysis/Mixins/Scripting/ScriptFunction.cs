namespace Socordia.CodeAnalysis.Mixins.Scripting;

// A function of the host: its positional arguments and the named `at:` argument.
internal delegate object? ScriptFunction(IReadOnlyList<object?> arguments, object? at);
