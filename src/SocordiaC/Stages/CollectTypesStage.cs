using Cilica.AsmIO;
using Cilica.CodeGen.Cil;
using Cilica.IR;
using Cilica.IR.Utils;
using Flo;
using MrKWatkins.Ast.Listening;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.Compilation;
using Socordia.Semantics.Binding;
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
            .With(new CollectDelegatesListener())
            .With(new CollectEnumListener())
            .With(new CollectBitFieldListener())
            .With(new CollectNominalTypeListener())
            .With(new CollectUnitsListener())
            .With(new CollectUnionsListener())
            .With(new CollectInterfacesListener())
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

        // Base types and interfaces are attached before constraints and fields are resolved, so a constraint check can
        // see that a type argument implements an interface or derives from a class of this compilation.
        ImplementInterfacesStage.Prepare(context);

        // The `where` clauses are resolved once every type exists, because a constraint may name a type declared
        // further down and may use the type parameters of the same declaration.
        var constrained = new HashSet<TypeDef>();
        foreach (var (declaration, type) in Mappings.Types)
        {
            if (type.GenericParams.Length > 0 && constrained.Add(type))
            {
                Utils.ApplyGenericConstraints(declaration, type);
            }
        }

        // The fields are created once every type of the compilation exists, so a field may name a type that is declared
        // further down in the file. Two declarations can point at one type, which is filled once.
        var filled = new HashSet<TypeDef>();
        foreach (var (declaration, type) in Mappings.Types)
        {
            if (declaration is not InterfaceDeclaration
                && declaration is ClassDeclaration or StructDeclaration && filled.Add(type))
            {
                Utils.CreateInstanceFields(type, declaration);
            }
        }

        var secondPhasePipeline = CompositeListener<Driver, AstNode>.Build()
            .With(new CollectFunctionsListener())
            .With(new CollectGlobalVariablesListener())
            .With(new CollectConversionMethodsListener())
            .With(new CollectImplementationsListener())
            .With(new CollectClassMembersListener())
            .With(new CollectStructMembersListener())
            .ToListener();

        // A macro's quoted body is a template, not code of this module: its `let` is no global variable.
        foreach (var tree in context.Trees)
        {
            foreach (var decl in tree.Declarations.Children.Where(d => d is not MacroDeclaration))
            {
                secondPhasePipeline.Listen(context, decl);
            }
        }

        EmitModuleInitializer(context);

        // Every type needs a constructor to be constructible. A type that declares none gets the generated one:
        // one parameter per field, stored in order, so `Type::new(fields...)` builds the instance.
        //
        // A struct always gets a parameterless constructor as well, so `Type::new()` builds the instance with zeroed
        // fields even when the type declares a constructor of its own.
        //
        // Only a constructor that is written in the source keeps the field constructor away. One that a mixin generates
        // is no reason to drop it - `includes Copy` adds a copy constructor, and the type still has to be constructible
        // from its fields.
        var written = WrittenConstructorTargets(context);

        var handled = new HashSet<TypeDef>();
        foreach (var (declaration, type) in Mappings.Types.OrderBy(pair => InheritanceDepth(pair.Value)).ToList())
        {
            // Several declarations can point at one type, and a type is handled once.
            if (!handled.Add(type) || type.IsInterface)
            {
                continue;
            }

            if (!written.Contains(TypeNameSyntax.StripArity(type.Name)))
            {
                // A field the compiler created for an auto property does not make the type constructible with values.
                if (CommonIR.NeedsFieldsConstructor(type))
                {
                    CommonIR.GenerateCtor(type);
                }
            }

            // A class or struct gets a parameterless constructor unless it declares a constructor that takes parameters
            // other than its own type. A constructor that takes the type itself, like a copy constructor, does not block
            // it, so `Type::new()` still works next to it.
            // A class with field initializers already got its parameterless constructor from InstanceFieldInitializerStage,
            // as a syntax constructor that carries the initializers. Adding another one here would duplicate it.
            if (declaration is StructDeclaration or ClassDeclaration
                && !BlocksImplicitConstructor(type, context)
                && !type.Methods.Any(method => method.IsConstructor && method.Params.Length == 1))
            {
                CommonIR.GenerateEmptyCtor(type);
            }
        }

        // The attributes are written once the constructors exist, because an attribute calls one of them.
        foreach (var emit in Utils.DeferredAttributes)
        {
            emit();
        }

        Utils.DeferredAttributes.Clear();

        return await next.Invoke(context);
    }

    // The base types have to be constructed before a derived type asks for their constructor.
    private static int InheritanceDepth(TypeDef type)
    {
        var depth = 0;
        var visited = new HashSet<TypeDesc>(ReferenceEqualityComparer.Instance);

        for (TypeDesc? current = type.BaseType; current is TypeDefOrSpec declared && visited.Add(declared);
             current = declared.BaseType)
        {
            depth++;
        }

        return depth;
    }

    // True when the type declares a constructor that takes parameters other than the type itself, which replaces the
    // implicit parameterless one. A constructor that takes only its own type, like a copy constructor, does not.
    private static bool BlocksImplicitConstructor(TypeDef type, Driver context)
    {
        var name = TypeNameSyntax.StripArity(type.Name);

        foreach (var tree in context.Trees)
        {
            foreach (var constructor in AstTraversal.Descendants(tree.Declarations).OfType<ConstructorDefinition>())
            {
                if (constructor.Span is null)
                    continue;

                var target = constructor.Parent switch
                {
                    ClassDeclaration declared => declared.Name,
                    ImplementationDeclaration implementation => implementation.Target.ToString(),
                    _ => null
                };

                if (target is not { Length: > 0 } || TypeNameSyntax.LastSegment(target) != name)
                    continue;

                var parameters = constructor.Signature.Parameters.ToList();
                var takesOnlyItsOwnType = parameters.Count == 1 && parameters[0].Type.ToString() == name;

                if (!takesOnlyItsOwnType)
                    return true;
            }
        }

        return false;
    }

    // The names of the types whose constructor is written in the source. A constructor a mixin generated carries no
    // position of its own, so it is not counted.
    private static HashSet<string> WrittenConstructorTargets(Driver context)
    {
        var targets = new HashSet<string>(StringComparer.Ordinal);

        foreach (var tree in context.Trees)
        {
            foreach (var node in tree.Declarations.Children)
            {
                foreach (var constructor in AstTraversal.Descendants(node).OfType<ConstructorDefinition>())
                {
                    if (constructor.Span is null)
                        continue;

                    var target = constructor.Parent switch
                    {
                        ClassDeclaration type => type.Name,
                        ImplementationDeclaration implementation => implementation.Target.ToString(),
                        _ => null
                    };

                    if (target is { Length: > 0 })
                        targets.Add(TypeNameSyntax.LastSegment(target));
                }
            }
        }

        return targets;
    }

    // Calls the functions carrying `@ModuleInitializer` from the type initializer of `<Module>`, in the order they
    // are declared. The module initializer is the CLI's own construct: the runtime runs `<Module>..cctor` at or before
    // the first access to any static field or method of the module, and no other code of the module runs before it.
    private static void EmitModuleInitializer(Driver context)
    {
        if (context.ModuleInitializers.Count == 0)
        {
            return;
        }

        var module = context.Compilation.Module;

        // Every module has a `<Module>` type without a namespace; it is the one that carries the initializer, and the
        // writer requires it. Creating a second one would leave the assembly with two types of that name.
        var moduleType = module.FindType(null, "<Module>", false, false)
                         ?? throw new InvalidOperationException("The module has no `<Module>` type.");

        var cctor = moduleType.CreateMethod(".cctor", new TypeSig(PrimType.Void), [],
            System.Reflection.MethodAttributes.Private | System.Reflection.MethodAttributes.Static
            | System.Reflection.MethodAttributes.SpecialName
            | System.Reflection.MethodAttributes.RTSpecialName);
        cctor.AddCompilerGeneratedAttribute(context.Compilation);
        cctor.Body = new MethodBody(cctor);

        var builder = new IRBuilder(cctor.Body.CreateBlock());
        foreach (var initializer in context.ModuleInitializers)
        {
            builder.CreateCall(initializer, []);
        }

        builder.Emit(new ReturnInst());
        cctor.ILBody = ILGenerator.GenerateCode(cctor.Body);
    }
}
