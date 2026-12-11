using Flo;
using MrKWatkins.Ast;

namespace SocordiaC.Stages;

public sealed class PrintErrorsStage : IHandler<Driver, Driver>
{
    public async Task<Driver> HandleAsync(Driver context, Func<Driver, Task<Driver>> next)
    {
        // Node errors are recorded as driver messages so they fail the build, and Program prints them once.
        var nodesWithError = context.Trees.SelectMany(_ => _.Declarations.ThisAndDescendentsWithErrors).ToArray();
        foreach (var node in nodesWithError)
        {
            foreach (var text in MessageFormatter.FormatErrors(node))
            {
                context.Messages.Add(Socordia.CodeAnalysis.Parsing.Message.Error(text));
            }
        }

        return await next.Invoke(context);
    }
}