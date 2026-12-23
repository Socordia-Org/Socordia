using Flo;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.AST.TypeNames;
using Socordia.CodeAnalysis.Macros;

namespace SocordiaC.Stages;

// A primary constructor is written like C#'s: `class Point(x: i32, y: i32) { ... }`. The parameters become the members
// the language otherwise spells out by hand - a read-only property per parameter and a `.ctor` that stores the
// arguments in it; `mut` makes the property writable.
//
// Runs after the mixin expansion, so the fields a mixin brought are known when a parameter names one, and before the
// macro expansion, so the generated members go through it like written ones.
public sealed class PrimaryConstructorStage : IHandler<Driver, Driver>
{
    public async Task<Driver> HandleAsync(Driver context, Func<Driver, Task<Driver>> next)
    {
        foreach (var tree in context.Trees)
        {
            // A struct derives from ClassDeclaration, so both are covered here.
            foreach (var type in tree.Declarations.Children.OfType<ClassDeclaration>().ToList())
            {
                if (type.PrimaryParameters.Count == 0)
                {
                    continue;
                }

                var members = new List<AstNode>();
                var stores = new List<AstNode>();

                foreach (var parameter in type.PrimaryParameters)
                {
                    var field = FieldOf(type, parameter.Name);

                    if (field is not null)
                    {
                        // A parameter that names a field would store into itself: inside the generated constructor the
                        // parameter hides the field, so a direct store would overwrite the argument. Say so instead of
                        // emitting such a store.
                        type.AddError($"Primary constructor parameter '{parameter.Name}' clashes with a field of '{type.Name}'");
                        continue;
                    }

                    // The value lives in the backing field of the generated property, the way an auto-property stores it.
                    stores.Add(new BinaryOperatorExpression("=", new Identifier(BackingFieldName(parameter.Name)),
                        new Identifier(parameter.Name)));

                    members.Add(Property(parameter));
                }

                if (GeneratedPrimaryConstructor(tree, type) is { Body: { } body } constructor)
                {
                    for (var index = 0; index < stores.Count; index++)
                        body.Children.Insert(index, stores[index]);

                    if (members.Count > 0)
                        tree.Declarations.Children.Add(new ImplementationDeclaration(new SimpleTypeName(type.Name), members));

                    continue;
                }

                members.Insert(0, Constructor(type, stores));
                tree.Declarations.Children.Add(new ImplementationDeclaration(new SimpleTypeName(type.Name), members));
            }
        }

        return await next.Invoke(context);
    }

    private static ConstructorDefinition? GeneratedPrimaryConstructor(CompilationUnit tree, ClassDeclaration type) =>
        type.Children.OfType<ConstructorDefinition>()
            .Concat(tree.Declarations.Children.OfType<ImplementationDeclaration>()
                .Where(implementation => Targets(implementation, type))
                .SelectMany(implementation => implementation.Members.OfType<ConstructorDefinition>()))
            .FirstOrDefault(constructor => constructor.Span is null && Matches(constructor, type.PrimaryParameters));

    private static bool Targets(ImplementationDeclaration implementation, ClassDeclaration type)
    {
        var target = implementation.Target.ToString();
        return target == type.Name || target.EndsWith("." + type.Name, StringComparison.Ordinal);
    }

    private static bool Matches(ConstructorDefinition constructor, IReadOnlyList<ParameterDeclaration> primary)
    {
        var parameters = constructor.Signature.Parameters.ToList();

        if (parameters.Count != primary.Count)
            return false;

        for (var index = 0; index < primary.Count; index++)
        {
            var parameter = parameters[index];
            var expected = primary[index];

            if (parameter.Name != expected.Name || parameter.Type.ToString() != expected.Type.ToString()
                || parameter.IsMutable != expected.IsMutable)
            {
                return false;
            }
        }

        return true;
    }

    // The name of a field the type declares itself, so a parameter that would hide it is reported instead of
    // silently writing the argument.
    private static string? FieldOf(ClassDeclaration type, string name) =>
        type.Children.OfType<VariableStatement>()
            .FirstOrDefault(field => field.Name == name && !field.HasModifier(Socordia.CodeAnalysis.AST.Modifier.Static))
            ?.Name;

    // The name the runtime gives the field of an auto-property, so the generated property and a written one cannot
    // clash. A setter reuses the same field.
    private static string BackingFieldName(string propertyName) => "<" + propertyName + ">k__BackingField";

    private static ConstructorDefinition Constructor(ClassDeclaration type, List<AstNode> stores) =>
        new(new Signature(new Identifier(type.Name), new SimpleTypeName("none"), [.. type.PrimaryParameters], []),
            false, new Block(stores));

    // `prop Name: <type>` with a getter and, for a `mut` parameter, a setter. Both accessors are bodyless, so the
    // compiler creates the backing field and the bodies that read and write it.
    private static PropertyDeclaration Property(ParameterDeclaration parameter)
    {
        var getter = new FunctionDefinition(
            new Signature(new Identifier(parameter.Name), AstCloner.Clone(parameter.Type), [], []), false, null);

        var setter = parameter.IsMutable
            ? new FunctionDefinition(
                new Signature(new Identifier(parameter.Name), AstCloner.Clone(parameter.Type), [], []), false, null)
            : null;

        return new PropertyDeclaration(parameter.Name, getter, setter);
    }
}
