namespace Socordia.CodeAnalysis.Parsing.Precedences;

// A unary operator binds tighter than every binary one, so `-a * b` is `(-a) * b`. The numbers continue above
// BinaryOpPrecedences.
public enum UnaryOpPrecedences
{
    Literals = 16, // u ui ub us ul b s l

    LogicalNot = 17, // !bool
    Negate = LogicalNot, // -int

    Ampersand = 18,
    Hat = Ampersand,

    Dollar = 19
}