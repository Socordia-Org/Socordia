using Cilica.AsmIO;
using Cilica.IR;
using Cilica.IR.Utils;
using SocordiaC.Compilation.Listeners.Body;

namespace SocordiaC.Compilation.Iterators;

// The state of an iterator body while it is compiled into the MoveNext method of its state machine.
public sealed class IteratorContext
{
    public required FieldDesc StateField { get; init; }
    public required FieldDesc CurrentField { get; init; }
    public required Value MoveNextThis { get; init; }
    public required TypeDesc ElementType { get; init; }

    // One block for each yield, entered by the dispatcher when MoveNext resumes at that yield.
    public List<BasicBlock> ResumeBlocks { get; } = [];

    // Suspends the iterator after it has produced the value.
    public void EmitYieldReturn(BodyCompilation context, Value value)
    {
        var builder = context.Builder;
        var resume = builder.Method.CreateBlock();
        var state = ResumeBlocks.Count + 1;
        ResumeBlocks.Add(resume);
        resume.SetName($"yield{state}");

        builder.CreateFieldStore(CurrentField, MoveNextThis, value);
        builder.CreateFieldStore(StateField, MoveNextThis, ConstInt.CreateI(state));
        builder.Emit(new ReturnInst(ConstInt.CreateI(1)));
        builder.SetPosition(resume);
    }

    // Ends the sequence for good. Any later MoveNext call returns false from the initial state.
    public void EmitYieldBreak(BodyCompilation context)
    {
        var builder = context.Builder;
        builder.CreateFieldStore(StateField, MoveNextThis, ConstInt.CreateI(-1));
        builder.Emit(new ReturnInst(ConstInt.CreateI(0)));
    }
}
