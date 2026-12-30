using Cilica.AsmIO;
using Cilica.CodeGen.Cil;
using Cilica.IR;
using Cilica.IR.Utils;
using Flo;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.TypeNames;
using Socordia.Compilation;
using SocordiaC.Compilation;
using SocordiaC.Compilation.Iterators;
using SocordiaC.Compilation.Listeners.Body;
using Socordia.CodeAnalysis.AST.Statements;
using SocordiaC.Compilation.Scoping;
using SocordiaC.Compilation.Scoping.Items;
using System.Reflection;

namespace SocordiaC.Stages;

public class CompileFunctionsStage : IHandler<Driver, Driver>
{
    public async Task<Driver> HandleAsync(Driver context, Func<Driver, Task<Driver>> next)
    {
        Mappings.FunctionNodes.Clear();
        foreach (var (mappedNode, mappedMethod) in Mappings.AllFunctions())
        {
            Mappings.FunctionNodes[mappedMethod] = mappedNode;
        }

        // Every signature is collected by now, so the functions that take a tree are known before the bodies.
        context.TreeCallees.UnionWith(Utils.TreeCalleeNames(Mappings.AllFunctions().Select(function => (MethodDesc)function.Item2)));

        foreach (var (node, def) in Mappings.AllFunctions())
        {
            // A copy of an `implement ... with` block compiles its body with `SELF` set to the type of that copy.
            Mappings.CurrentSelf = Mappings.SelfTypes.TryGetValue(def, out var copySelf) ? copySelf : null;

            if (node.HasModifier(Modifier.Async) && node.Body is not null
                && RuntimeAsync.TryGetResultType(def.ReturnType, out _))
            {
                def.ImplAttribs |= RuntimeAsync.AsyncMethodImpl;
            }

            // A signature without a body (an abstract member, or an extern function) has no IL to compile. An extern
            // function that was written with a body has no IR body either, because its error is already reported.
            if (node.Body is null || def.Body is null)
                continue;

            var iteratorAnalysis = IteratorAnalysis.Analyze(node, def);
            if (iteratorAnalysis.HasYield)
            {
                if (IteratorAnalysis.CanGenerate(node, def, iteratorAnalysis))
                {
                    IteratorGenerator.Generate(context, node, def, iteratorAnalysis.ReturnInfo!);
                }
                else
                {
                    EmitInvalidIteratorStub(def);
                }

                continue;
            }

            var builder = new IRBuilder(def.Body!.CreateBlock());

            var astParameters = node.Signature.Parameters.ToList();
            var firstParameter = def.Body.Args.Length - astParameters.Count;

            var scope = ((Scope)node.Root.Tag!).CreateChildScope();
            var capturedNames = node.Body is null
                ? new HashSet<string>()
                : LambdaCaptures.NamesReadByLambdas(node.Body, context.TreeCallees,
                    def.ReturnType is TypeSpec { Definition.Name: "Expression`1" });
            for (var i = 0; i < def.Body.Args.Length; i++)
            {
                var arg = def.Body.Args[i];
                var param = def.Params[i];
                var astParameter = i >= firstParameter && i - firstParameter < astParameters.Count
                    ? astParameters[i - firstParameter]
                    : null;
                var tags = astParameter is not null
                    ? TagChecks.TagsOf(astParameter.Type,
                        arg.ResultType is ByrefType byrefType ? byrefType.ElemType : arg.ResultType,
                        def.Definition.DeclaringType)
                    : [];
                var isMutable = astParameter?.IsMutable ?? false;

                List<string?>? elementNames = astParameter?.Type is TupleTypeName { ElementNames.Count: > 0 } tupleType
                    ? new List<string?>(tupleType.ElementNames)
                    : null;

                var parameter = new ParameterScopeItem
                {
                    Name = arg.Name, Arg = arg, Parameter = param, Tags = tags, IsMutable = isMutable,
                    ElementNames = elementNames
                };

                // A struct that is passed by value has no storage of its own in the callee: the argument is the value
                // itself, so a member write cannot reach it, and a member that takes a pointer (a property getter for
                // instance) rejects it. The value is copied into a local at entry, which provides the pointer. A
                // `mut` parameter is copied for the same reason: its writes go to the local, while a plain parameter
                // has no writable storage. An `out` parameter is a pointer already and keeps its argument.
                // A parameter that a lambda reads lives in a box, as a `let` variable does, so the lambda and the function
                // share it.
                if (node.Body is not null && !parameter.IsOut && capturedNames.Contains(arg.Name))
                {
                    scope.Add(CapturedBoxes.Declare(
                        new BodyCompilation(context, def, builder, scope) { CapturedNames = capturedNames },
                        arg.Name, arg.ResultType, arg, isMutable, tags, elementNames));
                    continue;
                }

                if (node.Body is not null && !parameter.IsOut
                    && (isMutable || arg.ResultType is TypeDefOrSpec { IsValueType: true }))
                {
                    var slot = def.Body.CreateVar(arg.ResultType, arg.Name);
                    builder.CreateStore(slot, arg);
                    scope.Add(new VariableScopeItem
                    {
                        Name = arg.Name, Slot = slot, IsMutable = isMutable, Tags = tags, ElementNames = elementNames
                    });
                    continue;
                }

                scope.Add(parameter);
            }

            // The fields of the declaring type are in scope, so a member can read and assign them by name. Inside a
            // generic type the fields are reached through the spec with its own parameters, which is what the field
            // tokens of the method body have to reference.
            var declaringType = def.Definition.DeclaringType;
            var fieldOwner = declaringType.GenericParams.Length > 0 ? declaringType.SelfType() : declaringType;
            foreach (var field in Utils.InstanceFieldsOf(fieldOwner))
            {
                if (field.IsStatic || !def.IsStatic)
                {
                    scope.Add(new FieldScopeItem { Name = field.Name, Field = field });
                }
            }

            EmitParameterNullChecks(builder, node, context);
            
            var (sourceName, sourceText) = DebugLocations.SourceOf(context, node);
            var bodyScope = scope.CreateChildScope();
            bodyScope.IsBlockScope = true;
            var bodyCompilation = new BodyCompilation(context, def, builder, bodyScope)
            {
                SourceName = sourceName,
                SourceText = sourceText,
                IsExpressionBody = node.IsExpressionBody,
                CapturedNames = capturedNames,
                RootScope = scope
            };

            if (def.IsConstructor)
            {
                EmitBaseConstructorCall(def, bodyCompilation, node as ConstructorDefinition);
            }

            EmitParameterTagChecks(bodyCompilation, node, astParameters, firstParameter);
            EmitParameterPatterns(bodyCompilation, astParameters);

            var effectiveReturnType = RuntimeAsync.EffectiveReturnType(def);

            if (!node.Body.HasChildren)
            {
                // A body-less function must still return a value matching its signature.
                builder.Emit(effectiveReturnType == PrimType.Void
                    ? new ReturnInst()
                    : new ReturnInst(builder.CreateDefaultOf(effectiveReturnType)));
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

                    if (!IsTerminated(builder.Block))
                    {
                        ScopeCleanup.EmitScope(bodyCompilation, bodyScope);
                    }
                }

                if (node.IsExpressionBody && effectiveReturnType == PrimType.Void)
                {
                    if (bodyCompilation.Method.Body!.EntryBlock.First is ReturnInst { Value: not null } ret)
                    {
                        ret.ReplaceWith(ret.Value);
                    }
                }

                // Only close the block if the body did not already end it (for example with a throw or return).
                if (effectiveReturnType == PrimType.Void && !IsTerminated(builder.Block))
                {
                    builder.Emit(new ReturnInst());
                }
            }

            // The sequence point builder turns each instruction's debug location into a sequence point and
            // attaches the method's debug symbols. Without it the locations are dropped and no PDB is written.
            var sequencePoints = DebugLocations.SequencePointsFor(context, def, sourceName, sourceText);

            // Cilica verifies the IR against the method's declared return type. Runtime-async methods return
            // Task/ValueTask in metadata, while their IL `ret` carries the awaited result (or nothing). Verify and
            // emit with the logical return type, then restore the metadata signature before the module is saved.
            var declaredReturn = def.ReturnParam.Sig;
            TypeDesc awaitedResult = PrimType.Void;
            var useLogicalReturn = RuntimeAsync.IsRuntimeAsync(def)
                                   && RuntimeAsync.TryGetResultType(def.ReturnType, out awaitedResult);
            if (useLogicalReturn)
            {
                def.ReturnParam.Sig = new TypeSig(awaitedResult);
            }

            try
            {
                def.ILBody = ILGenerator.GenerateCode(def.Body, sequencePoints);
            }
            finally
            {
                if (useLogicalReturn)
                {
                    def.ReturnParam.Sig = declaredReturn;
                }
            }

            sequencePoints?.BuildAndReplace();
        }

