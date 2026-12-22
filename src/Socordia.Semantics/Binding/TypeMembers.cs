using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;

namespace Socordia.Semantics.Binding;

// The functions, properties and events of a type: the ones it declares plus the ones an implement block adds to it.
internal static class TypeMembers
{
    public static IEnumerable<ImplementationDeclaration> ImplementationsOf(IReadOnlyList<CompilationUnit> units, string typeName)
    {
        var simple = AstShapes.SimpleTypeNameOf(typeName);
        return units
            .SelectMany(unit => unit.Declarations.Children.OfType<ImplementationDeclaration>())
            .Where(implementation => TypeNameSyntax.LastSegment(implementation.Target.ToString()) == simple);
    }

    public static IEnumerable<FunctionDefinition> FunctionsOf(Declaration type, IReadOnlyList<CompilationUnit> units, string typeName)
    {
        var declared = type.Children.OfType<FunctionDefinition>();
        var implemented = ImplementationsOf(units, typeName)
            .SelectMany(implementation => implementation.Members.OfType<FunctionDefinition>());

        return declared.Concat(implemented);
    }

    public static IEnumerable<PropertyDeclaration> PropertiesOf(Declaration type, IReadOnlyList<CompilationUnit> units, string typeName)
    {
        var declared = type.Children.OfType<PropertyDeclaration>();
        var implemented = ImplementationsOf(units, typeName)
            .SelectMany(implementation => implementation.Members.OfType<PropertyDeclaration>());

        return declared.Concat(implemented);
    }

    public static IEnumerable<EventDeclaration> EventsOf(Declaration type, IReadOnlyList<CompilationUnit> units, string typeName)
    {
        var declared = type.Children.OfType<EventDeclaration>();
        var implemented = ImplementationsOf(units, typeName)
            .SelectMany(implementation => implementation.Members.OfType<EventDeclaration>());

        return declared.Concat(implemented);
    }
}
