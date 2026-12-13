namespace Socordia.CodeAnalysis.Parsing.Precedences;

// A unary operator binds tighter than every binary one, so `-a * b` is `(-a) * b`. The numbers continue above
// BinaryOpPrecedences.
public enum UnaryOpPrecedences
{
    Literals = 15, // u ui ub us ul b s l

    LogicalNot = 16, // !bool
    Negate = LogicalNot, // -int

    Ampersand = 17,
    Hat = Ampersand,

    Dollar = 18
}