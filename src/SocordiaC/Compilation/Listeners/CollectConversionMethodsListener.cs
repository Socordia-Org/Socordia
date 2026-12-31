using Cilica.AsmIO;
using Cilica.CodeGen.Cil;
using Cilica.IR;
using Cilica.IR.Utils;
using MrKWatkins.Ast.Listening;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.TypeNames;
using Socordia.CodeAnalysis.Parsing;
using Socordia.Compilation;
using SocordiaC.Compilation.Listeners.Body;
using SocordiaC.Compilation.Scoping;
using SocordiaC.Compilation.Scoping.Items;
using System.Reflection;
using MethodBody = Cilica.IR.MethodBody;

namespace SocordiaC.Compilation.Listeners;

// Creates one method per unit conversion rule. The method takes the source unit and returns the
// target unit. Its body is compiled from the rule itself, so no AST nodes are copied.
public class CollectConversionMethodsListener : Listener<Driver, AstNode, RulesDeclaration>
{
    protected override void ListenToNode(Driver context, RulesDeclaration node)
    {
        var type = context.GetGlobalsType(context.GetNamespaceOf(node));

        foreach (var rule in node.Rules)
        {
            var source = Utils.GetTypeFromNode(rule.Signature.Parameters.First().Type, type);
            var result = Utils.GetTypeFromNode(rule.Signature.ReturnType!, type);

            // Every rule converts its parameter unit into its return unit, so the method is named after the
            // return unit. A to rule and a from rule then never produce the same name.
            var name = "ConvertTo" + ParsingUtils.ToPascalCase(ReturnName(rule, result));

            // The parameter keeps the name the rule gives it, so the body can refer to it.
            var paramName = rule.Signature.Parameters.First().Name;
            var method = type.CreateMethod(name, result, [new ParamDef(new TypeSig(source), paramName)],
                MethodAttributes.Static | MethodAttributes.Public);
            method.AddCompilerGeneratedAttribute(context.Compilation);
            method.Body = new MethodBody(method);

            CompileBody(context, rule, method);
        }
    }

    private static void CompileBody(Driver context, ConversionRule rule, MethodDef method)
    {
        var scope = ((Scope)rule.Root.Tag!).CreateChildScope();
        scope.Add(new ParameterScopeItem { Name = method.Body!.Args[0].Name, Arg = method.Body.Args[0], Parameter = method.Params[0] });

        var builder = new IRBuilder(method.Body.CreateBlock());
        var (sourceName, sourceText) = DebugLocations.SourceOf(context, rule);
        var bodyCompilation = new BodyCompilation(context, method, builder, scope)
        {
            SourceName = sourceName,
            SourceText = sourceText,
            RootScope = scope
        };

        BodyCompilation.ListenWithLocation(bodyCompilation, rule.Body);

        if (!IsTerminated(builder.Block))
        {
            builder.Emit(new ReturnInst(builder.CreateDefaultOf(method.ReturnType)));
        }

        var sequencePoints = DebugLocations.SequencePointsFor(context, method, sourceName, sourceText);
        method.ILBody = ILGenerator.GenerateCode(method.Body, sequencePoints);
        sequencePoints?.BuildAndReplace();
        if (sequencePoints is not null)
            DebugLocations.AttachLocalScopes(method);
    }

    private static bool IsTerminated(BasicBlock block)
    {
        return block.Last is ReturnInst or ThrowInst or BranchInst;
    }

    private static string ReturnName(ConversionRule rule, TypeDesc result)
    {
        var typeName = rule.Signature.ReturnType;
        return typeName is SimpleTypeName simple ? simple.Name : typeName is UnitTypeName unit ? unit.Unit.Name : result.Name;
    }

    protected override bool ShouldListenToChildren(Driver context, RulesDeclaration node)
    {
        return false;
    }
}
