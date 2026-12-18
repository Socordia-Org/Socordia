using System.Reflection;
using System.Runtime.CompilerServices;
using MrKWatkins.Ast;
using Socordia.CodeAnalysis.AST;

namespace Socordia.CodeAnalysis.Macros;

// Deep copies of AST nodes. A parsed template or argument is copied for each use instead of being parsed again, and
// every copy has its own nodes, so no node ends up with two parents.
public static class AstCloner
{
    public static T Clone<T>(T node) where T : AstNode
    {
        var copy = (T)node.Copy(Factory.Instance);
        CopySpans(node, copy);
        return copy;
    }

    // Spans are not part of the copied properties, so they are carried over by walking both trees together.
    private static void CopySpans(AstNode source, AstNode copy)
    {
        copy.Span = source.Span;
        for (var i = 0; i < source.Children.Count && i < copy.Children.Count; i++)
        {
            if (source.Children[i] is { } child && copy.Children[i] is { } childCopy)
            {
                CopySpans(child, childCopy);
            }
        }
    }

    // An empty node of the type, with its children and properties collections in place.
    public static AstNode Create(Type type) => Factory.Instance.Create(type);

    // Nodes have no parameterless constructor. The copy is created without one, and AstNode's own constructor is run
    // on it, so the children and properties collections exist before Copy fills them.
    private sealed class Factory : INodeFactory<AstNode>
    {
        public static readonly Factory Instance = new();

        private static readonly ConstructorInfo BaseConstructor = typeof(AstNode).GetConstructor(
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, Type.EmptyTypes)!;

        public AstNode Create(Type type)
        {
            var node = RuntimeHelpers.GetUninitializedObject(type);
            BaseConstructor.Invoke(node, null);
            return (AstNode)node;
        }

        public T Create<T>() where T : AstNode
        {
            return (T)Create(typeof(T));
        }
    }
}
