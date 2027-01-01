namespace Socordia.CodeAnalysis.AST;

public class Declaration : AstNode
{
    // A mixin or macro that did not parse is not expanded.
    public bool HasParseErrors { get; set; }

    public List<Attribute> Attributes => Properties.GetOrAdd<List<Attribute>>(nameof(Attributes), _ => []);

    public DocComment? DocComment {
        get => Properties.GetOrThrow<DocComment>(nameof(DocComment));
        set => Properties.Set(nameof(DocComment), value);
    }

    // Declarations that the parser reads outside a declaration position, such as locals, never get the property
    // set, so reading DocComment would throw for them. Tools that show any declaration use this instead.
    public DocComment? DocCommentOrDefault => Properties.GetOrDefault<DocComment>(nameof(DocComment));

    public List<Modifier> Modifiers {
        get => Properties.GetOrThrow<List<Modifier>>(nameof(Modifiers));
        set => Properties.Set(nameof(Modifiers), value);
    }

    // Declarations that tools build outside the parser have no modifiers yet, so this does not throw for them.
    public bool HasModifier(Modifier modifier) =>
        Properties.GetOrDefault<List<Modifier>>(nameof(Modifiers)) is { } modifiers && modifiers.Contains(modifier);

    // The name a declaration keeps as a property, or null when it stores none (a type name is a `TypeName` child, not a
    // string). Validation that looks at every declared name uses this instead of naming each declaration kind.
    public string? PropertyName => Properties.GetOrDefault<string>("Name");

    public AstNode WithAttributes(List<Attribute> attributes)
    {
        Attributes.AddRange(attributes);
        return this;
    }
}