using Socordia.CodeAnalysis.AST.TypeNames;

namespace Socordia.CodeAnalysis.AST.Patterns;

public class PropertyPattern : Pattern
{
    public PropertyPattern(TypeName? type, IEnumerable<PropertySubpattern> properties)
    {
        base.Properties.Set(nameof(HasType), type is not null);
        if (type is not null)
        {
            Children.Add(type);
        }
        Children.Add(properties);
    }

    public bool HasType => base.Properties.GetOrDefault<bool>(nameof(HasType));
    public TypeName? Type => HasType ? (TypeName)Children.First : null;
    public IReadOnlyList<PropertySubpattern> Subpatterns => Children.OfType<PropertySubpattern>().ToList();
}
