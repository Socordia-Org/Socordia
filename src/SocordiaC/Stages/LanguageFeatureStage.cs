using Cilica.AsmIO;
using Flo;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.AST.Statements.Loops;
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
            if (function.HasModifier(Modifier.Static) && function.HasModifier(Modifier.Abstract))
            {
                if (!LanguageFeatures.StaticAbstractInterfaceMembers.IsSupportedBy(target))
                {
                    function.AddError(LanguageFeatures.StaticAbstractInterfaceMembers.UnsupportedMessage(target));
                }
                else if (!version.Allows(LanguageFeatures.StaticAbstractInterfaceMembers))
                {
                    function.AddError(
                        LanguageFeatures.StaticAbstractInterfaceMembers.UnavailableInVersionMessage(version));
                }
            }

            var functionIsAsync = function.HasModifier(Modifier.Async);
            Mappings.Functions.TryGetValue(function, out var method);
            var analysis = IteratorAnalysis.Analyze(function, method);
            var returnsAsyncSequence = analysis.ReturnInfo is { IsAsync: true };

            if (functionIsAsync)
            {
                if (function.Body is null)
                {
                    function.AddError("An async function must have a body; remove 'async' or provide an implementation");
                }

                if (method is not null)
                {
                    if (returnsAsyncSequence)
                    {
                        if (!analysis.HasYield)
                        {
                            function.AddError(
                                "An async function returning IAsyncEnumerable<T> or IAsyncEnumerator<T> must contain 'yield'");
                        }
                    }
                    else if (!RuntimeAsync.TryGetResultType(method.ReturnType, out _))
                    {
                        function.AddError("An async function must return Task, Task<T>, ValueTask or ValueTask<T>");
                    }
                }
            }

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

                if (returnsAsyncSequence && !functionIsAsync)
                {
                    function.AddError(
                        "An iterator function that returns IAsyncEnumerable<T> or IAsyncEnumerator<T> must be 'async'");
                }

                // A yield in an async function that is not an async iterator is reported at the yield itself.
                if (!functionIsAsync || returnsAsyncSequence)
                {
                    ValidateIterator(function, method, analysis);
                }
            }

            foreach (var child in function.Children)
            {
                Visit(context, child, target, version, functionIsAsync,
                    insideIterator: analysis.HasYield && (returnsAsyncSequence || !functionIsAsync), insideTry: false);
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
            if (!insideIterator)
            {
                yield.AddError(insideAsync
                    ? "'yield' cannot be used in an async function"
                    : "'yield' can only be used inside an iterator function");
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

        if (node is ForStatement { IsAwait: true } && !insideAsync)
        {
            node.AddError("'await' can only be used inside an async function");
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
            if (method.ParamSig.Skip(method.IsStatic ? 0 : 1).Any(sig => sig.Type is ByrefType))
            {
                function.AddError("An iterator cannot have an 'out' or byref parameter");
            }
        }

        foreach (var yield in analysis.YieldsInCatchOrFinally)
        {
            yield.AddError("'yield' cannot be used inside a 'catch' or 'finally' block");
        }

        if (analysis.ReturnInfo is { IsAsync: true })
        {
            foreach (var awaitNode in analysis.AwaitsInFinally)
            {
                awaitNode.AddError("'await' cannot be used inside a 'finally' or 'defer' block of an async iterator");
            }
        }

        var offset = method?.IsStatic == false ? 1 : 0;
        var parameters = function.Signature.Parameters.ToList();
        for (var index = 0; index < parameters.Count; index++)
        {
            var annotation = parameters[index].Annotations.FirstOrDefault(a => a.Is("EnumeratorCancellation"));
            if (annotation is null)
            {
                continue;
            }

            if (annotation.Children.Count != 0)
            {
                function.AddError("@EnumeratorCancellation takes no arguments");
            }

            if (analysis.ReturnInfo is not { IsAsync: true, IsEnumerator: false })
            {
                function.AddError(
                    "@EnumeratorCancellation can only be used on an async iterator returning IAsyncEnumerable<T>");
            }

            var parameterType = method?.ParamSig.ElementAtOrDefault(offset + index).Type;
            if (parameterType is null || parameterType is not TypeDef { Name: "CancellationToken", Namespace: "System.Threading" })
            {
                function.AddError("@EnumeratorCancellation can only be used on a parameter of type CancellationToken");
            }
        }
    }
}
