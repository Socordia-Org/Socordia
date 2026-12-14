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

                tree.Declarations.Children.Add(MembersOf(type));
            }
        }

        return await next.Invoke(context);
    }

    // The block that adds the generated members to the type. Its target is the type's name, like a hand-written
    // `implement Point { ... }`, because that is where the compiler expects members that belong to a type.
    private static ImplementationDeclaration MembersOf(ClassDeclaration type)
    {
        var members = new List<AstNode>();
        var stores = new List<AstNode>();

        foreach (var parameter in type.PrimaryParameters)
        {
            var field = FieldOf(type, parameter.Name);

            if (field is not null)
            {
                // A parameter that names a field would store into itself: inside the constructor the parameter hides
                // the field, and the language has no `this.` to reach past it. Say so instead of emitting a store that
                // overwrites the argument.
                type.AddError($"Primary constructor parameter '{parameter.Name}' clashes with a field of '{type.Name}'");
                continue;
            }

            // The value lives in the backing field of the generated property, the way an auto-property stores it.
            stores.Add(new BinaryOperatorExpression("=", new Identifier(BackingFieldName(parameter.Name)),
                new Identifier(parameter.Name)));

            members.Add(Property(parameter));
        }

        members.Insert(0, Constructor(type, stores));

        return new ImplementationDeclaration(new SimpleTypeName(type.Name), members);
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
