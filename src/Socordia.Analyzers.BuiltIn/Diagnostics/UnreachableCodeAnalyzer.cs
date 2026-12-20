using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Literals;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.AST.Statements.Loops;
using Socordia.CodeAnalysis.Parsing;

namespace Socordia.LSP.Analysis;

// SOC006: code that no execution can reach. Statements after one that leaves the block are dead, a condition that
// is known at compile time only reaches one branch, and a loop whose condition is always true has no exit behind it
// unless its body can break out of it.
public sealed class UnreachableCodeAnalyzer : IDiagnosticAnalyzer
{
    public static readonly DiagnosticDescriptor Descriptor = new("SOC006", "Unreachable code", MessageSeverity.Warning);

    public IReadOnlyList<DiagnosticDescriptor> SupportedDiagnostics { get; } = [Descriptor];

    public void Analyze(AnalysisContext context)
    {
        new Reachability(context).Walk(context.Unit.Declarations);
    }

    private sealed class Reachability(AnalysisContext context)
    {
        private readonly HashSet<AstNode> _walked = new(ReferenceEqualityComparer.Instance);

        public void Walk(AstNode? node)
        {
            if (node is null || !_walked.Add(node))
                return;

            switch (node)
            {
                case Block block:
                    WalkSequence(block.Children);
                    return;
                case MemberLoop memberLoop:
                    WalkSequence(memberLoop.Children);
                    return;
                case IfStatement statement:
                    WalkIf(statement);
                    return;
                case WhileStatement loop:
                    WalkWhile(loop);
                    return;
                case DoWhileStatement loop:
                    WalkDoWhile(loop);
                    return;
                case ForStatement loop:
                    WalkFor(loop);
                    return;
                case TryStatement statement:
                    WalkTry(statement);
                    return;
            }

            foreach (var child in node.Children)
                Walk(child);
        }

        private void WalkSequence(IEnumerable<AstNode> children)
        {
            var statements = children.Where(child => child is not null).ToList();

            for (var i = 0; i < statements.Count; i++)
            {
                var statement = statements[i];
                Walk(statement);

                if (CanCompleteNormally(statement))
                    continue;

                var dead = statements.Skip(i + 1).ToList();
                if (dead.Count > 0)
                    ReportRange(dead, TerminationMessage(statement));
                return;
            }
        }

        private void WalkIf(IfStatement statement)
        {
            Walk(statement.Condition);

            if (TryKnownBool(statement.Condition) is { } condition)
            {
                Walk(condition ? statement.Body : statement.ElseBlock);

                var dead = condition ? statement.ElseBlock : statement.Body;
                ReportDeadBranch(dead,
                    $"This code can never run because the condition of this 'if' is always {(condition ? "true" : "false")}.");
                return;
            }

            Walk(statement.Body);
            Walk(statement.ElseBlock);
        }

        private void WalkWhile(WhileStatement loop)
        {
            Walk(loop.Condition);

            if (TryKnownBool(loop.Condition) == false)
            {
                ReportDeadBranch(loop.Body, "This code can never run because the condition of this 'while' is always false.");
                return;
            }

            Walk(loop.Body);
        }

        private void WalkDoWhile(DoWhileStatement loop)
        {
            Walk(loop.Body);
            Walk(loop.Condition);
        }

        private void WalkFor(ForStatement loop)
        {
            Walk(loop.VarExpr);
            Walk(loop.Type);
            Walk(loop.Arr);
            Walk(loop.Body);
        }

        private void WalkTry(TryStatement statement)
        {
            Walk(statement.TryBlock);

            foreach (var catchStatement in statement.Catches)
            {
                Walk(catchStatement.ExceptionType);
                Walk(catchStatement.ExceptionValueName);
                if (catchStatement.Filter is not null)
                    Walk(catchStatement.Filter);
                Walk(catchStatement.Body);
            }

            Walk(statement.FinallyBlock);
        }

        private void ReportDeadBranch(Block block, string message)
        {
            var statements = block.Children.Where(child => child is not null).ToList();
            if (statements.Count > 0)
                ReportRange(statements, message);
        }

