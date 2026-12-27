using Flo;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Statements;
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
                var initializers = type.Children.OfType<VariableStatement>()
                    .Where(field => !field.HasModifier(Socordia.CodeAnalysis.AST.Modifier.Static)
                                    && field.Initializer is not null and not EmptyNode)
                    .ToList();

                if (initializers.Count == 0)
                {
                    continue;
                }

                var constructors = type.Children.OfType<ConstructorDefinition>()
                    .Concat(tree.Declarations.Children.OfType<ImplementationDeclaration>()
                        .Where(implementation => Targets(implementation, type))
                        .SelectMany(implementation => implementation.Members.OfType<ConstructorDefinition>()))
                    .ToList();

                foreach (var constructor in constructors)
                {
                    if (constructor.Body is not { } body)
                    {
                        continue;
                    }

                    for (var index = 0; index < initializers.Count; index++)
                    {
                        var field = initializers[index];
                        var store = new BinaryOperatorExpression("=", new Identifier(field.Name),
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
