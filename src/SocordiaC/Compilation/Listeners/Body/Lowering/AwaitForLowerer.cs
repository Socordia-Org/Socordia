using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.AST.Statements.Loops;
using Socordia.CodeAnalysis.AST.TypeNames;
using Socordia.CodeAnalysis.Macros;

namespace SocordiaC.Compilation.Listeners.Body.Lowering;

// Builds the enumerator protocol for `await for x in s { body }`:
//
//     let enumerator = s.GetAsyncEnumerator();
//     try {
//         while (await enumerator.MoveNextAsync()) {
//             let x = enumerator.Current;
//             body
//         }
//     } finally {
//         await enumerator.DisposeAsync();
//     }
//
// The finally block runs on every way out of the loop: its end, `break`, `return`, and an exception. `break` and
// `return` leave the try region through the same mechanism, so the disposal is awaited once in each case.
public static class AwaitForLowerer
{
    public static Block Lower(ForStatement node, AstNode source, bool hasDispose)
    {
        var enumerator = Utils.GenerateIdentifier();
        var element = node.VarExpr is Identifier named ? named.Name : Utils.GenerateIdentifier();

        var getEnumerator = new VariableStatement(enumerator, new NoTypeName(),
            new BinaryOperatorExpression(".", source,
                new CallExpression(new Identifier("GetAsyncEnumerator"), [])), true);

        // Each iteration: `let x = enumerator.Current;` followed by the body of the loop.
        var bindElement = new VariableStatement(element, new NoTypeName(),
            new BinaryOperatorExpression(".", new Identifier(enumerator), new Identifier("Current")), false);

        var moveNext = new AwaitExpression(new BinaryOperatorExpression(".", new Identifier(enumerator),
            new CallExpression(new Identifier("MoveNextAsync"), [])));

        var loopBody = new Block([bindElement, .. node.Body.Children.Select(child => AstCloner.Clone(child))]);
        var loop = new WhileStatement(moveNext, loopBody) { Label = node.Label };

        if (!hasDispose)
        {
            return new Block([getEnumerator, loop]);
        }

        var dispose = new AwaitExpression(new BinaryOperatorExpression(".", new Identifier(enumerator),
            new CallExpression(new Identifier("DisposeAsync"), [])));
        var finallyBlock = new Block([dispose]);

        var tryStatement = new TryStatement(new Block([loop]), [], finallyBlock);

        return new Block([getEnumerator, tryStatement]);
    }
}
