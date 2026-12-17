namespace Socordia.Formatting;

// The kinds of block whose opening brace can be placed on a line of its own.
[Flags]
public enum BraceLines
{
    None = 0,
    Types = 1,
    Functions = 2,
    ControlBlocks = 4,
    All = Types | Functions | ControlBlocks
}
