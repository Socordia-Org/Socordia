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

            // The method is named after the unit it produces.
            var produced = rule.IsTo ? result : source;
            var name = "ConvertTo" + ParsingUtils.ToPascalCase(ProducedName(rule, produced));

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
        var bodyCompilation = new BodyCompilation(context, method, builder, scope);

        BodyCompilation.Listener.Listen(bodyCompilation, rule.Body);

        if (!IsTerminated(builder.Block))
        {
            builder.Emit(new ReturnInst(builder.CreateDefaultOf(method.ReturnType)));
        }

        method.ILBody = ILGenerator.GenerateCode(method.Body);
    }

    private static bool IsTerminated(BasicBlock block)
    {
        return block.Last is ReturnInst or ThrowInst or BranchInst;
    }

    private static string ProducedName(ConversionRule rule, TypeDesc produced)
    {
        var typeName = rule.IsTo ? rule.Signature.ReturnType : rule.Signature.Parameters.First().Type;
        return typeName is SimpleTypeName simple ? simple.Name : typeName is UnitTypeName unit ? unit.Unit.Name : produced.Name;
    }

    protected override bool ShouldListenToChildren(Driver context, RulesDeclaration node)
    {
        return false;
    }
}
