namespace Socordia.Core.CompilerService.Templates;

// Marks the method a mixin declaration compiles to: it returns the template of the mixin, so a compilation that only
// references the library can apply the mixin without its source.
[AttributeUsage(AttributeTargets.Method)]
public class TemplateAttribute : Attribute
{
}
