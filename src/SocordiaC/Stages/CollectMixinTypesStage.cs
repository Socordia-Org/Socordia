using Cilica.AsmIO;
using Flo;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.Core.CompilerService;
using SocordiaC.Compilation;
using SocordiaC.Compilation.Mixins;
using System.Reflection;

namespace SocordiaC.Stages;

// Gives every mixin declaration a type of its own, before the expansion removes the declaration from the tree.
//
// The type says that it is a mixin and which kinds of type it fits, and it carries the template of the mixin: what a
// mixin generates is expanded into each type that includes it, so the type itself stays empty. Its purpose is to
// survive into the assembly, so tools and other compilations find the mixin without its source.
public sealed class CollectMixinTypesStage : IHandler<Driver, Driver>
{
    public async Task<Driver> HandleAsync(Driver context, Func<Driver, Task<Driver>> next)
    {
        foreach (var tree in context.Trees)
        {
            var documentText = tree.Document.Text.ToString();

            foreach (var mixin in tree.Declarations.Children.OfType<MixinDeclaration>())
            {
                Emit(context, mixin, documentText);
            }
        }

        return await next.Invoke(context);
    }

    private static void Emit(Driver context, MixinDeclaration mixin, string documentText)
    {
        var existingErrors = mixin.Errors.Count();
        Utils.RejectVariance(mixin, mixin.TypeParameterVariances);

        // The expansion removes the declaration, so the new errors are recorded now instead of by PrintErrorsStage.
        foreach (var error in mixin.Errors.Skip(existingErrors))
            context.Messages.Add(Socordia.CodeAnalysis.Parsing.Message.Error(error.Text));

        var ns = context.GetNamespaceOf(mixin);

        // A static class, so nothing tries to construct it and no constructor is generated for it later: the stage that
        // adds constructors only walks the types a declaration maps to.
        var type = context.Compilation.Module.CreateType(ns, mixin.Name,
            TypeAttributes.Public | TypeAttributes.Abstract | TypeAttributes.Sealed);

        type.GetCustomAttribs(false).Add(context.KnownAttributes.GetAttribute<MixinAttribute>(
            MixinTemplateWriter.KindsOf(mixin)));

        Utils.EmitAttributes(context, mixin, type);

        MixinTemplateWriter.Emit(context, type, mixin, documentText);
    }
}