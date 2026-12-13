using Cilica.AsmIO;
using Cilica.CodeGen.Cil;
using Cilica.IR;
using Cilica.IR.Utils;
using Flo;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using SocordiaC.Compilation;
using SocordiaC.Compilation.Listeners.Body;
using SocordiaC.Compilation.Scoping;
using SocordiaC.Compilation.Scoping.Items;
using System.Reflection;

namespace SocordiaC.Stages;

public class CompileFunctionsStage : IHandler<Driver, Driver>
{
    public async Task<Driver> HandleAsync(Driver context, Func<Driver, Task<Driver>> next)
    {
        foreach (var (node, def) in Mappings.Functions)
        {
            var builder = new IRBuilder(def.Body!.CreateBlock());

            var scope = ((Scope)node.Root.Tag!).CreateChildScope();
            for (var i = 0; i < def.Body.Args.Length; i++)
            {
                var arg = def.Body.Args[i];
                var param = def.Params[i];

                var parameter = new ParameterScopeItem { Name = arg.Name, Arg = arg, Parameter = param };

                // A struct that is passed by value has no storage of its own in the callee: the argument is the value
                // itself, so a member write cannot reach it, and a member that takes a pointer (a property getter for
                // instance) rejects it. The value is copied into a local at entry, which provides the pointer. An `out`
                // parameter is a pointer already and keeps its argument.
                if (node.Body is not null && !parameter.IsOut
                    && arg.ResultType is TypeDef { IsValueType: true } structType)
                {
                    var slot = def.Body.CreateVar(structType, arg.Name);
                    builder.CreateStore(slot, arg);
                    scope.Add(new VariableScopeItem { Name = arg.Name, Slot = slot, IsMutable = true });
                    continue;
                }

                scope.Add(parameter);
            }

            // The fields of the declaring type are in scope, so a member can read and assign them by name.
            var declaringType = def.Definition.DeclaringType;
            foreach (var field in declaringType.Fields)
            {
                if (field.IsStatic || !def.IsStatic)
                {
                    scope.Add(new FieldScopeItem { Name = field.Name, Field = field });
                }
            }

            EmitParameterNullChecks(builder, node, context);
            
            var (sourceName, sourceText) = DebugLocations.SourceOf(context, node);
            var bodyCompilation = new BodyCompilation(context, def, builder, scope) { SourceName = sourceName, SourceText = sourceText };

            if (node.Body is null)
            {
                // A signature without a body. A member of an interface is declared by CollectInterfacesListener and is
                // not part of this mapping, so there is nothing to compile.
                continue;
            }

            if (!node.Body.HasChildren)
            {
                // A body-less function must still return a value matching its signature.
                builder.Emit(def.ReturnType == PrimType.Void
                    ? new ReturnInst()
                    : new ReturnInst(builder.CreateDefaultOf(def.ReturnType)));
            }
            else
            {
                if (node.IsExpressionBody || node.Body is null)
                {
                    BodyCompilation.ListenWithLocation(bodyCompilation, node);
                }
                else
                {
                    // Each statement of a block body gets its own location, so it becomes its own sequence point.
                    foreach (var statement in node.Body.Children.ToList())
                    {
                        BodyCompilation.ListenWithLocation(bodyCompilation, statement);
                    }
                }

                if (node.IsExpressionBody && def.ReturnType == PrimType.Void)
                {
                    var ret = (ReturnInst)bodyCompilation.Method.Body!.EntryBlock.First;
                    ret.ReplaceWith(ret.Value!);
                }

                // Only close the block if the body did not already end it (for example with a throw or return).
                if (def.ReturnType == PrimType.Void && !IsTerminated(builder.Block))
                {
                    builder.Emit(new ReturnInst());
                }
            }

            def.ILBody = ILGenerator.GenerateCode(def.Body);
        }

        return await next.Invoke(context);
    }

    private static bool IsTerminated(BasicBlock block)
    {
        var last = block.Last;
        return last is ReturnInst or ThrowInst or BranchInst;
    }

    private void EmitParameterNullChecks(IRBuilder builder, FunctionDefinition node, Driver driver)
    {
        for (var i = 0; i < node.Signature.Parameters.Count(); i++)
        {
            var parameter = node.Signature.Parameters.Skip(i).First();

            if (!parameter.AssertNotNull)
            {
                continue;
            }

            // `ForkIf` takes the branch when the condition holds, so the check tests for null.
            var cmp = builder.CreateEq(builder.Method.Args[i], ConstNull.Create());
            var ctor = driver.KnownTypes.ArgumentNullExceptionType!.FindMethod(".ctor",
                new MethodSig(PrimType.Void, [new TypeSig(PrimType.String)]));

            builder.ForkIf(cmp, (irBuilder, _) => {
                var exception = irBuilder.CreateNewObj(ctor, ConstString.Create($"{parameter.Name} cannot be null"));
                irBuilder.Emit(new ThrowInst(exception));
            });
        }
    }
}