using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.Semantics.Symbols;

namespace Socordia.Semantics.Binding;

internal static class ContextualTypes
{
    public static TypeSymbol? Expected(AstNode expression, CompilationUnit unit, ExpressionBinder binder,
        TypeResolver resolver, Func<CallExpression, OverloadResult> resolveCall)
    {
        if (!expression.HasParent)
            return null;

        var argument = expression.Parent is NamedArgument named && ReferenceEquals(named.Value, expression)
            ? named : expression;
        var parent = argument.HasParent ? argument.Parent : null;

        switch (parent)
        {
            case VariableStatement variable when ReferenceEquals(variable.Initializer, expression):
                return SymbolFactory.TypeOf(variable.Type, resolver, unit);
            case ParameterDeclaration parameter when ReferenceEquals(parameter.DefaultValue, expression):
                return SymbolFactory.TypeOf(parameter.Type, resolver, unit);
            case BinaryOperatorExpression { Operator: "=" } assignment when ReferenceEquals(assignment.Right, expression):
                return resolver.CreateSymbolOrNull(binder.TypeOf(assignment.Left, unit), unit);
            case ReturnStatement statement when ReferenceEquals(statement.Value, expression):
                for (var owner = statement.Parent; owner is not null; owner = owner.HasParent ? owner.Parent : null)
                {
                    if (owner is LambdaExpression)
                        break;
                    if (owner is FunctionDefinition function)
                        return SymbolFactory.TypeOf(function.Signature.ReturnType, resolver, unit);
                    if (owner is MacroDeclaration macro)
                        return SymbolFactory.TypeOf(macro.Signature.ReturnType, resolver, unit);
                }
                return null;
            case CallExpression call:
                var index = call.Arguments.ToList().FindIndex(candidate => ReferenceEquals(candidate, argument));
                if (index < 0)
                    return null;
                var result = resolveCall(call);
                var mapped = result.Result == BindingResult.Success
                    ? result.Arguments.FirstOrDefault(mapping => mapping.Position == index) : null;
                return mapped?.Parameter is { IsOut: false } parameterSymbol
                    ? mapped.TargetType ?? parameterSymbol.Type : null;
            default:
                return null;
        }
    }
}