using Cilica.AsmIO;
using Cilica.IR;

namespace SocordiaC.Compilation;

// A node of an expression tree being built: the run-time value that holds the Expression, and the static type of the
// value the node stands for, which picks overloads and conversions.
public sealed record TreeNode(Value Tree, TypeDesc Type);
