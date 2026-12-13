namespace Socordia.Core.CompilerService;

// Marks a macro that is expanded after type checking, so its expansion can depend on the argument's type.
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class)]
public class TypedAttribute : Attribute
{
}
