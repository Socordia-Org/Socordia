using Cilica.IR;
using SocordiaC.Compilation.Scoping;

namespace SocordiaC.Compilation;

// Where break and continue go for one open loop. Label is null for an unlabeled loop.
public record LoopBranches(BasicBlock Start, BasicBlock After, string? Label = null)
{
    // The number of try statements that were open when the loop began. A break or continue from a deeper level has to
    // leave those regions, because a plain branch out of a protected region is not valid.
    public int TryDepth { get; set; }

    // The scope the loop was opened in. Scopes opened inside the loop are cleaned before break or continue jumps.
    public Scope? Scope { get; set; }
}