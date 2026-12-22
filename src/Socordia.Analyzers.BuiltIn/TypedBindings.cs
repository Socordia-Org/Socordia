using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.AST.TypeNames;

namespace Socordia.LSP.Analysis;

// The shared lookups of the receiver rules: the type a parameter or `let` is declared with, and the class a type name
// names within the units. Shared so the member rules judge a receiver the same way.
public static class TypedBindings
{
    // The parameters and `let` bindings of the function that have a plain type name, by their name. A name bound twice is
    // left out, because its type could be either.
    public static Dictionary<string, string> Of(FunctionDefinition function)
    {
        var bindings = new Dictionary<string, string>(StringComparer.Ordinal);
        var duplicates = new HashSet<string>(StringComparer.Ordinal);

        void Add(string name, TypeName? type)
        {
            if (type is not SimpleTypeName simple || !bindings.TryAdd(name, simple.Name))
                duplicates.Add(name);
        }

        foreach (var parameter in function.Signature.Parameters)
            Add(parameter.Name, parameter.Type);

        foreach (var variable in AstTraversal.DescendantsAndSelfDistinct(function.Body!).OfType<VariableStatement>())
            Add(variable.Name, variable.Type);

        foreach (var name in duplicates)
            bindings.Remove(name);

        return bindings;
    }

    // The classes of the units by name, with a name declared by more than one class left out.
    public static Dictionary<string, ClassDeclaration> ClassesOf(IEnumerable<CompilationUnit> units) =>
        units
            .SelectMany(unit => unit.Declarations.Children.OfType<ClassDeclaration>())
            .GroupBy(type => type.Name, StringComparer.Ordinal)
            .Where(group => group.Count() == 1)
            .ToDictionary(group => group.Key, group => group.Single(), StringComparer.Ordinal);
}
