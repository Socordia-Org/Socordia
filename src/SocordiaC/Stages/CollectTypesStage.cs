using Cilica.AsmIO;
using Cilica.CodeGen.Cil;
using Cilica.IR;
using Cilica.IR.Utils;
using Flo;
using MrKWatkins.Ast.Listening;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.Compilation;
using SocordiaC.Compilation;
using SocordiaC.Compilation.Listeners;

namespace SocordiaC.Stages;

public class CollectTypesStage : IHandler<Driver, Driver>
{
    public async Task<Driver> HandleAsync(Driver context, Func<Driver, Task<Driver>> next)
    {
        var prePhase = CompositeListener<Driver, AstNode>.Build()
            .With(new TypeAliasListener())
            .With(new UnitGroupAliasListener())
            .ToListener();

        var firstPhasePipeline = CompositeListener<Driver, AstNode>.Build()
            .With(new CollectClassesListener())
            .With(new CollectStructsListener())
            .With(new CollectEnumListener())
            .With(new CollectUnitsListener())
            .With(new CollectUnionsListener())
            .With(new CollectInterfacesListener())
            .With(new CollectDUsListener())
            .ToListener();

        foreach (var tree in context.Trees)
        {
            foreach (var decl in tree.Declarations.Children)
            {
                prePhase.Listen(context, decl);
            }
        }

        // Composite units (km/h) have no declaration of their own, so each one gets a generated UnitDeclaration.
        // One generated declaration per name, attached beside its first use so it resolves in the same namespace.
        var roots = context.Trees.Select(t => (AstNode)t.Declarations).ToList();
        foreach (var (parent, unit) in CompositeUnitCollector.Collect(roots))
        {
            parent.Children.Add(unit);
        }

        foreach (var tree in context.Trees)
        {
            foreach (var decl in tree.Declarations.Children)
            {
                firstPhasePipeline.Listen(context, decl);
            }
        }

        // The fields are created once every type of the compilation exists, so a field may name a type that is declared
        // further down in the file. Two declarations can point at one type, which is filled once.
        var filled = new HashSet<TypeDef>();
        foreach (var (declaration, type) in Mappings.Types)
        {
            if (declaration is ClassDeclaration or StructDeclaration && filled.Add(type))
            {
                Utils.CreateInstanceFields(type, declaration);
            }
        }

        var secondPhasePipeline = CompositeListener<Driver, AstNode>.Build()
            .With(new CollectFunctionsListener())
            .With(new CollectGlobalVariablesListener())
            .With(new CollectConversionMethodsListener())
            .With(new CollectImplementationsListener())
            .ToListener();

        // A macro's quoted body is a template, not code of this module: its `let` is no global variable.
        foreach (var tree in context.Trees)
        {
            foreach (var decl in tree.Declarations.Children.Where(d => d is not MacroDeclaration))
            {
                secondPhasePipeline.Listen(context, decl);
            }
        }

        EmitGlobalInitializers(context);

        // Every type needs a constructor to be constructible. A type that declares none gets the generated one:
        // one parameter per field, stored in order, so `Type::new(fields...)` builds the instance.
        //
        // A struct always gets a parameterless constructor as well, so `Type::new()` builds the instance with zeroed
        // fields even when the type declares a constructor of its own.
        var handled = new HashSet<TypeDef>();
        foreach (var (declaration, type) in Mappings.Types)
        {
            // Several declarations can point at one type, and a type is handled once.
            if (!handled.Add(type))
            {
                continue;
            }

            if (!type.Methods.Any(method => method.IsConstructor))
            {
                // A field the compiler created for an auto property does not make the type constructible with values.
                if (type.Fields.Any(field => !field.IsStatic && !CommonIR.IsGeneratedBackingField(field.Name)))
                {
                    CommonIR.GenerateCtor(type);
                }
                else
                {
                    CommonIR.GenerateEmptyCtor(type);
                }
            }

            // A parameterless constructor declares only the receiver, so it is the one with a single parameter here.
            if (declaration is StructDeclaration && !type.Methods.Any(method => method.IsConstructor && method.Params.Length == 1))
            {
                CommonIR.GenerateEmptyCtor(type);
            }
        }

        return await next.Invoke(context);
    }

    // Stores each literal global's value in a static constructor of its owning Globals type.
    private static void EmitGlobalInitializers(Driver context)
    {
        foreach (var group in context.GlobalInitializers.GroupBy(i => i.Field.DeclaringType))
        {
            var cctor = group.Key.CreateMethod(".cctor", new TypeSig(PrimType.Void), [],
                System.Reflection.MethodAttributes.Static | System.Reflection.MethodAttributes.SpecialName
                | System.Reflection.MethodAttributes.RTSpecialName);
            cctor.AddCompilerGeneratedAttribute(context.Compilation);
            cctor.Body = new MethodBody(cctor);

            var builder = new IRBuilder(cctor.Body.CreateBlock());
            foreach (var (field, value) in group)
            {
                // Static fields take no instance operand.
                builder.CreateFieldStore(field, null!, value);
            }

            builder.Emit(new ReturnInst());
            cctor.ILBody = ILGenerator.GenerateCode(cctor.Body);
        }
    }
}