        private void ReportRange(IReadOnlyList<AstNode> statements, string message)
        {
            int? start = null;
            int? end = null;

            foreach (var statement in statements)
            {
                if (statement.Span is not { } span)
                    continue;

                start = start is null ? span.Start : Math.Min(start.Value, span.Start);
                end = end is null ? span.End : Math.Max(end.Value, span.End);
            }

            if (start is not { } first || end is not { } last)
                return;

            context.Report(Descriptor, message, (first, last), node: statements[0]);
        }

        private static string TerminationMessage(AstNode statement) => statement switch
        {
            ReturnStatement => "This code can never run because it follows a return.",
            ThrowStatement => "This code can never run because it follows a throw.",
            BreakStatement => "This code can never run because it follows a break.",
            ContinueStatement => "This code can never run because it follows a continue.",
            YieldStatement { IsBreak: true } => "This code can never run because it follows a yield break.",
            WhileStatement or DoWhileStatement => "This code can never run because the loop above never ends.",
            IfStatement => "This code can never run because every branch of the 'if' above leaves the block.",
            TryStatement => "This code can never run because the code above always leaves the block.",
            _ => "This code can never run because the code above never finishes normally."
        };

        private static bool CanCompleteNormally(AstNode? node) => node switch
        {
            ReturnStatement or ThrowStatement or BreakStatement or ContinueStatement => false,
            YieldStatement yield => !yield.IsBreak,
            Block block => CanSequenceComplete(block.Children),
            MemberLoop memberLoop => CanSequenceComplete(memberLoop.Children),
            IfStatement statement => CanIfComplete(statement),
            WhileStatement loop => CanWhileComplete(loop),
            DoWhileStatement loop => CanDoWhileComplete(loop),
            ForStatement => true,
            TryStatement statement => CanTryComplete(statement),
            _ => true
        };

        private static bool CanSequenceComplete(IEnumerable<AstNode> children)
        {
            foreach (var child in children)
            {
                if (child is not null && !CanCompleteNormally(child))
                    return false;
            }

            return true;
        }

        private static bool CanIfComplete(IfStatement statement)
        {
            if (TryKnownBool(statement.Condition) is { } condition)
                return CanCompleteNormally(condition ? statement.Body : statement.ElseBlock);

            return CanCompleteNormally(statement.Body) || CanCompleteNormally(statement.ElseBlock);
        }

        private static bool CanWhileComplete(WhileStatement loop)
        {
            var condition = TryKnownBool(loop.Condition);

            if (condition == false)
                return true;

            if (condition == true)
                return HasReachableJump(loop.Body, loop, isBreak: true);

            return true;
        }

        private static bool CanDoWhileComplete(DoWhileStatement loop)
        {
            if (HasReachableJump(loop.Body, loop, isBreak: true))
                return true;

            var reachesCondition = CanCompleteNormally(loop.Body) ||
                                   HasReachableJump(loop.Body, loop, isBreak: false);

            if (!reachesCondition)
                return false;

            return TryKnownBool(loop.Condition) != true;
        }

        private static bool CanTryComplete(TryStatement statement)
        {
            if (statement.FinallyBlock is { } finallyBlock && !CanCompleteNormally(finallyBlock))
                return false;

            if (CanCompleteNormally(statement.TryBlock))
                return true;

            return statement.Catches.Any(catchStatement => CanCompleteNormally(catchStatement.Body));
        }

        // True when the body contains a reachable break (or continue) that jumps to the given loop. A jump inside a
        // nested loop targets that loop unless it names this one.
        private static bool HasReachableJump(Block body, AstNode targetLoop, bool isBreak) =>
            HasReachableJumpInSequence(body.Children, targetLoop, isBreak, inNestedLoop: false);

        private static bool HasReachableJumpInSequence(IEnumerable<AstNode> children, AstNode targetLoop, bool isBreak,
            bool inNestedLoop)
        {
            foreach (var child in children)
            {
                if (child is null)
                    continue;

                if (HasReachableJump(child, targetLoop, isBreak, inNestedLoop))
                    return true;

                if (!CanCompleteNormally(child))
                    return false;
            }

            return false;
        }

