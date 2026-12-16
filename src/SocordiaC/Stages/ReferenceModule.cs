using Cilica.AsmIO;

namespace SocordiaC.Stages;

// Strips a module to its public API for a reference assembly: non-public members are removed, and the body of every
// remaining method is replaced with one that throws, so the reference carries no implementation.
public static class ReferenceModule
{
    public static void Write(Driver context, string path)
    {
        var module = context.Compilation.Module;

        foreach (var type in module.TypeDefs)
        {
            RemoveNonPublicMembers(type);
            foreach (var method in type.Methods)
            {
                method.ILBody = ThrowingBody();
            }
        }

        module.Save(path, false);
    }

    // The body of a reference method: `ldnull` then `throw`. It is valid IL that never returns, so the reference loads,
    // and calling it fails instead of running the implementation it no longer contains.
    private static ILMethodBody ThrowingBody() => new()
    {
        Instructions = new ArraySegment<ILInstruction>(
        [
            new ILInstruction(ILCode.Ldnull, null) { Offset = 0 },
            new ILInstruction(ILCode.Throw, null) { Offset = 1 }
        ])
    };

    // The members a caller outside the assembly cannot reach are not part of its API, so the reference leaves them out.
    private static void RemoveNonPublicMembers(TypeDef type)
    {
        foreach (var method in type.Methods.Where(method => !method.IsPublic).ToList())
        {
            type.Methods.Remove(method);
        }
    }
}
