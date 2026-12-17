using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.TypeNames;

namespace Socordia.CodeAnalysis.AST;

// `event Name: <delegate type>;`: a member of a class whose handlers are delegates of that type. A field-backed event
// is stored in a private field and subscribed to through `+=` and `-=`.
public class EventDeclaration(string name, TypeName handlerType) : Declaration
{
    public string Name { get; } = name;

    public TypeName HandlerType { get; } = handlerType;
}