        private static bool HasReachableJump(AstNode node, AstNode targetLoop, bool isBreak, bool inNestedLoop)
        {
            switch (node)
            {
                case LambdaExpression:
                case FunctionDefinition:
                    return false;
                case Block block:
                    return HasReachableJumpInSequence(block.Children, targetLoop, isBreak, inNestedLoop);
                case MemberLoop memberLoop:
                    return HasReachableJumpInSequence(memberLoop.Children, targetLoop, isBreak, inNestedLoop);
                case BreakStatement breakStatement when isBreak:
                    return TargetsLoop(breakStatement.Label, targetLoop, inNestedLoop);
                case ContinueStatement continueStatement when !isBreak:
                    return TargetsLoop(continueStatement.Label, targetLoop, inNestedLoop);
                case BreakStatement:
                case ContinueStatement:
                    return false;
                case IfStatement statement:
                    if (TryKnownBool(statement.Condition) is { } condition)
                        return HasReachableJump(condition ? statement.Body : statement.ElseBlock, targetLoop, isBreak,
                            inNestedLoop);
                    return HasReachableJump(statement.Body, targetLoop, isBreak, inNestedLoop) ||
                           HasReachableJump(statement.ElseBlock, targetLoop, isBreak, inNestedLoop);
                case WhileStatement loop:
                    if (TryKnownBool(loop.Condition) == false)
                        return false;
                    return HasReachableJump(loop.Body, targetLoop, isBreak, inNestedLoop: true);
                case DoWhileStatement loop:
                    return HasReachableJump(loop.Body, targetLoop, isBreak, inNestedLoop: true);
                case ForStatement loop:
                    return HasReachableJump(loop.Body, targetLoop, isBreak, inNestedLoop: true);
                case TryStatement statement:
                    if (HasReachableJump(statement.TryBlock, targetLoop, isBreak, inNestedLoop))
                        return true;
                    if (statement.Catches.Any(catchStatement =>
                            HasReachableJump(catchStatement.Body, targetLoop, isBreak, inNestedLoop)))
                        return true;
                    return statement.FinallyBlock is not null &&
                           HasReachableJump(statement.FinallyBlock, targetLoop, isBreak, inNestedLoop);
                case ReturnStatement:
                case ThrowStatement:
                case YieldStatement:
                    return false;
                default:
                    return node.Children.Any(child =>
                        child is not null && HasReachableJump(child, targetLoop, isBreak, inNestedLoop));
            }
        }

        private static bool TargetsLoop(string? label, AstNode targetLoop, bool inNestedLoop)
        {
            if (label is not null)
                return LoopLabel(targetLoop) == label;

            return !inNestedLoop;
        }

        private static string? LoopLabel(AstNode loop) => loop switch
        {
            WhileStatement whileStatement => whileStatement.Label,
            DoWhileStatement doWhileStatement => doWhileStatement.Label,
            ForStatement forStatement => forStatement.Label,
            _ => null
        };

        private static bool? TryKnownBool(AstNode? node)
        {
            switch (node)
            {
                case LiteralNode { Value: bool value }:
                    return value;
                case UnaryOperatorExpression { Operator: "!" } unary:
                    return !TryKnownBool(unary.Operand);
                case BinaryOperatorExpression binary when binary.Operator is "&&" or "and":
                {
                    var left = TryKnownBool(binary.Left);
                    var right = TryKnownBool(binary.Right);

                    if (left == false || right == false)
                        return false;

                    return left == true && right == true ? true : null;
                }
                case BinaryOperatorExpression binary when binary.Operator is "||" or "or":
                {
                    var left = TryKnownBool(binary.Left);
                    var right = TryKnownBool(binary.Right);

                    if (left == true || right == true)
                        return true;

                    return left == false && right == false ? false : null;
                }
                default:
                    return null;
            }
        }
    }
}
