using Cilica.AsmIO;
using Cilica.CodeGen.Cil;
using Cilica.IR;
using Cilica.IR.Utils;
using Socordia.Compilation;
using Socordia.Core.Units;
using Socordia.Semantics.Binding;
using Socordia.Semantics.Library;
using System.Reflection;
using MethodBody = Cilica.IR.MethodBody;

namespace SocordiaC.Compilation;

internal static class ModuleInitializerEmitter
{
    public static void Emit(Driver context)
    {
        RegisterReferencedUnits(context);
        if (context.ModuleInitializers.Count == 0 && context.UnitParseSymbols.Count == 0)
            return;

        // Use the module's existing <Module> type. Defining a second one would produce an invalid assembly.
        var module = context.Compilation.Module;
        var moduleType = module.FindType(null, "<Module>", false, false)
                         ?? throw new InvalidOperationException("The module has no `<Module>` type.");

        var cctor = moduleType.CreateMethod(".cctor", new TypeSig(PrimType.Void), [],
            MethodAttributes.Private | MethodAttributes.Static | MethodAttributes.SpecialName | MethodAttributes.RTSpecialName);
        cctor.AddCompilerGeneratedAttribute(context.Compilation);
        cctor.Body = new MethodBody(cctor);

        var builder = new IRBuilder(cctor.Body.CreateBlock());
        if (context.UnitParseSymbols.Count > 0)
        {
            var fromHandle = module.Resolver.Import(typeof(Type)).FindMethod(nameof(Type.GetTypeFromHandle))!;
            var register = module.Resolver.Import(typeof(Measurement)).FindMethod(nameof(Measurement.Register))!;
            foreach (var symbol in context.UnitParseSymbols)
            {
                var handle = builder.Emit(new CilIntrinsic.LoadHandle(module.Resolver, symbol.DeclaringType));
                var unit = builder.Emit(new CallInst(fromHandle, [handle]));
                builder.CreateCall(register, [ConstString.Create((string)symbol.DefaultValue!), unit]);
            }
        }

        foreach (var initializer in context.ModuleInitializers)
            builder.CreateCall(initializer, []);

        builder.Emit(new ReturnInst());
        cctor.ILBody = ILGenerator.GenerateCode(cctor.Body);
    }

    // A string like "11 kg" makes no CLR reference to Kg. The library may not have run its initializer yet.
    // Use the published symbols without running arbitrary library initializers or embedding a list of built-in units.
    private static void RegisterReferencedUnits(Driver context)
    {
        if (context.Settings.References is not { } references || !references.Any())
            return;

        var methods = context.Compilation.Module.TypeDefs.SelectMany(type => type.Methods);
        if (!methods.Any(method => method.Body is { } body && body.Instructions().OfType<CallInst>().Any(call =>
                call.Method.Name == nameof(Measurement.Parse) && call.Method.DeclaringType.Name == nameof(Measurement)
                && call.Method.DeclaringType.Namespace == typeof(Measurement).Namespace)))
            return;

        var libraries = LibraryIndex.UnitTypes(references, includeImplicit: false)
            .Select(unit => unit.AssemblyPath).OfType<string>().Distinct();
        foreach (var library in libraries)
        {
            foreach (var type in context.ModuleResolver.Load(library).TypeDefs)
            {
                if (UnitTypes.IsUnitType(type)
                    && type.Fields.FirstOrDefault(field => field.Name == "ParseSymbol") is { DefaultValue: string } symbol)
                    context.UnitParseSymbols.Add(symbol);
            }
        }
    }
}
