using Flo;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.Parsing;
using Socordia.Compilation;
using SocordiaC.Compilation;

namespace SocordiaC.Stages;

// Language features that need runtime support are only available when the target framework provides it.
// Also checks that `await` is used inside an async function and that async functions return a runtime-async type.
public sealed class LanguageFeatureStage : IHandler<Driver, Driver>
{
    public async Task<Driver> HandleAsync(Driver context, Func<Driver, Task<Driver>> next)
    {
        var raw = context.Settings.TargetFramework;
        if (!TargetFrameworkVersion.TryParse(raw, out var target))
        {
            context.Messages.Add(Message.Error(
                $"Unsupported target framework '{raw}'. Use a moniker such as 'net11.0'."));
            target = context.TargetFramework;
        }

        var rawVersion = context.Settings.LangVersion;
        if (!LanguageVersion.TryParse(rawVersion, out var version))
        {
            context.Messages.Add(Message.Error(
                $"Unsupported language version '{rawVersion}'. Use latest, experimental, or a number such as 1."));
            version = LanguageVersion.Latest;
        }

        foreach (var tree in context.Trees)
        {
            Visit(context, tree.Declarations, target, version, insideAsync: false);
        }

        return await next.Invoke(context);
    }

    private static void Visit(Driver context, AstNode node, TargetFrameworkVersion target, LanguageVersion version,
        bool insideAsync)
    {
        if (node is Declaration { } declaration && declaration.HasModifier(Modifier.Async))
        {
            if (node is not FunctionDefinition)
            {
                declaration.AddError("'async' can only be used on functions");
            }
            else if (!LanguageFeatures.AsyncAwait.IsSupportedBy(target))
            {
                declaration.AddError(LanguageFeatures.AsyncAwait.UnsupportedMessage(target));
            }
            else if (!version.Allows(LanguageFeatures.AsyncAwait))
            {
                declaration.AddError(LanguageFeatures.AsyncAwait.UnavailableInVersionMessage(version));
            }
        }

        if (node is FunctionDefinition function)
        {
            var functionIsAsync = function.HasModifier(Modifier.Async);
            if (functionIsAsync)
            {
                if (function.Body is null)
                {
                    function.AddError("An async function must have a body; remove 'async' or provide an implementation");
                }

                if (Mappings.Functions.TryGetValue(function, out var method)
                    && !RuntimeAsync.TryGetResultType(method.ReturnType, out _))
                {
                    function.AddError("An async function must return Task, Task<T>, ValueTask or ValueTask<T>");
                }
            }

            foreach (var child in function.Children)
            {
                Visit(context, child, target, version, functionIsAsync);
            }

            return;
        }

        if (node is AwaitExpression awaitExpression && !insideAsync)
        {
            awaitExpression.AddError("'await' can only be used inside an async function");
        }

        foreach (var child in node.Children)
        {
            Visit(context, child, target, version, insideAsync);
        }
    }
}
