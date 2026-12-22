namespace Socordia.Semantics.Symbols;

// The outcome of a binding query. A query over incomplete code still returns partial information: an error never
// throws and only marks the result as incomplete or failed.
public enum BindingResult
{
    Success,
    Incomplete,
    Error
}
