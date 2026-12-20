using Cilica.AsmIO;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.AST.Statements.Loops;

namespace SocordiaC.Compilation.Iterators;

// What an iterator function contains and what it returns. Used both by the validation stage and by code generation.
public sealed class IteratorAnalysis
{
    private IteratorAnalysis(FunctionDefinition function, MethodDef? method, IteratorInfo? returnInfo,
        IReadOnlyList<YieldStatement> yields, IReadOnlyList<YieldStatement> yieldsInTryWithCatchReturn,
        IReadOnlyList<YieldStatement> yieldsInCatchOrFinally, IReadOnlyList<AstNode> awaitsInFinally)
    {
        Function = function;
        Method = method;
        ReturnInfo = returnInfo;
        Yields = yields;
        YieldsInTryWithCatchReturn = yieldsInTryWithCatchReturn;
        YieldsInCatchOrFinally = yieldsInCatchOrFinally;
        AwaitsInFinally = awaitsInFinally;
    }

    public FunctionDefinition Function { get; }
    public MethodDef? Method { get; }
    public IteratorInfo? ReturnInfo { get; }
    public IReadOnlyList<YieldStatement> Yields { get; }

    // `yield return` inside a try block that has catch or finally clauses. A suspension point there is not supported
    // because the generated MoveNext cannot keep the handler active across a return to the caller.
    public IReadOnlyList<YieldStatement> YieldsInTryWithCatchReturn { get; }

    // Any yield inside a catch handler or a finally block, which cannot be compiled into a state machine.
    public IReadOnlyList<YieldStatement> YieldsInCatchOrFinally { get; }

    // `await` inside a finally block (including `defer`) of an async iterator. The cleanup has to run synchronously
    // from the fault handler and DisposeAsync, so it cannot suspend.
    public IReadOnlyList<AstNode> AwaitsInFinally { get; }

    public bool HasYield => Yields.Count > 0;

    public static IteratorAnalysis Analyze(FunctionDefinition function, MethodDef? method)
    {
        var yields = new List<YieldStatement>();
        var tryWithCatch = new List<YieldStatement>();
        var catchOrFinally = new List<YieldStatement>();
        var awaitsInFinally = new List<AstNode>();

        if (function.Body is not null)
        {
            Collect(function.Body, inTryWithCatch: false, inCatchOrFinally: false, inFinally: false, yields,
                tryWithCatch, catchOrFinally, awaitsInFinally);
        }

        return new IteratorAnalysis(function, method, ClassifyReturn(method), yields, tryWithCatch, catchOrFinally,
            awaitsInFinally);
    }

    // Yields in nested lambdas and nested functions belong to those, not to this function.
    private static void Collect(AstNode node, bool inTryWithCatch, bool inCatchOrFinally, bool inFinally,
        List<YieldStatement> yields, List<YieldStatement> tryWithCatch, List<YieldStatement> catchOrFinally,
        List<AstNode> awaitsInFinally)
    {
        if (node is LambdaExpression or FunctionDefinition)
        {
            return;
        }

        if (node is YieldStatement yield)
        {
            yields.Add(yield);
            if (inCatchOrFinally)
            {
                catchOrFinally.Add(yield);
            }
            else if (!yield.IsBreak && inTryWithCatch)
            {
                tryWithCatch.Add(yield);
            }
        }

        if (inFinally && (node is AwaitExpression || node is ForStatement { IsAwait: true }))
        {
            awaitsInFinally.Add(node);
        }

        if (node is TryStatement tryStatement)
        {
            var guarded = tryStatement.Catches.Any() || tryStatement.FinallyBlock is not null;
            Collect(tryStatement.TryBlock, inTryWithCatch || guarded, inCatchOrFinally, inFinally, yields,
                tryWithCatch, catchOrFinally, awaitsInFinally);

            foreach (var catchStatement in tryStatement.Catches)
            {
                Collect(catchStatement, inTryWithCatch, inCatchOrFinally: true, inFinally, yields, tryWithCatch,
                    catchOrFinally, awaitsInFinally);
            }

            if (tryStatement.FinallyBlock is { } finallyBlock)
            {
                Collect(finallyBlock, inTryWithCatch, inCatchOrFinally: true, inFinally: true, yields, tryWithCatch,
                    catchOrFinally, awaitsInFinally);
            }

            return;
        }

        foreach (var child in node.Children)
        {
            Collect(child, inTryWithCatch, inCatchOrFinally, inFinally, yields, tryWithCatch, catchOrFinally,
                awaitsInFinally);
        }
    }

    private static IteratorInfo? ClassifyReturn(MethodDef? method)
    {
        if (method is null)
        {
            return null;
        }

        var returnType = method.ReturnType;
        if (returnType is TypeSpec spec && spec.IsInterface && spec.GenericParams.Count == 1
            && spec.Namespace == "System.Collections.Generic")
        {
            return spec.Name switch
            {
                "IEnumerable`1" => new IteratorInfo
                {
                    ReturnType = returnType, ElementType = spec.GenericParams[0], IsEnumerator = false, IsGeneric = true,
                    IsAsync = false
                },
                "IEnumerator`1" => new IteratorInfo
                {
                    ReturnType = returnType, ElementType = spec.GenericParams[0], IsEnumerator = true, IsGeneric = true,
                    IsAsync = false
                },
                "IAsyncEnumerable`1" => new IteratorInfo
                {
                    ReturnType = returnType, ElementType = spec.GenericParams[0], IsEnumerator = false, IsGeneric = true,
                    IsAsync = true
                },
                "IAsyncEnumerator`1" => new IteratorInfo
                {
                    ReturnType = returnType, ElementType = spec.GenericParams[0], IsEnumerator = true, IsGeneric = true,
                    IsAsync = true
                },
                _ => null
            };
        }

        if (returnType is TypeDef def && def.IsInterface && def.Namespace == "System.Collections")
        {
            return def.Name switch
            {
                "IEnumerable" => new IteratorInfo
                {
                    ReturnType = returnType, ElementType = PrimType.Object, IsEnumerator = false, IsGeneric = false,
                    IsAsync = false
                },
                "IEnumerator" => new IteratorInfo
                {
                    ReturnType = returnType, ElementType = PrimType.Object, IsEnumerator = true, IsGeneric = false,
                    IsAsync = false
                },
                _ => null
            };
        }

        return null;
    }

    // The parts the generator supports so far. Anything rejected here is reported by LanguageFeatureStage.
    public static bool CanGenerate(FunctionDefinition function, MethodDef method, IteratorAnalysis analysis)
    {
        if (!analysis.HasYield || analysis.ReturnInfo is null || function.IsExpressionBody)
        {
            return false;
        }

        if (function.HasModifier(Modifier.Async) != analysis.ReturnInfo.IsAsync)
        {
            return false;
        }

        if (method.ParamSig.Skip(method.IsStatic ? 0 : 1).Any(sig => sig.Type is ByrefType))
        {
            return false;
        }

        if (analysis.YieldsInTryWithCatchReturn.Count > 0 || analysis.YieldsInCatchOrFinally.Count > 0
            || analysis.AwaitsInFinally.Count > 0)
        {
            return false;
        }

        return method.Body is not null
               && method.Body.Args.Length == function.Signature.Parameters.ToList().Count
                   + (method.IsStatic ? 0 : 1);
    }
}
