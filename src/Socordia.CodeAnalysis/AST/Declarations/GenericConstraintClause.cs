using Socordia.CodeAnalysis.AST.TypeNames;

namespace Socordia.CodeAnalysis.AST.Declarations;

public sealed class GenericConstraintClause
{
    public GenericConstraintClause(string parameter)
    {
        Parameter = parameter;
    }

    public string Parameter { get; }

    public List<GenericConstraint> Constraints { get; } = [];
}
