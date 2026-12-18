namespace SocordiaC.Compilation;

// The built-in tags of Socordia.Base, with their runtime and compile-time conditions.
public enum StandardTagKind
{
    NonZero,
    Positive,
    NonNegative,
    Negative,
    NonPositive,
    Even,
    Odd,
    Finite,
    NonEmpty,
    Empty,
    NotNull
}
