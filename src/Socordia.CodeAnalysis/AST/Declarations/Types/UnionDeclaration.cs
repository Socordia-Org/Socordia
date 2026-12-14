using Socordia.CodeAnalysis.AST.TypeNames;

namespace Socordia.CodeAnalysis.AST.Declarations;

public class UnionDeclaration : Declaration
{
    public UnionDeclaration(string name, List<TypeName> caseTypes)
    {
        Properties.Set(nameof(Name), name);
        Children.Add(caseTypes);
    }

    public string Name => Properties.GetOrThrow<string>(nameof(Name));

    // The existing types whose values the union holds: `union Content(string, object)`.
    public IEnumerable<TypeName> CaseTypes => Children.OfType<TypeName>();
}