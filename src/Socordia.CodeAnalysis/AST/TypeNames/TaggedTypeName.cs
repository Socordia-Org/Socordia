namespace Socordia.CodeAnalysis.AST.TypeNames;

// One or more tags before a base type, such as `positive even i32`. The order of the tags is not part of the type.
public class TaggedTypeName : TypeName
{
    public TaggedTypeName(List<SimpleTypeName> tags, TypeName baseType)
    {
        Properties.Set(nameof(Tags), tags);
        foreach (var tag in tags)
        {
            Children.Add(tag);
        }

        Children.Add(baseType);
    }

    public List<SimpleTypeName> Tags => Properties.GetOrThrow<List<SimpleTypeName>>(nameof(Tags));

    public TypeName BaseType => Children.OfType<TypeName>().Last();

    public override string ToString() => string.Join(" ", Tags.Select(tag => tag.ToString()).Append(BaseType.ToString()));
}
