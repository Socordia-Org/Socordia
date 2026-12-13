namespace Socordia.CodeAnalysis.Parsing.Precedences;

// A higher number binds tighter: an operator joins the expression only when its precedence is above the one the
// surrounding expression is parsed with. The order follows C#, from the loosest operator to the tightest.
public enum BinaryOpPrecedences
{
    Equals = 1,
    OperationShortcuts = Equals, // += -= *= /=
    SwapOperator = Equals, // <->

    PipeOperator = 2, // |>

    Or = 3, // || or

    And = 4, // && and

    Ampersand = 5, // & |

    EqualsEquals = 6, // == !=

    Comparisons = 7, // < <= > >=

    Casting = 8, // as

    Range = 9, // ..

    DashedOps = 10, // + -

    DottedOps = 11, // * /
    Percent = DottedOps, // %

    Hat = 12, // ** ^

    Dot = 13, // .

    // `::` binds tighter than `.`, so `Type::new(...).Member()` reads as `(Type::new(...)).Member()` and not as a member
    // of the call result the type would be joined with.
    FunctionCalls = 14 // ::
}