namespace Socordia.Formatting;

// How a pipeline `value |> f() |> g()` is laid out: each step on a line of its own, or the whole chain on one line.
public enum PipeStyle
{
    Inline,
    Multiline
}
