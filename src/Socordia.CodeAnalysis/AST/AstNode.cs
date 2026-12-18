using MrKWatkins.Ast;

namespace Socordia.CodeAnalysis.AST;

public class AstNode : PropertyNode<AstNode>
{
    public object? Tag { get; set; }

    // The node of a mixin this node was generated from, or null for code written in the document. Kept apart from Tag,
    // because Tag of a document root holds its scope.
    public AstNode? Origin { get; set; }

    // Character offsets of the node's first and last token in its document, or null for synthesized nodes.
    public (int Start, int End)? Span { get; set; }

    // The text the node was written as, set for the arguments of a call so a caller-info annotation can read it.
    public string? SourceText { get; set; }

    // Writes a property by its key, for code that builds a node from a description instead of a constructor, such as
    // the template graph of a mixin. A property keeps the type it was written with and is read back with that type, so
    // the value is stored with the type the property declares, not the runtime type of the value: a literal stores its
    // value as `object` and a null default as the node type.
    public void SetProperty(string key, object? value)
    {
        var declared = GetType().GetProperty(key,
            System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance)?.PropertyType;

        var type = declared is not null && (value is null || declared.IsInstanceOfType(value))
            ? declared
            : value?.GetType() ?? typeof(object);

        SetMethod.MakeGenericMethod(type).Invoke(Properties, [key, value]);
    }

    private static readonly System.Reflection.MethodInfo SetMethod = typeof(MrKWatkins.Ast.Properties)
        .GetMethods()
        .Single(method => method.Name == "Set" && method.GetParameters().Length == 2);
}