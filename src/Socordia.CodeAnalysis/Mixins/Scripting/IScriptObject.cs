namespace Socordia.CodeAnalysis.Mixins.Scripting;

// A compile-time value with named properties, such as a member of a type.
internal interface IScriptObject
{
    bool TryGet(string property, out object? value);
}
