using Cilica.AsmIO;
using Flo;
using Socordia.CodeAnalysis.AST.Declarations;
using SocordiaC.Compilation;
using System.Reflection;

namespace SocordiaC.Stages;

public class ImplementInterfacesStage : IHandler<Driver, Driver>
{
    public async Task<Driver> HandleAsync(Driver context, Func<Driver, Task<Driver>> next)
    {
        foreach (var (node, type) in Mappings.Types)
        {
            foreach (var impl in node.Implementations)
            {
                var t = Utils.GetTypeFromNode(impl, type);

                if (t is null)
                {
                    impl.AddError($"The interface '{impl}' was not found");
                }
                else if (t.IsInterface)
                {
                    type.Interfaces.Add(t);

                    // An interface of this compilation is a TypeDef, so its members are known while the module is built.
                    if (t is TypeDef contract)
                    {
                        ImplementMembers(type, contract);
                    }
                }
                else
                {
                    impl.AddError(impl + " is not an interface");
                }
            }

            // A struct already has its base type: System.ValueType, which is what makes it a value type. Naming Object
            // again would turn it into a class.
            if (!type.IsValueType)
            {
                type.SetBaseType((TypeDefOrSpec)GetBaseType(node, context.Compilation));
            }
        }

        Mappings.Types.Clear();

        return await next.Invoke(context);
    }

    // The runtime maps a member of an interface to a public virtual method of the class with the same name and
    // signature, so the implementing method needs a slot of its own and must not be overridable any further. Without
    // the virtual flag the assembly does not even load ("does not have an implementation").
    private static void ImplementMembers(TypeDef type, TypeDef contract)
    {
        foreach (var member in contract.Methods)
        {
            if (member.IsStatic)
            {
                continue;
            }

            var implementing = type.Methods.FirstOrDefault(candidate =>
                !candidate.IsStatic
                && candidate.Name == member.Name
                && candidate.Params.Length == member.Params.Length);

            if (implementing is null)
            {
                continue;
            }

            implementing.Attribs |= MethodAttributes.Virtual | MethodAttributes.Final
                                    | MethodAttributes.HideBySig | MethodAttributes.NewSlot;
        }
    }

    private static TypeDesc GetBaseType(ClassDeclaration node, Cilica.Compilation compilation)
    {
        if (node.BaseType == null)
        {
            return compilation.Module.Resolver.Import(typeof(object));
        }

        return Utils.GetTypeFromNode(node.BaseType, compilation.Module)!;
    }
}