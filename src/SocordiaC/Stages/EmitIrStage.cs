using Cilica.IR.Utils;
using Flo;
using System.Reflection;

namespace SocordiaC.Stages;

// Writes the IR of every method that has a body to standard output, instead of saving an assembly.
public sealed class EmitIrStage : IHandler<Driver, Driver>
{
    public async Task<Driver> HandleAsync(Driver context, Func<Driver, Task<Driver>> next)
    {
        if (!context.HasErrors)
        {
            using var writer = new StringWriter();
            var first = true;
            foreach (var type in context.Compilation.Module.TypeDefs)
            {
                foreach (var method in type.Methods)
                {
                    if (method.Body is null)
                    {
                        continue;
                    }

                    if (!first)
                    {
                        writer.WriteLine();
                    }

                    // Cilica's printer has no name for PrivateScope, which a function without access modifier uses.
                    var attribs = method.Attribs;
                    var privateScope = (attribs & MethodAttributes.MemberAccessMask) == 0;
                    if (privateScope)
                    {
                        method.Attribs = attribs | MethodAttributes.Private;
                    }

                    try
                    {
                        IRPrinter.ExportPlain(method.Body, writer);
                    }
                    finally
                    {
                        if (privateScope)
                        {
                            method.Attribs = attribs;
                        }
                    }

                    first = false;
                }
            }

            Console.Out.Write(writer.ToString());
        }

        return await next.Invoke(context);
    }
}
