using Cilica.IR;

namespace SocordiaC.Compilation;

public record LoopBranches(BasicBlock Start, BasicBlock After)
{
}