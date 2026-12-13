using Cilica.IR;

namespace SocordiaC.Compilation;

// Where break and continue go for one open loop. Label is null for an unlabeled loop.
public record LoopBranches(BasicBlock Start, BasicBlock After, string? Label = null)
{
}