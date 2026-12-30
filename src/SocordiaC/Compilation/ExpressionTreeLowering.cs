using Cilica.AsmIO;
using Cilica.IR;
using Cilica.IR.Utils;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.AST.TypeNames;
using SocordiaC.Compilation.Listeners.Body;

namespace SocordiaC.Compilation;

// Builds an expression tree from a lambda with the factory methods of System.Linq.Expressions. The tree is created when
// the code runs, so the body is not evaluated at that point. Methods and constructors are looked up by their types when
// the tree is built. A construct without a tree form is reported at its node.
public sealed partial class ExpressionTreeLowering
{
    private readonly BodyCompilation compilation;
    private readonly IRBuilder builder;
    private readonly ModuleResolver resolver;

    // The parameters and locals of the tree, by name. Nested lambdas and blocks push their own names.
    private Dictionary<string, TreeNode> names = new(StringComparer.Ordinal);

    private ExpressionTreeLowering(BodyCompilation compilation)
    {
        this.compilation = compilation;
        builder = compilation.Builder;
        resolver = compilation.Driver.Compilation.Module.Resolver;
    }

    public static Value Lower(LambdaExpression lambda, BodyCompilation compilation, TypeDesc delegateType) =>
        LowerRoot(lambda, lambda.Parameters.ToList(), lambda.Body, compilation, delegateType,
            LanguageFeatures.ExpressionTrees);

    // The short form: the expression is the body of a parameterless lambda, so it is lowered without a lambda node.
    public static Value LowerBody(AstNode body, BodyCompilation compilation, TypeDesc delegateType) =>
        LowerRoot(body, [], body, compilation, delegateType, LanguageFeatures.ExpressionShortForm);

    private static Value LowerRoot(AstNode owner, IReadOnlyList<ParameterDeclaration> parameters, AstNode body,
        BodyCompilation compilation, TypeDesc delegateType, LanguageFeature feature)
    {
        var version = LanguageVersion.TryParse(compilation.Driver.Settings.LangVersion, out var parsed)
            ? parsed
            : LanguageVersion.Latest;
        if (!version.Allows(feature))
        {
            owner.AddError(feature.UnavailableInVersionMessage(version));
            return new Undef(PrimType.Void);
        }

        if (feature.MissingAssemblies(Utils.ReferenceAssemblies) is { Count: > 0 } missing)
        {
            owner.AddError($"{feature.Name} needs the assembly {string.Join(", ", missing)}, which is not referenced");
            return new Undef(PrimType.Void);
        }

        var lowering = new ExpressionTreeLowering(compilation);
        var lambda = lowering.BuildLambda(owner, parameters, body, delegateType,
            (tree, arguments) => compilation.Builder.CreateCall(lowering.TypedLambda(delegateType), [tree, arguments]));
        return lambda?.Tree ?? new Undef(PrimType.Void);
    }

    private TreeNode? BuildLambda(AstNode owner, IReadOnlyList<ParameterDeclaration> parameters, AstNode body,
        TypeDesc delegateType, Func<Value, Value, Value> create)
    {
        if (delegateType is not TypeDefOrSpec declared || declared.FindMethod("Invoke") is not { } invoke
            || invoke.ParamSig.Count - 1 != parameters.Count)
        {
            owner.AddError($"The lambda does not match the delegate type '{delegateType.Name}'");
            return null;
        }

        var outer = (names, returnLabel, returnType, loops);
        names = new Dictionary<string, TreeNode>(names, StringComparer.Ordinal);
        loops = [];
        returnLabel = null;
        returnType = invoke.ReturnType;
        try
        {
            var declarations = new List<Value>();
            for (var index = 0; index < parameters.Count; index++)
            {
                var parameter = parameters[index];
                var type = parameter.Type is NoTypeName
                    ? invoke.ParamSig[index + 1].Type
                    : Utils.GetTypeFromNode(parameter.Type, compilation.Method.Definition.DeclaringType, parameter,
                        compilation.Method.GenericParams);
                if (type is null)
                {
                    parameter.AddError($"The type of parameter '{parameter.Name}' is not known");
                    return null;
                }

                declarations.Add(Declare(parameter.Name, type).Tree);
            }

            var built = body is Block block ? BuildBody(block) : BuildResult(body, invoke.ReturnType);
            if (built is null)
            {
                return null;
            }

            var array = NewArray(Import(typeof(System.Linq.Expressions.ParameterExpression)), declarations);
            return new TreeNode(create(built.Tree, array), delegateType);
        }
        finally
        {
            (names, returnLabel, returnType, loops) = outer;
        }
    }

    private TreeNode? BuildResult(AstNode body, TypeDesc result)
    {
        if (result.Kind == PrimType.Void.Kind)
        {
            return Build(body) is { } effect
                ? Void(Factory("Block", "Type,Expression[]", TypeOfValue(PrimType.Void), ExpressionArray([effect.Tree])))
                : null;
        }

        return Build(body, result) is { } value ? Coerce(value, result, body) : null;
    }

    // Expression.Lambda<TDelegate>(body, ParameterExpression[]).
    private MethodDesc TypedLambda(TypeDesc delegateType) =>
        Utils.StaticMethods(resolver.FindType(FactoryType))
            .Single(method => method.Name == "Lambda" && Utils.MethodTypeParameters(method).Count == 1
                && Signature(method) == "Expression,ParameterExpression[]")
            .GetSpec([delegateType]);
}
