namespace Socordia.CodeAnalysis.Parsing.Precedences;

// A higher number binds tighter: an operator joins the expression only when its precedence is above the one the
// surrounding expression is parsed with. The order follows C#, from the loosest operator to the tightest.
public enum BinaryOpPrecedences
{
    Equals = 1,
    OperationShortcuts = Equals, // += -= *= /=
    SwapOperator = Equals, // <->

    // `c ? a : b` is looser than every binary operator, as in C#. It is read by the expression parser, not by the binary
    // table, so it has no entry in the operator attributes.
    Ternary = Equals,

    PipeOperator = 2, // |>

    Or = 3, // || or

    And = 4, // && and

    Ampersand = 5, // & |

    EqualsEquals = 6, // == !=

    Comparisons = 7, // < <= > >=
    Casting = 8, // as
    Range = 9, // ..
    // `<<` and `>>` bind tighter than a comparison and looser than `+ -`, as in C#. The lexer reads them as two `<` or
    // `>` tokens, because a type such as `List<List<i32>>` closes with two single `>`; the expression parser joins
    // two that touch. They have no entry in the operator attributes.
    Shift = 10, // << >>
    DashedOps = 11, // + -
    DottedOps = 12, // * /
    Percent = DottedOps, // %
    Hat = 13, // ** ^

    // `.` binds tighter than every unary operator, as in C#: `!a.b` is `!(a.b)`, not `(!a).b`. Its value is above
    // UnaryOpPrecedences so a unary operand includes the whole member-access chain.
    Dot = 20, // .

    // `::` binds like `.` and is left-associative, so both chains read the way they are written:
    // `System.IO.BinaryWriter::new(...)` is `((System.IO).BinaryWriter)::new(...)`, a qualified type and its static
    // member, and `Type::new(...).Member()` is `(Type::new(...)).Member()`, a member of the new instance.
    FunctionCalls = Dot // ::
}