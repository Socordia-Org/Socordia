using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.TypeNames;

namespace Socordia.CodeAnalysis.AST;

// `prop Name: <type> { get { ... } set { ... } }`: a property of a type, made of its accessors. Each accessor is its
// own function, so the compiler handles it like any other function body, and the property is read and written through
// them.
public class PropertyDeclaration : Declaration
{
    // The accessors are stored in order, getter first; the flag says whether a getter is among them.
    public PropertyDeclaration(string name, FunctionDefinition? getter, FunctionDefinition? setter)
    {
        Properties.Set(nameof(Name), name);
        Properties.Set(nameof(HasGetter), getter is not null);

        if (getter is not null)
        {
            Children.Add(getter);
        }

        if (setter is not null)
        {
            Children.Add(setter);
        }
    }

    public string Name => Properties.GetOrThrow<string>(nameof(Name));

    public bool HasGetter => Properties.GetOrDefault<bool>(nameof(HasGetter));

    // Only the accessors that were written are children, so the setter is the last child only when a getter precedes it.
    public FunctionDefinition? Getter => HasGetter ? (FunctionDefinition)Children[0] : null;

    public FunctionDefinition? Setter => Children.Count == (HasGetter ? 2 : 1)
        ? (FunctionDefinition)Children.Last
        : null;

    // The type of the property. The type name hangs on the accessor that carries the signature: the getter when there
    // is one, otherwise the setter.
    public TypeName? Type => Getter?.Signature.ReturnType ?? Setter?.Signature.ReturnType;
}