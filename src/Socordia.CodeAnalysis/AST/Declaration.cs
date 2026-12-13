namespace Socordia.CodeAnalysis.AST;

public class Declaration : AstNode
{
    public List<Annotation> Annotations => Properties.GetOrAdd<List<Annotation>>(nameof(Annotations), _ => []);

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

    public AstNode WithAnnotations(List<Annotation> annotations)
    {
        Annotations.AddRange(annotations);
        return this;
    }
}