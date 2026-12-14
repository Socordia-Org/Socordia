using Flo;
using MrKWatkins.Ast;

namespace SocordiaC.Stages;

public sealed class PrintErrorsStage : IHandler<Driver, Driver>
{
    public async Task<Driver> HandleAsync(Driver context, Func<Driver, Task<Driver>> next)
    {
        // Node errors are recorded as driver messages so they fail the build, and Program prints them once.
        foreach (var node in context.Trees.SelectMany(_ => _.Declarations.ThisAndDescendentsWithErrors))
        {
            foreach (var error in node.Errors)
            {
                context.Messages.Add(Socordia.CodeAnalysis.Parsing.Message.Error(error.Text));
            }
        }

        return await next.Invoke(context);
    }
}