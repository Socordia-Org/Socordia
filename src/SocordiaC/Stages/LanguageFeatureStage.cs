using Cilica.AsmIO;
using Flo;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.Parsing;
using Socordia.Compilation;
using SocordiaC.Compilation;
using SocordiaC.Compilation.Iterators;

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
            Visit(context, tree.Declarations, target, version, insideAsync: false, insideIterator: false,
                insideTry: false);
        }

        return await next.Invoke(context);
    }

    private static void Visit(Driver context, AstNode node, TargetFrameworkVersion target, LanguageVersion version,
        bool insideAsync, bool insideIterator, bool insideTry)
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
            Mappings.Functions.TryGetValue(function, out var method);
            if (functionIsAsync)
            {
                if (function.Body is null)
                {
                    function.AddError("An async function must have a body; remove 'async' or provide an implementation");
                }

                if (method is not null && !RuntimeAsync.TryGetResultType(method.ReturnType, out _))
                {
                    function.AddError("An async function must return Task, Task<T>, ValueTask or ValueTask<T>");
                }
            }

            var analysis = IteratorAnalysis.Analyze(function, method);
            if (analysis.HasYield)
            {
                if (!LanguageFeatures.Yield.IsSupportedBy(target))
                {
                    function.AddError(LanguageFeatures.Yield.UnsupportedMessage(target));
                }
                else if (!version.Allows(LanguageFeatures.Yield))
                {
                    function.AddError(LanguageFeatures.Yield.UnavailableInVersionMessage(version));
                }
            }

            if (analysis.HasYield && !functionIsAsync)
            {
                ValidateIterator(function, method, analysis);
            }

            foreach (var child in function.Children)
            {
                Visit(context, child, target, version, functionIsAsync,
                    insideIterator: analysis.HasYield && !functionIsAsync, insideTry: false);
            }

            return;
        }

        if (node is LambdaExpression)
        {
            // A yield inside a lambda is not part of the enclosing function's iterator.
            foreach (var child in node.Children)
            {
                Visit(context, child, target, version, insideAsync, insideIterator: false, insideTry: false);
            }

            return;
        }

        if (node is YieldStatement yield)
        {
            if (insideAsync)
            {
                yield.AddError("'yield' cannot be used in an async function");
            }
            else if (!insideIterator)
            {
                yield.AddError("'yield' can only be used inside an iterator function");
            }
            else if (!yield.IsBreak && yield.Value is EmptyNode)
            {
                yield.AddError("'yield return' requires a value");
            }
        }

        if (node is AwaitExpression awaitExpression && !insideAsync)
        {
            awaitExpression.AddError("'await' can only be used inside an async function");
        }

        var childInTry = insideTry || node is TryStatement;
        foreach (var child in node.Children)
        {
            Visit(context, child, target, version, insideAsync, insideIterator, childInTry);
        }
    }

    private static void ValidateIterator(FunctionDefinition function, MethodDef? method, IteratorAnalysis analysis)
    {
        if (analysis.ReturnInfo is null)
        {
            function.AddError(
                "An iterator function must return IEnumerable<T>, IEnumerator<T>, IEnumerable or IEnumerator");
        }

        if (method is not null)
        {
            if (!method.IsStatic)
            {
                function.AddError("'yield' is not supported in instance methods yet");
            }

            if (function.Signature.TypeParameters.Count > 0 || method.GenericParams.Length > 0)
            {
                function.AddError("'yield' is not supported in generic functions yet");
            }

            if (method.ParamSig.Any(sig => sig.Type is ByrefType))
            {
                function.AddError("An iterator cannot have an 'out' or byref parameter");
            }
        }

        foreach (var yield in analysis.YieldsInsideTry)
        {
            yield.AddError("'yield' is not supported inside a 'try' statement yet");
        }
    }
}
