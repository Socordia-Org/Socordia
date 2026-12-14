using Cilica.AsmIO;
using Flo;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.Core.CompilerService;
using SocordiaC.Compilation;
using System.Reflection;

namespace SocordiaC.Stages;

// Gives every mixin declaration a type of its own, before the expansion removes the declaration from the tree.
//
// The type is a marker and carries no members: what a mixin contributes is expanded into each type that includes it.
// Its purpose is to survive into the assembly, so tools and other compilations find the mixin without its source -
// `MixinAttribute` on the type says that it is one and which kinds of type it fits.
public sealed class CollectMixinTypesStage : IHandler<Driver, Driver>
{
    public async Task<Driver> HandleAsync(Driver context, Func<Driver, Task<Driver>> next)
    {
        foreach (var tree in context.Trees)
        {
            foreach (var mixin in tree.Declarations.Children.OfType<MixinDeclaration>())
            {
                Emit(context, mixin);
            }
        }

        return await next.Invoke(context);
    }

    private static void Emit(Driver context, MixinDeclaration mixin)
    {
        var ns = context.GetNamespaceOf(mixin);

        // A static class, so nothing tries to construct it and no constructor is generated for it later: the stage that
        // adds constructors only walks the types a declaration maps to.
        var type = context.Compilation.Module.CreateType(ns, mixin.Name,
            TypeAttributes.Public | TypeAttributes.Abstract | TypeAttributes.Sealed);

        type.GetCustomAttribs(false).Add(context.KnownAttributes.GetAttribute<MixinAttribute>(KindsOf(mixin)));

        Utils.EmitAnnotations(mixin, type);
    }

    // `for` names the kinds as keywords; without it a mixin fits every kind.
    private static MixinKinds KindsOf(MixinDeclaration mixin)
    {
        if (mixin.TargetKinds.Count == 0)
            return MixinKinds.Any;

        var kinds = MixinKinds.None;
        foreach (var kind in mixin.TargetKinds)
        {
            kinds |= MixinKindNames.Parse(kind);
        }

        return kinds == MixinKinds.None ? MixinKinds.Any : kinds;
    }
}
