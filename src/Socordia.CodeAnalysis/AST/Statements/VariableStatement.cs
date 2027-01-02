using Socordia.CodeAnalysis.AST.TypeNames;

namespace Socordia.CodeAnalysis.AST.Statements;

public class VariableStatement : Declaration
{
    public VariableStatement(string name, AstNode? type, AstNode initializer, bool isMutable, bool isUsingDeclaration = false)
    {
        Children.Add(type);
        Children.Add(initializer);
        Properties.Set(nameof(Name), name);
        Properties.Set(nameof(IsMutable), isMutable);
        Properties.Set(nameof(IsUsingDeclaration), isUsingDeclaration);
    }

    public string Name
    {
        get => Properties.GetOrThrow<string>(nameof(Name));
        set => Properties.Set(nameof(Name), value);
    }
    public bool IsMutable => Properties.GetOrDefault<bool>(nameof(IsMutable));
    public bool IsUsingDeclaration => Properties.GetOrDefault<bool>(nameof(IsUsingDeclaration));
    public void MarkAsUsingDeclaration() => Properties.Set(nameof(IsUsingDeclaration), true);

    public TypeName? Type => (TypeName)Children.First;
    public AstNode Initializer => Children.Last;
}