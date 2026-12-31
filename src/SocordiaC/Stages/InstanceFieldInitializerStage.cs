using Flo;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.AST.TypeNames;
using Socordia.CodeAnalysis.Macros;

namespace SocordiaC.Stages;

// A field written with an initializer, `let mut Count: i32 = 5;`, starts with that value in every constructor. The
// initializer is written into the start of each constructor body, in declaration order, the way the primary
// constructor writes its parameters.
//
// Runs after the primary constructor, so the stores it generates are in the constructors this stage prepends to.
public sealed class InstanceFieldInitializerStage : IHandler<Driver, Driver>
{
    public async Task<Driver> HandleAsync(Driver context, Func<Driver, Task<Driver>> next)
    {
        foreach (var tree in context.Trees)
        {
            // A struct derives from ClassDeclaration, so both are covered here.
            foreach (var type in tree.Declarations.Children.OfType<ClassDeclaration>().ToList())
            {
                // An auto-property with a default value stores it in its backing field, so it takes the initializer
                // like a declared field.
                var initializers = type.Children.OfType<VariableStatement>()
                    .Where(field => !field.HasModifier(Socordia.CodeAnalysis.AST.Modifier.Static)
                                    && field.Initializer is not null and not EmptyNode)
                    .Select(field => (Name: field.Name, Initializer: field.Initializer))
                    .Concat(type.Children.OfType<PropertyDeclaration>()
                        .Where(property => property.Initializer is not null
                                           && !property.HasModifier(Socordia.CodeAnalysis.AST.Modifier.Static))
                        .Select(property => (Name: "<" + property.Name + ">k__BackingField",
                            Initializer: property.Initializer!)))
                    .ToList();

                if (initializers.Count == 0 && type.BaseArguments.Count == 0)
                {
                    continue;
                }

                var constructors = type.Children.OfType<ConstructorDefinition>()
                    .Concat(tree.Declarations.Children.OfType<ImplementationDeclaration>()
                        .Where(implementation => Targets(implementation, type))
                        .SelectMany(implementation => implementation.Members.OfType<ConstructorDefinition>()))
                    .ToList();

                // A class without a written constructor still gets the parameterless one the compiler adds, and its
                // fields must start with their declared values there too. The constructor is written with no parameters
                // and only the initializers as its body, the way the primary constructor synthesizes its own. The base
                // arguments of the class header go to it, so the base constructor receives them.
                if (type is not StructDeclaration
                    && constructors.All(constructor => constructor.Span is null && constructor.Signature.Parameters.Any()))
                {
                    var generated = new ConstructorDefinition(
                        new Signature(new Identifier(type.Name), new SimpleTypeName("none"), [], []), false, new Block([]))
                    {
                        BaseArguments = [.. type.BaseArguments]
                    };
                    type.Children.Add(generated);
                    constructors.Add(generated);
                }

                // A constructor written in the class takes the base arguments of the header too, unless it writes its own.
                if (type is not StructDeclaration && type.BaseArguments.Count > 0)
                {
                    foreach (var constructor in constructors.Where(constructor => constructor.BaseArguments.Count == 0))
                    {
                        constructor.BaseArguments = [.. type.BaseArguments];
                    }
                }

                foreach (var constructor in constructors)
                {
                    if (constructor.Body is not { } body)
                    {
                        continue;
                    }

                    for (var index = 0; index < initializers.Count; index++)
                    {
                        var field = initializers[index];
                        var store = new BinaryOperatorExpression("=",
                            new BinaryOperatorExpression(".", new SelfExpression(), new Identifier(field.Name)),
                            AstCloner.Clone(field.Initializer));

                        body.Children.Insert(index, store);
                    }
                }
            }
        }

        return await next.Invoke(context);
    }

    private static bool Targets(ImplementationDeclaration implementation, ClassDeclaration type)
    {
        var target = implementation.Target.ToString();
        return target == type.Name || target.EndsWith("." + type.Name, StringComparison.Ordinal);
    }
}