        Mappings.CurrentSelf = null;
        EmitGlobalInitializers(context);

        return await next.Invoke(context);
    }

    // Stores each global's value in a static constructor of its owning Globals type. Literals are constants from the
    // collection; other initializers are compiled here, once constructors and methods exist.
    private static void EmitGlobalInitializers(Driver context)
    {
        var types = new List<TypeDef>();
        // A generic type's literal static fields are read as their values (see the static field access), so the type
        // needs no initializer of its own, and the runtime cannot run one for the open definition.
        var nonGenericInitializers = context.GlobalInitializers
            .Where(item => item.Field.DeclaringType.GenericParams.Length == 0)
            .ToList();
        foreach (var (field, _) in nonGenericInitializers)
        {
            if (!types.Any(type => ReferenceEquals(type, field.DeclaringType)))
            {
                types.Add(field.DeclaringType);
            }
        }

        foreach (var (field, _) in context.GlobalInitializerNodes)
        {
            if (!types.Any(type => ReferenceEquals(type, field.DeclaringType)))
            {
                types.Add(field.DeclaringType);
            }
        }

        foreach (var type in types)
        {
            var cctor = type.CreateMethod(".cctor", new TypeSig(PrimType.Void), [],
                MethodAttributes.Static | MethodAttributes.SpecialName | MethodAttributes.RTSpecialName);
            cctor.AddCompilerGeneratedAttribute(context.Compilation);
            cctor.Body = new Cilica.IR.MethodBody(cctor);

            var builder = new IRBuilder(cctor.Body.CreateBlock());

            foreach (var (field, value) in context.GlobalInitializers
                         .Where(item => ReferenceEquals(item.Field.DeclaringType, type)))
            {
                // Static fields take no instance operand.
                builder.CreateFieldStore(field, null!, value);
            }

            var pending = context.GlobalInitializerNodes
                .Where(item => ReferenceEquals(item.Field.DeclaringType, type)).ToList();
            if (pending.Count > 0)
            {
                var firstNode = pending[0].Node;
                var scope = ((Scope)firstNode.Root.Tag!).CreateChildScope();
                foreach (var field in type.Fields.Where(field => field.IsStatic))
                {
                    scope.Add(new FieldScopeItem { Name = field.Name, Field = field });
                }

                var bodyCompilation = new BodyCompilation(context, cctor, builder, scope) { RootScope = scope };
                foreach (var (field, node) in pending)
                {
                    var value = Utils.CreateValue(node.Initializer, bodyCompilation, expected: field.Type);
                    if (value is Instruction { Block: null } instruction)
                    {
                        builder.Emit(instruction);
                    }

                    if (value.ResultType != field.Type)
                    {
                        if (!ImplicitTypeCastTable.CanAssignTo(value.ResultType, field.Type))
                        {
                            node.Initializer.AddError(
                                $"Type mismatch: declared '{field.Type.Name}' but value is '{value.ResultType.Name}'");
                            continue;
                        }

                        value = Utils.ConvertTo(value, field.Type, bodyCompilation);
                    }

                    TagChecks.Validate(value, TagChecks.TagsOf(node.Type, field.Type, type), field.Type,
                        node.Initializer, bodyCompilation, isParameter: false, field.Name, null);

                    builder.CreateFieldStore(field, null!, value);
                }
            }

            builder.Emit(new ReturnInst());
            cctor.ILBody = ILGenerator.GenerateCode(cctor.Body);
        }
    }

    private static bool IsTerminated(BasicBlock block)
    {
        var last = block.Last;
        return last is ReturnInst or ThrowInst or BranchInst;
    }

    // A constructor written in the source calls the constructor of its base class first, the way the runtime expects.
    // The base constructor with the same parameter count is used when it exists, so the arguments pass through.
    private static void EmitBaseConstructorCall(MethodDef def, BodyCompilation compilation,
        ConstructorDefinition? declared)
    {
        if (!def.IsConstructor || def.IsStatic || def.IsStaticConstructor)
        {
            return;
        }

        var declaring = def.Definition.DeclaringType;
        if (declaring.IsValueType || declaring.IsInterface || declaring.BaseType is not TypeDefOrSpec baseType
            || (baseType.Namespace == "System" && (baseType.Name == "Object" || baseType.Name == "ValueType")))
        {
            return;
        }

        var constructors = baseType.Methods.Where(method => method.IsConstructor && !method.IsStatic).ToList();
        if (constructors.Count == 0)
        {
            return;
        }

        // Arguments written in the class header decide which base constructor is called: their count plus the receiver.
        var written = declared?.BaseArguments ?? [];
        var wantedCount = written.Count > 0 ? written.Count + 1 : def.ParamSig.Count;
        var baseCtor = constructors.FirstOrDefault(method => method.ParamSig.Count == wantedCount)
                       ?? constructors.OrderBy(method => Math.Abs(method.ParamSig.Count - wantedCount))
                           .ThenBy(method => method.ParamSig.Count).First();

        var arguments = new List<Value> { def.Body.Args[0] };
        for (var index = 1; index < baseCtor.ParamSig.Count; index++)
        {
            var parameterType = baseCtor.ParamSig[index].Type;

            // The arguments written in the class header are evaluated as they are, so `class Audi : Car("Red")` passes
            // "Red" on. Otherwise the parameters of the constructor pass through.
            if (written.Count > 0)
            {
                var value = Utils.CreateValue(written[index - 1], compilation);
                arguments.Add(Utils.ConvertTo(value, parameterType, compilation));
                continue;
            }

            Value argument = index < def.Body.Args.Length
                             && ImplicitTypeCastTable.CanAssignTo(def.Body.Args[index].ResultType, parameterType)
                ? Utils.ConvertTo(def.Body.Args[index], parameterType, compilation)
                : compilation.Builder.CreateDefaultOf(parameterType);
            arguments.Add(argument);
        }

        compilation.Builder.CreateCall(baseCtor, [.. arguments]);
    }

    // `(x, y): Point` binds its names from the argument before the body runs. The argument is destructured by the same
    // `let (x, y)` lowering a statement uses, so a tuple and a type with `Deconstruct` behave the same in both forms.
    internal static void EmitParameterPatterns(BodyCompilation context, IReadOnlyList<ParameterDeclaration> astParameters)
    {
        foreach (var parameter in astParameters.Where(parameter => parameter.PatternNames.Count > 0))
        {
            var tree = parameter.PatternTree ?? new PatternNode(null, []);
            BindPatternLevel(context, parameter, tree, new Identifier(parameter.Name) { Span = parameter.Span });
        }
    }

    // Binds one level of a pattern from the value named `source`. Each part is either a name, bound from the element at its
    // position, or a nested group, which first takes its own element into a hidden name and is then bound from that name.
    private static void BindPatternLevel(BodyCompilation context, ParameterDeclaration parameter, PatternNode level,
        Identifier source)
    {
        var parts = level.Parts;
        var names = new List<Identifier>();
        var nested = new List<(PatternNode Part, Identifier Hidden)>();

        foreach (var part in parts)
        {
            if (part.IsLeaf)
            {
                names.Add(new Identifier(part.Name!) { Span = parameter.Span });
                continue;
            }

            // A hidden name keeps the group's element apart from the names of the body and the other parts.
            var hidden = new Identifier("__pattern_group_" + Guid.NewGuid().ToString("N")) { Span = parameter.Span };
            names.Add(hidden);
            nested.Add((part, hidden));
        }

        // The source is a fresh node: an AST node has one parent, and the source of this level is also used by its parent.
        var sourceNode = new Identifier(source.Name) { Span = parameter.Span };
        var declaration = new DeconstructionStatement(names, sourceNode, parameter.IsMutable) { Span = parameter.Span };
        BodyCompilation.ListenWithLocation(context, declaration);

        // A count mismatch is recorded on the declaration, which has no source position of its own. The message is
        // also put on the parameter, so the mistake is reported where the pattern is written.
        foreach (var error in declaration.Errors)
        {
            parameter.AddError(error.Text);
        }

        foreach (var (part, hidden) in nested)
        {
            BindPatternLevel(context, parameter, part, hidden);
        }
    }

    internal static void EmitParameterTagChecks(BodyCompilation context, FunctionDefinition node,
        IReadOnlyList<ParameterDeclaration> astParameters, int firstParameter)
    {
        var functionName = node.Signature.Name.Name;
        var body = context.Method.Body!;

        for (var index = 0; index < astParameters.Count && firstParameter + index < body.Args.Length; index++)
        {
            var parameter = astParameters[index];
            if (parameter.IsOut)
            {
                continue;
            }

            var arg = body.Args[firstParameter + index];
            var baseType = arg.ResultType is ByrefType byref ? byref.ElemType : arg.ResultType;
            var tags = TagChecks.TagsOf(parameter.Type, baseType, context.Method.Definition.DeclaringType);
            if (tags.Count == 0)
            {
                continue;
            }
            foreach (var tag in tags)
            {
                if (!TagRules.Allows(tag, baseType, context.Method.Definition.DeclaringType))
                {
                    continue;
                }

                TagChecks.EmitRuntimeCheck(context.Builder, arg, baseType, tag, isParameter: true,
                    parameter.Name, functionName, context);
            }
        }
    }

    internal static void EmitParameterNullChecks(IRBuilder builder, FunctionDefinition node, Driver driver)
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

    // An iterator that was rejected by LanguageFeatureStage still needs a valid body so verification reports only
    // the real diagnostic instead of a missing implementation.
    private static void EmitInvalidIteratorStub(MethodDef def)
    {
        var builder = new IRBuilder(def.Body!.CreateBlock());
        var returnType = RuntimeAsync.EffectiveReturnType(def);
        builder.Emit(returnType == PrimType.Void
            ? new ReturnInst()
            : new ReturnInst(builder.CreateDefaultOf(returnType)));

        var declaredReturn = def.ReturnParam.Sig;
        TypeDesc awaitedResult = PrimType.Void;
        var useLogicalReturn = RuntimeAsync.IsRuntimeAsync(def)
                               && RuntimeAsync.TryGetResultType(def.ReturnType, out awaitedResult);
        if (useLogicalReturn)
        {
            def.ReturnParam.Sig = new TypeSig(awaitedResult);
        }

        try
        {
            def.ILBody = ILGenerator.GenerateCode(def.Body);
        }
        finally
        {
            if (useLogicalReturn)
            {
                def.ReturnParam.Sig = declaredReturn;
            }
        }
    }
}