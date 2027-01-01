using Cilica.AsmIO;
using Cilica.CodeGen.Cil;
using Cilica.IR;
using Cilica.IR.Utils;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Literals;
using Socordia.CodeAnalysis.AST.Patterns;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.AST.TypeNames;
using Socordia.Compilation;
using Socordia.Semantics.Types;
using SocordiaC.Compilation.Listeners.Body;
using SocordiaC.Compilation.Scoping;
using SocordiaC.Compilation.Scoping.Items;
using System.Reflection;

namespace SocordiaC.Compilation;

public static partial class Utils
{
    private readonly record struct MatchSubject(LocalSlot Slot, TypeDesc Type);

    private readonly record struct PropertyAccessor(FieldDesc? Field, MethodDesc? Getter, bool IsExtension, TypeDesc Type);

    private static Value CreateMatchExpression(MatchExpression match, BodyCompilation compilation, TypeDesc? expected)
    {
        var subject = SnapshotSubject(match.Subject, compilation);
        if (subject is null)
        {
            return new Undef(PrimType.Void);
        }

        if (match.Arms.Count == 0)
        {
            match.AddError("A match expression needs at least one arm");
            return new Undef(PrimType.Void);
        }

        var resultType = expected ?? ProbeMatchResultType(match, subject.Value, compilation);
        if (resultType is null)
        {
            match.AddError("The type of this match expression is not known; write the type where it is used");
            return new Undef(PrimType.Void);
        }

        var value = LowerMatch(subject.Value, match.Arms, compilation, resultType, match, true);
        return value;
    }

    public static void CompileMatchStatement(MatchStatement match, BodyCompilation compilation)
    {
        var subject = SnapshotSubject(match.Subject, compilation);
        if (subject is null)
        {
            return;
        }

        LowerMatch(subject.Value, match.Cases, compilation, null, match, false);
    }

    private static Value CreateIsPatternExpression(IsPatternExpression node, BodyCompilation compilation)
    {
        if (!compilation.AllowPatternBindings && HasPatternBindings(node.Pattern))
        {
            node.Pattern.AddError("A pattern binding can only be used in the condition of an if statement");
        }

        var subject = SnapshotSubject(node.Subject, compilation);
        if (subject is null)
        {
            return new Undef(PrimType.Void);
        }

        var resultSlot = compilation.Method.Body!.CreateVar(PrimType.Bool, GenerateIdentifier());
        var pass = NewBlock(compilation, "is_match");
        var fail = NewBlock(compilation, "is_no_match");
        var join = NewBlock(compilation, "is_end");

        LowerPattern(node.Pattern, subject.Value, pass, fail, compilation);

        compilation.Builder.SetPosition(pass);
        compilation.Builder.CreateStore(resultSlot, ConstInt.Create(PrimType.Bool, 1));
        BranchTo(compilation, join);

        compilation.Builder.SetPosition(fail);
        compilation.Builder.CreateStore(resultSlot, ConstInt.Create(PrimType.Bool, 0));
        BranchTo(compilation, join);

        compilation.Builder.SetPosition(join);
        return LoadSubject(new MatchSubject(resultSlot, PrimType.Bool), compilation);
    }

    private static bool HasPatternBindings(Pattern pattern) => pattern switch
    {
        BindingPattern => true,
        TypePattern typePattern => typePattern.Binding is not null,
        TuplePattern tuplePattern => tuplePattern.Elements.Any(HasPatternBindings),
        PositionalPattern positionalPattern => positionalPattern.Elements.Any(HasPatternBindings),
        PropertyPattern propertyPattern => propertyPattern.Subpatterns.Any(subpattern => HasPatternBindings(subpattern.Pattern)),
        _ => false
    };

    private static MatchSubject? SnapshotSubject(AstNode subjectNode, BodyCompilation compilation)
    {
        var subjectValue = Emitted(CreateValue(subjectNode, compilation), compilation);
        if (subjectValue is Undef || IsVoid(subjectValue.ResultType))
        {
            return null;
        }

        var slot = compilation.Method.Body!.CreateVar(subjectValue.ResultType, GenerateIdentifier());
        compilation.Builder.CreateStore(slot, subjectValue);
        return new MatchSubject(slot, subjectValue.ResultType);
    }

    private static TypeDesc? ProbeMatchResultType(MatchExpression match, MatchSubject subject,
        BodyCompilation compilation)
    {
        var first = match.Arms[0];
        var probe = NewBlock(compilation, "match_probe");
        var probeScope = compilation.Scope.CreateChildScope();
        var probeCompilation = compilation with
        {
            Builder = new IRBuilder(probe),
            Scope = probeScope
        };

        var bindings = new Dictionary<string, TypeDesc>();
        CollectPatternBindings(first.Pattern, subject.Type, probeCompilation, bindings);
        foreach (var binding in bindings)
        {
            var type = binding.Value is null || IsVoid(binding.Value)
                ? compilation.Driver.Compilation.Module.Resolver.SysTypes.Object
                : binding.Value;
            var slot = compilation.Method.Body!.CreateVar(type, binding.Key);
            probeScope.Add(new VariableScopeItem
            {
                Slot = slot,
                Name = binding.Key,
                IsMutable = false
            });
        }

        var result = CreateValue(first.Body, probeCompilation);
        var returnType = RuntimeAsync.EffectiveReturnType(compilation.Method);
        probeCompilation.Builder.Emit(returnType == PrimType.Void
            ? new ReturnInst()
            : new ReturnInst(probeCompilation.Builder.CreateDefaultOf(returnType)));
        return result.ResultType;
    }

    private static Value LowerMatch(MatchSubject subject, IReadOnlyList<MatchArm> arms, BodyCompilation compilation,
        TypeDesc? resultType, AstNode matchNode, bool isExpression)
    {
        CheckExhaustive(arms, subject.Type, matchNode, compilation);

        var hasResult = isExpression && resultType is not null && !IsVoid(resultType);
        var resultSlot = hasResult
            ? compilation.Method.Body!.CreateVar(resultType!, GenerateIdentifier())
            : null;

        var armBlocks = new List<BasicBlock>(arms.Count);
        for (var i = 0; i < arms.Count; i++)
        {
            armBlocks.Add(NewBlock(compilation, $"match_arm_{i}"));
        }

        var noMatch = NewBlock(compilation, "match_no_case");
        var join = NewBlock(compilation, "match_end");

        var entry = compilation.Builder.Block;
        if (!BodyCompilation.IsTerminated(entry))
        {
            entry.SetBranch(new BranchInst(arms.Count == 0 ? noMatch : armBlocks[0]));
        }

        var fallsThrough = false;
        for (var i = 0; i < arms.Count; i++)
        {
            var arm = arms[i];
            var testBlock = armBlocks[i];
            var fail = i + 1 < arms.Count ? armBlocks[i + 1] : noMatch;

            compilation.Builder.SetPosition(testBlock);
            var armScope = compilation.Scope.CreateChildScope();
            armScope.IsBlockScope = true;
            var armContext = compilation with { Scope = armScope };

            var bodyBlock = NewBlock(compilation, "match_body");
            BasicBlock? guardBlock = null;
            BasicBlock? guardFail = null;
            var passTarget = bodyBlock;
            if (arm.HasGuard)
            {
                guardBlock = NewBlock(compilation, "match_guard");
                guardFail = NewBlock(compilation, "match_guard_fail");
                passTarget = guardBlock;
            }

            LowerPattern(arm.Pattern, subject, passTarget, fail, armContext, arm.IsDefault);

            if (guardBlock is not null)
            {
                compilation.Builder.SetPosition(guardBlock);
                var guardValue = Emitted(CreateValue(arm.Guard!, armContext), armContext);
                guardValue.EnsureType<bool>(arm.Guard!);
                if (guardValue is Undef || !IsBoolType(guardValue.ResultType))
                {
                    BranchTo(armContext, guardFail!);
                }
                else
                {
                    BranchOn(Emitted(guardValue, armContext), bodyBlock, guardFail!, armContext);
                }

                compilation.Builder.SetPosition(guardFail!);
                ScopeCleanup.EmitScope(armContext, armScope);
                BranchTo(armContext, fail);
            }

            compilation.Builder.SetPosition(bodyBlock);
            if (isExpression)
            {
                var bodyValue = Emitted(CreateValue(arm.Body, armContext, expected: resultType), armContext);
                if (resultSlot is not null)
                {
                    if (bodyValue is Undef || IsVoid(bodyValue.ResultType))
                    {
                        var fallback = Emitted(armContext.Builder.CreateDefaultOf(resultType!), armContext);
                        armContext.Builder.CreateStore(resultSlot, fallback);
                    }
                    else
                    {
                        armContext.Builder.CreateStore(resultSlot,
                            ConvertTo(bodyValue, resultType!, armContext));
                    }
                }

                if (!BodyCompilation.IsTerminated(armContext.Builder.Block))
                {
                    ScopeCleanup.EmitScope(armContext, armScope);
                    BranchTo(armContext, join);
                    fallsThrough = true;
                }
            }
            else
            {
                BodyCompilation.ListenWithLocation(armContext, arm.Body);
                if (!BodyCompilation.IsTerminated(armContext.Builder.Block))
                {
                    ScopeCleanup.EmitScope(armContext, armScope);
                    BranchTo(armContext, join);
                    fallsThrough = true;
                }
            }
        }

        compilation.Builder.SetPosition(noMatch);
        if (resultSlot is not null)
        {
            var fallback = Emitted(compilation.Builder.CreateDefaultOf(resultType!), compilation);
            compilation.Builder.CreateStore(resultSlot, fallback);
        }
        BranchTo(compilation, join);

        compilation.Builder.SetPosition(join);
        if (isExpression && resultSlot is not null)
        {
            return LoadSubject(new MatchSubject(resultSlot, resultType!), compilation);
        }

        // Every arm ended its block, so the block after the match is only reachable from the no-match fallback.
        // It still needs a terminator when the match is the last statement of the function.
        if (!fallsThrough)
        {
            var returnType = RuntimeAsync.EffectiveReturnType(compilation.Method);
            compilation.Builder.Emit(returnType == PrimType.Void
                ? new ReturnInst()
                : new ReturnInst(compilation.Builder.CreateDefaultOf(returnType)));
        }
        return new Undef(PrimType.Void);
    }

    private static void LowerPattern(Pattern pattern, MatchSubject subject, BasicBlock pass, BasicBlock fail,
        BodyCompilation compilation, bool isDefault = false)
    {
        if (isDefault || pattern is DiscardPattern)
        {
            BranchTo(compilation, pass);
            return;
        }

        switch (pattern)
        {
            case BindingPattern binding:
                DeclareBinding(compilation, binding.Name, subject.Type, LoadSubject(subject, compilation));
                BranchTo(compilation, pass);
                return;
            case TypePattern typePattern:
                LowerTypePattern(typePattern, subject, pass, fail, compilation);
                return;
            case ConstantPattern constantPattern:
                LowerConstantPattern(constantPattern, subject, pass, fail, compilation);
                return;
            case NamePattern namePattern:
                LowerNamePattern(namePattern, subject, pass, fail, compilation);
                return;
            case RangePattern rangePattern:
                LowerRangePattern(rangePattern, subject, pass, fail, compilation);
                return;
            case EmptyPattern emptyPattern:
                LowerEmptyPattern(emptyPattern, subject, pass, fail, compilation);
                return;
            case TuplePattern tuplePattern:
                LowerTuplePattern(tuplePattern, subject, pass, fail, compilation);
                return;
            case PositionalPattern positionalPattern:
                LowerPositionalPattern(positionalPattern, subject, pass, fail, compilation);
                return;
            case PropertyPattern propertyPattern:
                LowerPropertyPattern(propertyPattern, subject, pass, fail, compilation);
                return;
            default:
                pattern.AddError("This pattern is not supported");
                BranchTo(compilation, fail);
                return;
        }
    }

    private static void LowerTypePattern(TypePattern pattern, MatchSubject subject, BasicBlock pass, BasicBlock fail,
        BodyCompilation compilation)
    {
        var target = ResolvePatternType(pattern.Type, pattern, compilation);
        if (target is null)
        {
            BranchTo(compilation, fail);
            return;
        }

        var narrowed = ApplyTypeTest(subject, target, fail, compilation, pattern);
        if (pattern.Binding is { } binding)
        {
            DeclareBinding(compilation, binding, narrowed.Type, LoadSubject(narrowed, compilation));
        }

        BranchTo(compilation, pass);
    }

    private static void LowerNamePattern(NamePattern pattern, MatchSubject subject, BasicBlock pass, BasicBlock fail,
        BodyCompilation compilation)
    {
        var target = TryResolveType(pattern.Name, compilation);
        if (target is not null)
        {
            ApplyTypeTest(subject, target, fail, compilation, pattern);
            BranchTo(compilation, pass);
            return;
        }

        if (subject.Type is TypeDef { IsEnum: true } enumDef)
        {
            var name = NameText(pattern.Name);
            var member = enumDef.Fields.FirstOrDefault(field =>
                field.IsStatic && field.Name != "value__" && field.Name == name);
            if (member is not null)
            {
                var left = LoadSubject(subject, compilation);
                var right = Emitted(BuildEnumConstant(enumDef, member, compilation), compilation);
                var condition = Emitted(compilation.Builder.CreateEq(left, right), compilation);
                BranchOn(condition, pass, fail, compilation);
                return;
            }
        }

        pattern.AddError($"Type '{pattern.Name}' not found");
        BranchTo(compilation, fail);
    }

    private static void LowerConstantPattern(ConstantPattern pattern, MatchSubject subject, BasicBlock pass,
        BasicBlock fail, BodyCompilation compilation)
    {
        if (pattern.Value is NoneLiteral)
        {
            if (!IsReference(subject.Type))
            {
                pattern.AddError($"A none pattern cannot match a value of type '{subject.Type.Name}'");
                BranchTo(compilation, fail);
                return;
            }

            var noneCondition = Emitted(
                compilation.Builder.CreateEq(LoadSubject(subject, compilation), ConstNull.Create()), compilation);
            BranchOn(noneCondition, pass, fail, compilation);
            return;
        }

        var constant = Emitted(CreateValue(pattern.Value, compilation), compilation);
        if (constant is Undef || IsVoid(constant.ResultType))
        {
            BranchTo(compilation, fail);
            return;
        }

        var constantType = constant.ResultType;
        var subjectType = subject.Type;

        if (constantType == subjectType)
        {
            LowerConstantComparison(pattern, subject, constant, pass, fail, compilation);
            return;
        }

        if (IsNumericPrimitive(constantType) && IsNumericPrimitive(subjectType))
        {
            var coerced = CoerceNumeric(constant, (PrimType)subjectType, compilation);
            if (coerced is null)
            {
                pattern.AddError($"A constant of type '{constantType.Name}' cannot be matched against '{subjectType.Name}'");
                BranchTo(compilation, fail);
                return;
            }

            LowerConstantComparison(pattern, subject, coerced, pass, fail, compilation);
            return;
        }

        if (TypeCovers(constantType, subjectType))
        {
            var narrowed = ApplyTypeTest(subject, constantType, fail, compilation, pattern);
            LowerConstantComparison(pattern, narrowed, constant, pass, fail, compilation);
            return;
        }

        pattern.AddError($"A constant of type '{constantType.Name}' cannot be matched against '{subjectType.Name}'");
        BranchTo(compilation, fail);
    }

    private static void LowerConstantComparison(ConstantPattern pattern, MatchSubject subject, Value constant,
        BasicBlock pass, BasicBlock fail, BodyCompilation compilation)
    {
        if (subject.Type == PrimType.String && constant.ResultType == PrimType.String)
        {
            var left = LoadSubject(subject, compilation);
            var equals = compilation.Driver.Compilation.Module.Resolver.FindMethod("System.String::Equals",
                [left, constant]);
            var stringCondition = Emitted(compilation.Builder.CreateCall(equals, left, constant), compilation);
            BranchOn(stringCondition, pass, fail, compilation);
            return;
        }

        if (subject.Type is TypeDefOrSpec { IsValueType: true } and not TypeDef { IsEnum: true })
        {
            pattern.AddError($"A constant of type '{constant.ResultType.Name}' cannot be matched against '{subject.Type.Name}'");
            BranchTo(compilation, fail);
            return;
        }

        var condition = Emitted(compilation.Builder.CreateEq(LoadSubject(subject, compilation), constant), compilation);
        BranchOn(condition, pass, fail, compilation);
    }

    private static void LowerEmptyPattern(EmptyPattern pattern, MatchSubject subject, BasicBlock pass, BasicBlock fail,
        BodyCompilation compilation)
    {
        if (subject.Type != PrimType.String)
        {
            pattern.AddError($"An empty pattern cannot match a value of type '{subject.Type.Name}'");
            BranchTo(compilation, fail);
            return;
        }

        var value = LoadSubject(subject, compilation);
        var isNullOrEmpty = Emitted(TagChecks.CallStringIsNullOrEmpty(compilation.Builder, value, compilation),
            compilation);
        BranchOn(isNullOrEmpty, pass, fail, compilation);
    }

    private static void LowerRangePattern(RangePattern pattern, MatchSubject subject, BasicBlock pass, BasicBlock fail,
        BodyCompilation compilation)
    {
        if (subject.Type is not PrimType prim || !IsNumericPrimitive(prim))
        {
            pattern.AddError($"A range pattern cannot be used on '{subject.Type.Name}'");
            BranchTo(compilation, fail);
            return;
        }

        Value? start = null;
        if (pattern.HasStart)
        {
            start = Emitted(CreateValue(pattern.Start!, compilation), compilation);
            if (start is Undef || IsVoid(start.ResultType))
            {
                BranchTo(compilation, fail);
                return;
            }

            var coerced = CoerceNumeric(start, prim, compilation);
            if (coerced is null)
            {
                pattern.Start!.AddError("A range bound must be a number");
                BranchTo(compilation, fail);
                return;
            }

            start = coerced;
        }

        Value? end = null;
        if (pattern.HasEnd)
        {
            end = Emitted(CreateValue(pattern.End!, compilation), compilation);
            if (end is Undef || IsVoid(end.ResultType))
            {
                BranchTo(compilation, fail);
                return;
            }

            var coerced = CoerceNumeric(end, prim, compilation);
            if (coerced is null)
            {
                pattern.End!.AddError("A range bound must be a number");
                BranchTo(compilation, fail);
                return;
            }

            end = coerced;
        }

        var value = LoadSubject(subject, compilation);
        var floating = IsFloatingPrimitive(prim);
        var unsigned = IsUnsignedPrimitive(prim);
        Value? condition = null;
        if (start is not null)
        {
            var op = floating ? CompareOp.FOge : unsigned ? CompareOp.Uge : CompareOp.Sge;
            condition = Emitted(compilation.Builder.CreateCmp(op, value, start), compilation);
        }

        if (end is not null)
        {
            var op = pattern.ExclusiveEnd
                ? floating ? CompareOp.FOlt : unsigned ? CompareOp.Ult : CompareOp.Slt
                : floating ? CompareOp.FOle : unsigned ? CompareOp.Ule : CompareOp.Sle;
            var endCondition = Emitted(compilation.Builder.CreateCmp(op, value, end), compilation);
            condition = condition is null
                ? endCondition
                : Emitted(compilation.Builder.CreateAnd(condition, endCondition), compilation);
        }

        if (condition is null)
        {
            BranchTo(compilation, pass);
            return;
        }

        BranchOn(condition, pass, fail, compilation);
    }

    private static void LowerTuplePattern(TuplePattern pattern, MatchSubject subject, BasicBlock pass, BasicBlock fail,
        BodyCompilation compilation)
    {
        var arity = TupleArity(subject.Type);
        var elements = pattern.Elements;
        if (arity is null)
        {
            pattern.AddError($"A tuple pattern cannot match a value of type '{subject.Type.Name}'");
            BranchTo(compilation, fail);
            return;
        }

        if (arity != elements.Count)
        {
            pattern.AddError($"A tuple pattern with {elements.Count} elements cannot match a tuple with {arity} elements");
            BranchTo(compilation, fail);
            return;
        }

        if (elements.Count == 0)
        {
            BranchTo(compilation, pass);
            return;
        }

        for (var i = 0; i < elements.Count; i++)
        {
            if (!TryFindTupleMember(subject.Type, i + 1, out var field, out var getter, out var memberType))
            {
                pattern.AddError($"A tuple pattern cannot match '{subject.Type.Name}'");
                BranchTo(compilation, fail);
                return;
            }

            var elementSubject = ReadMember(subject, field, getter, false, memberType, compilation);
            var next = i == elements.Count - 1 ? pass : NewBlock(compilation, "match_tuple");
            LowerPattern(elements[i], elementSubject, next, fail, compilation);
            if (next != pass)
            {
                compilation.Builder.SetPosition(next);
            }
        }
    }

    private static void LowerPositionalPattern(PositionalPattern pattern, MatchSubject subject, BasicBlock pass,
        BasicBlock fail, BodyCompilation compilation)
    {
        var target = ResolvePatternType(pattern.Type, pattern, compilation);
        if (target is null)
        {
            BranchTo(compilation, fail);
            return;
        }

        var narrowed = ApplyTypeTest(subject, target, fail, compilation, pattern);
        var elements = pattern.Elements;
        if (elements.Count == 0)
        {
            BranchTo(compilation, pass);
            return;
        }

        var type = NormalizeType(narrowed.Type, compilation);
        if (type is not null)
        {
            var method = FindDeconstruct(type, elements.Count);
            if (method is null)
            {
                var extension = FindExtensionDeconstruct(type, elements.Count, pattern);
                if (extension is not null)
                {
                    var outSlots = new List<LocalSlot>();
                    var outTypes = new List<TypeDesc>();
                    var targets = new List<Value>();
                    foreach (var parameter in extension.ParamSig.Skip(1))
                    {
                        if (parameter.Type is not ByrefType byref)
                        {
                            continue;
                        }

                        var slot = compilation.Method.Body!.CreateVar(byref.ElemType, GenerateIdentifier());
                        targets.Add(Emitted(compilation.Builder.CreateLoad(slot), compilation));
                        outSlots.Add(slot);
                        outTypes.Add(byref.ElemType);
                    }

                    var receiver = LoadSubject(narrowed, compilation);
                    var converted = ConvertArguments(extension, [receiver, .. targets], 0, compilation);
                    Emitted(compilation.Builder.CreateCall(extension, converted), compilation);
                    LowerElementChain(elements, outSlots, outTypes, pass, fail, compilation);
                    return;
                }
            }
            else
            {
                var outSlots = new List<LocalSlot>();
                var outTypes = new List<TypeDesc>();
                var targets = new List<Value>();
                foreach (var parameter in method.ParamSig.Skip(1))
                {
                    if (parameter.Type is not ByrefType byref)
                    {
                        continue;
                    }

                    var slot = compilation.Method.Body!.CreateVar(byref.ElemType, GenerateIdentifier());
                    targets.Add(Emitted(compilation.Builder.CreateLoad(slot), compilation));
                    outSlots.Add(slot);
                    outTypes.Add(byref.ElemType);
                }

                var receiver = InstanceReceiver(narrowed, compilation);
                var args = ConvertArguments(method, targets.ToArray(), 1, compilation).ToArray();
                var dispatched = narrowed.Type.IsInterface
                    || (!narrowed.Type.IsValueType && method.Attribs.HasFlag(MethodAttributes.Virtual));
                var call = dispatched
                    ? compilation.Builder.CreateCallVirt(method, [receiver, .. args])
                    : compilation.Builder.CreateCall(method, [receiver, .. args]);
                Emitted(call, compilation);
                LowerElementChain(elements, outSlots, outTypes, pass, fail, compilation);
                return;
            }
        }

        if (IsScalar(narrowed.Type))
        {
            LowerElementChain(elements, Enumerable.Repeat(narrowed, elements.Count).ToList(), pass, fail, compilation);
            return;
        }

        pattern.AddError($"'{narrowed.Type.Name}' has no Deconstruct with {elements.Count} out parameters; include the Deconstruct mixin");
        BranchTo(compilation, fail);
    }

    private static void LowerElementChain(IReadOnlyList<Pattern> elements, IReadOnlyList<MatchSubject> subjects,
        BasicBlock pass, BasicBlock fail, BodyCompilation compilation)
    {
        for (var i = 0; i < elements.Count; i++)
        {
            var next = i == elements.Count - 1 ? pass : NewBlock(compilation, "match_element");
            LowerPattern(elements[i], subjects[i], next, fail, compilation);
            if (next != pass)
            {
                compilation.Builder.SetPosition(next);
            }
        }
    }

    private static void LowerElementChain(IReadOnlyList<Pattern> elements, IReadOnlyList<LocalSlot> slots,
        IReadOnlyList<TypeDesc> types, BasicBlock pass, BasicBlock fail, BodyCompilation compilation) =>
        LowerElementChain(elements, slots.Select((slot, i) => new MatchSubject(slot, types[i])).ToList(), pass, fail,
            compilation);

    private static void LowerPropertyPattern(PropertyPattern pattern, MatchSubject subject, BasicBlock pass,
        BasicBlock fail, BodyCompilation compilation)
    {
        var current = subject;
        if (pattern.HasType)
        {
            var target = ResolvePatternType(pattern.Type!, pattern, compilation);
            if (target is null)
            {
                BranchTo(compilation, fail);
                return;
            }

            current = ApplyTypeTest(subject, target, fail, compilation, pattern);
        }

        var subpatterns = pattern.Subpatterns;
        if (subpatterns.Count == 0)
        {
            BranchTo(compilation, pass);
            return;
        }

        for (var i = 0; i < subpatterns.Count; i++)
        {
            var subpattern = subpatterns[i];
            var member = FindPropertyAccessor(current.Type, subpattern.Name.Name, subpattern);
            if (member is null)
            {
                subpattern.AddError($"Type '{current.Type.Name}' has no member '{subpattern.Name.Name}'");
                BranchTo(compilation, fail);
                return;
            }

            var memberSubject = ReadMember(current, member.Value.Field, member.Value.Getter, member.Value.IsExtension,
                member.Value.Type, compilation);
            var next = i == subpatterns.Count - 1 ? pass : NewBlock(compilation, "match_property");
            LowerPattern(subpattern.Pattern, memberSubject, next, fail, compilation);
            if (next != pass)
            {
                compilation.Builder.SetPosition(next);
            }
        }
    }

    private static MatchSubject ApplyTypeTest(MatchSubject subject, TypeDesc target, BasicBlock fail,
        BodyCompilation compilation, Pattern pattern)
    {
        if (subject.Type == target)
        {
            // A null reference is not an instance of its own type, so it fails the pattern like any other mismatch.
            if (IsReference(Mutability.UnwrapType(subject.Type)))
            {
                var notNull = NewBlock(compilation, "match_not_null");
                var hasValue = Emitted(
                    compilation.Builder.CreateNe(LoadSubject(subject, compilation), ConstNull.Create()), compilation);
                BranchOn(hasValue, notNull, fail, compilation);
                compilation.Builder.SetPosition(notNull);
            }

            return subject;
        }

        // A method of a union receives `self` by reference, so the subject can be a byref to the union. It holds its
        // payload the same way as a value, so the byref is looked through first.
        var subjectType = Mutability.UnwrapType(subject.Type);

        Value source;
        if (subjectType is TypeDef union
            && IsTaggedUnion(union)
            && !TypeCovers(subjectType, target)
            && UnionVariants(union).Any(variant => TypeCovers(variant, target)))
        {
            source = LoadUnionPayload(subject, union, compilation);
        }
        // A specialization of a generic union, such as `Maybe<i32>`, holds its payload the same way. Its case types are
        // the substituted ones, so `Payload<i32>` is found in `Maybe<i32>`.
        else if (subjectType is TypeSpec specialized
            && IsTaggedUnion(specialized.Definition)
            && !TypeCovers(subjectType, target)
            && DeclaredUnionRules.CaseTypesOf(specialized).Any(variant => TypeCovers(variant, target)))
        {
            source = LoadUnionPayload(subject, specialized.Definition, compilation);
        }
        else if (IsReference(subject.Type))
        {
            source = LoadSubject(subject, compilation);
        }
        else
        {
            source = ConvertTo(LoadSubject(subject, compilation),
                compilation.Driver.Compilation.Module.Resolver.SysTypes.Object, compilation);
        }

        var asInstance = Emitted(compilation.Builder.CreateAsInstance(target, source), compilation);
        var condition = Emitted(compilation.Builder.CreateNe(asInstance, ConstNull.Create()), compilation);
        var matched = NewBlock(compilation, "match_type");
        BranchOn(condition, matched, fail, compilation);
        compilation.Builder.SetPosition(matched);

        var value = asInstance.ResultType == target
            ? asInstance
            : Emitted(compilation.Builder.CreateUnboxObj(target, asInstance), compilation);
        var slot = compilation.Method.Body!.CreateVar(target, GenerateIdentifier());
        compilation.Builder.CreateStore(slot, value);
        return new MatchSubject(slot, target);
    }

    // Whether the subject is a tagged union that holds the target as one of its cases, so a cast to the target reads the
    // payload. A subject that already is the target, or one the union does not cover, is not a union case.
    internal static bool IsUnionCase(TypeDesc subjectType, TypeDesc target, BodyCompilation compilation)
    {
        if (subjectType == target)
        {
            return false;
        }

        // The cases are compared by identity, not by assignability: a union is assignable to its own case, which is the
        // opposite question from whether the union holds that case.
        if (subjectType is TypeDef union && IsTaggedUnion(union))
        {
            return UnionVariants(union).Any(variant => variant == target);
        }

        return subjectType is TypeSpec specialized && IsTaggedUnion(specialized.Definition)
            && DeclaredUnionRules.CaseTypesOf(specialized).Any(variant => variant == target);
    }

    // The payload of a union value, for a cast that names one of its cases: `self as Some<T>` reads the case the union
    // holds, not the union itself. The value is stored in a slot, so the payload loader can take it as a subject.
    internal static Value UnionPayloadOf(Value value, TypeDesc type, BodyCompilation compilation)
    {
        var slot = compilation.Method.Body!.CreateVar(type, GenerateIdentifier());
        compilation.Builder.CreateStore(slot, value);
        var subject = new MatchSubject(slot, type);

        return Mutability.UnwrapType(type) is TypeSpec specialized
            ? LoadUnionPayload(subject, specialized.Definition, compilation)
            : LoadUnionPayload(subject, (TypeDef)Mutability.UnwrapType(type), compilation);
    }

    private static Value LoadUnionPayload(MatchSubject subject, TypeDef union, BodyCompilation compilation)
    {
        // The getter of the definition is open, so a specialization calls its own getter. The field is private, and only
        // the public getter may read it from outside the union.
        IEnumerable<MethodDesc> members = Mutability.UnwrapType(subject.Type) is TypeSpec specialized
            ? specialized.Methods
            : union.Methods;
        var getter = members.FirstOrDefault(method =>
            method.Name == "get_Value" && !method.IsStatic && !method.IsConstructor && method.ParamSig.Count == 1);
        if (getter is not null)
        {
            var receiver = InstanceReceiver(subject, compilation);
            var dispatched = union.IsInterface
                || (!union.IsValueType && getter.Attribs.HasFlag(MethodAttributes.Virtual));
            var call = dispatched
                ? compilation.Builder.CreateCallVirt(getter, [receiver])
                : compilation.Builder.CreateCall(getter, [receiver]);
            return Emitted(call, compilation);
        }

        var field = FindFieldInHierarchy(union, "<Value>k__BackingField");
        if (field is not null)
        {
            var receiver = InstanceReceiver(subject, compilation);
            return Emitted(compilation.Builder.CreateFieldLoad(field, receiver), compilation);
        }

        return ConvertTo(LoadSubject(subject, compilation),
            compilation.Driver.Compilation.Module.Resolver.SysTypes.Object, compilation);
    }

    private static MatchSubject ReadMember(MatchSubject subject, FieldDesc? field, MethodDesc? getter,
        bool isExtension, TypeDesc memberType, BodyCompilation compilation)
    {
        Value value;
        if (field is not null)
        {
            var receiver = InstanceReceiver(subject, compilation);
            value = Emitted(compilation.Builder.CreateFieldLoad(field, receiver), compilation);
        }
        else if (isExtension)
        {
            var loaded = LoadSubject(subject, compilation);
            var converted = ConvertArguments(getter!, [loaded], 0, compilation);
            value = Emitted(compilation.Builder.CreateCall(getter!, converted), compilation);
        }
        else
        {
            var receiver = InstanceReceiver(subject, compilation);
            var dispatched = subject.Type.IsInterface
                || (!subject.Type.IsValueType && getter!.Attribs.HasFlag(MethodAttributes.Virtual));
            var call = dispatched
                ? compilation.Builder.CreateCallVirt(getter!, [receiver])
                : compilation.Builder.CreateCall(getter!, [receiver]);
            value = Emitted(call, compilation);
        }

        var valueType = value.ResultType == memberType ? memberType : value.ResultType;
        var slot = compilation.Method.Body!.CreateVar(valueType, GenerateIdentifier());
        compilation.Builder.CreateStore(slot, value);
        return new MatchSubject(slot, valueType);
    }

    private static void DeclareBinding(BodyCompilation compilation, Identifier identifier, TypeDesc type, Value value)
    {
        var item = CapturedBoxes.Declare(compilation, identifier.Name, type, value, isMutable: false);
        if (!compilation.Scope.Add(item))
        {
            identifier.AddError($"The name '{identifier.Name}' is already declared");
        }
    }

    private static void BranchTo(BodyCompilation compilation, BasicBlock target)
    {
        var block = compilation.Builder.Block;
        if (!BodyCompilation.IsTerminated(block))
        {
            block.SetBranch(new BranchInst(target));
        }
    }

    private static void BranchOn(Value condition, BasicBlock whenTrue, BasicBlock whenFalse,
        BodyCompilation compilation)
    {
        var block = compilation.Builder.Block;
        if (!BodyCompilation.IsTerminated(block))
        {
            block.SetBranch(new BranchInst(condition, whenTrue, whenFalse));
        }
    }

    private static BasicBlock NewBlock(BodyCompilation compilation, string name)
    {
        var block = compilation.Method.Body!.CreateBlock();
        block.SetName(name);
        return block;
    }

    private static Value LoadSubject(MatchSubject subject, BodyCompilation compilation) =>
        Emitted(compilation.Builder.CreateLoad(subject.Slot), compilation);

    private static Value InstanceReceiver(MatchSubject subject, BodyCompilation compilation) =>
        subject.Type.IsValueType ? subject.Slot : LoadSubject(subject, compilation);

    private static TypeDesc? ResolvePatternType(TypeName typeName, AstNode lookup, BodyCompilation compilation)
    {
        var resolved = GetTypeFromNode(typeName, compilation.Method.Definition.DeclaringType, lookup,
            compilation.Method.GenericParams);
        return IsMissing(resolved) ? null : resolved;
    }

    private static TypeDesc? TryResolveType(TypeName typeName, BodyCompilation compilation)
    {
        var resolved = TryGetTypeFromNode(typeName, compilation.Method.Definition.DeclaringType, typeName, null,
            compilation.Method.GenericParams);
        return IsMissing(resolved) ? null : resolved;
    }

    private static TypeDesc? TryResolveTypeName(AstNode node, BodyCompilation compilation)
    {
        var typeName = TypeNameOf(node);
        if (typeName is null)
        {
            return null;
        }

        var resolved = TryGetTypeFromNode(typeName, compilation.Method.Definition.DeclaringType, node, null,
            compilation.Method.GenericParams);
        return IsMissing(resolved) ? null : resolved;
    }

    private static bool IsMissing(TypeDesc? type) => type is null || type is PrimType { Kind: TypeKind.Void };

    private static bool IsVoid(TypeDesc type) => type is PrimType { Kind: TypeKind.Void };

    private static bool IsBoolType(TypeDesc type) => type == PrimType.Bool;

    private static bool IsNumericPrimitive(TypeDesc type) =>
        type is PrimType prim && (ImplicitTypeCastTable.IsNumeric(prim) || prim.Kind == TypeKind.Char);

    private static bool IsFloatingPrimitive(PrimType prim) =>
        prim.Kind is TypeKind.Single or TypeKind.Double;

    private static bool IsUnsignedPrimitive(PrimType prim) =>
        prim.Kind == TypeKind.Char || ImplicitTypeCastTable.IsUnsigned(prim);

    private static bool IsScalar(TypeDesc type) =>
        type is PrimType
        {
            Kind: TypeKind.SByte or TypeKind.Byte or TypeKind.Int16 or TypeKind.UInt16 or TypeKind.Int32
                or TypeKind.UInt32 or TypeKind.Int64 or TypeKind.UInt64 or TypeKind.Single or TypeKind.Double
        };

    private static Value? CoerceNumeric(Value value, PrimType target, BodyCompilation compilation)
    {
        var from = value.ResultType;
        if (from == target)
        {
            return value;
        }

        if (from is not PrimType fromPrim || !IsNumericPrimitive(fromPrim))
        {
            return null;
        }

        if (value is ConstInt integer)
        {
            if (IsFloatingPrimitive(target))
            {
                return ConstFloat.Create(target, integer.IsUnsigned ? integer.UValue : integer.Value);
            }

            var raw = integer.IsUnsigned ? unchecked((long)integer.UValue) : integer.Value;
            return ConstInt.Create(target, raw);
        }

        if (value is ConstFloat real)
        {
            if (IsFloatingPrimitive(target))
            {
                return target.Kind == TypeKind.Single
                    ? ConstFloat.CreateS((float)real.Value)
                    : ConstFloat.CreateD(real.Value);
            }

            return ConstInt.Create(target, (long)real.Value);
        }

        // Cilica only accepts `srcUnsigned: true` for float targets (`conv.r.un`).
        var unsigned = IsUnsignedPrimitive(fromPrim) && target is PrimType { StackType: StackType.Float };

        return Emitted(compilation.Builder.CreateConvert(value, target, false, unsigned),
            compilation);
    }

    private static bool TypeCovers(TypeDesc actual, TypeDesc target)
    {
        if (actual == target)
        {
            return true;
        }

        if (IsReference(actual))
        {
            return IsReference(target) && ImplicitTypeCastTable.CanAssignTo(actual, target);
        }

        if (IsReference(target))
        {
            return ImplicitTypeCastTable.CanAssignTo(actual, target)
                || ImplicitTypeCastTable.IsBoxing(actual, target);
        }

        return ImplicitTypeCastTable.CanAssignTo(actual, target);
    }

    private static TypeDef? DefinitionOf(TypeDesc type) => type switch
    {
        TypeDef def => def,
        TypeSpec spec => spec.Definition,
        _ => null
    };

    // A CLR enum, or a class generated from a string enum, whose static members are its cases.
    private static bool IsEnumLike(TypeDef def) =>
        def.IsEnum || def.GetCustomAttribs(false).Any(attribute => attribute.Type.Name == "StringEnumAttribute");

    private static bool IsTaggedUnion(TypeDef def) =>
        (DisjunctionTypes.IsUnion(def)
            || def.GetCustomAttribs(false).Any(attribute => attribute.Type.Name == "UnionAttribute"))
        && UnionVariants(def).Count > 0;

    private static List<TypeDesc> UnionVariants(TypeDef union) =>
        union.Methods
            .Where(method => method.IsConstructor && !method.IsStatic && method.ParamSig.Count == 2)
            .Select(method => method.ParamSig[1].Type)
            .Distinct()
            .ToList();

    private static TypeDesc? NormalizeType(TypeDesc type, BodyCompilation compilation) =>
        type is TypeDefOrSpec ? type : ImportRuntimeType(type, compilation);

    private static MethodDesc? FindDeconstruct(TypeDesc type, int count) =>
        type is TypeSpec spec
            ? spec.Methods.FirstOrDefault(method => IsDeconstruct(method, count))
            : type.Methods.FirstOrDefault(method => IsDeconstruct(method, count));

    private static bool IsDeconstruct(MethodDesc method, int count) =>
        method.Name == "Deconstruct"
        && !method.IsStatic
        && !method.IsConstructor
        && method.ParamSig.Count == count + 1
        && method.ParamSig.Skip(1).All(parameter => parameter.Type is ByrefType);

    private static MethodDesc? FindExtensionDeconstruct(TypeDesc type, int count, AstNode lookup) =>
        ExtensionMethods.NamedInScope("Deconstruct", lookup)
            .Where(method => method.Name == "Deconstruct"
                && method.ParamSig.Count == count + 1
                && method.ParamSig.Skip(1).All(parameter => parameter.Type is ByrefType))
            .Select(method => ExtensionMethods.SpecializeFor(method, type))
            .FirstOrDefault(method => method is not null);

    private static int? TupleArity(TypeDesc type)
    {
        var definition = DefinitionOf(type);
        if (definition is null || definition.Namespace != "System")
        {
            return null;
        }

        var name = definition.Name;
        if (name is "ValueTuple" or "Tuple")
        {
            return 0;
        }

        if (!name.StartsWith("ValueTuple`") && !name.StartsWith("Tuple`"))
        {
            return null;
        }

        var tick = name.IndexOf('`');
        return tick >= 0 && int.TryParse(name[(tick + 1)..], out var arity) ? arity : null;
    }

    private static bool TryFindTupleMember(TypeDesc tupleType, int index, out FieldDesc? field, out MethodDesc? getter,
        out TypeDesc memberType)
    {
        field = FindFieldInHierarchy(tupleType, $"Item{index}") is { IsStatic: false } instanceField
            ? instanceField
            : null;
        if (field is not null)
        {
            getter = null;
            memberType = field.Type;
            return true;
        }

        getter = InstanceMethods(tupleType).FirstOrDefault(method =>
            method.Name == $"get_Item{index}" && !method.IsStatic && !method.IsConstructor
            && method.ParamSig.Count == 1);
        if (getter is not null)
        {
            memberType = getter.ReturnType;
            return true;
        }

        memberType = null!;
        return false;
    }

    private static PropertyAccessor? FindPropertyAccessor(TypeDesc type, string name, AstNode lookup)
    {
        var field = FindFieldInHierarchy(type, name);
        if (field is { IsStatic: false })
        {
            return new PropertyAccessor(field, null, false, field.Type);
        }

        var getter = InstanceMethods(type).FirstOrDefault(method =>
            method.Name == "get_" + name && !method.IsStatic && !method.IsConstructor && method.ParamSig.Count == 1);
        if (getter is not null)
        {
            return new PropertyAccessor(null, getter, false, getter.ReturnType);
        }

        var extension = ExtensionMethods.NamedInScope("get_" + name, lookup)
            .Where(method => method.ParamSig.Count == 1)
            .Select(method => ExtensionMethods.SpecializeFor(method, type))
            .FirstOrDefault(method => method is not null);
        if (extension is not null)
        {
            return new PropertyAccessor(null, extension, true, extension.ReturnType);
        }

        return null;
    }

    private static TypeDesc? FindMemberType(TypeDesc type, string name, AstNode lookup) =>
        FindPropertyAccessor(type, name, lookup)?.Type;

    private static string NameText(TypeName name) => name is SimpleTypeName simple ? simple.Name : name.ToString();

    private static Value BuildEnumConstant(TypeDef enumDef, FieldDef member, BodyCompilation compilation)
    {
        var valueField = enumDef.Fields.Single(field => field.Name == "value__");
        var raw = Convert.ToInt64(member is FieldDef { HasDefaultValue: true } literal ? literal.DefaultValue : 0);
        return Emitted(compilation.Builder.CreateConvert(ConstInt.Create(valueField.Type, raw), enumDef, false, false),
            compilation);
    }

    private static void CollectPatternBindings(Pattern pattern, TypeDesc subjectType, BodyCompilation compilation,
        Dictionary<string, TypeDesc> bindings)
    {
        switch (pattern)
        {
            case BindingPattern binding:
                bindings[binding.Name.Name] = subjectType;
                return;
            case TypePattern typePattern:
                var typeTarget = TryResolveType(typePattern.Type, compilation) ?? subjectType;
                if (typePattern.Binding is { } typeBinding)
                {
                    bindings[typeBinding.Name] = typeTarget;
                }

                return;
            case TuplePattern tuplePattern:
                var arity = TupleArity(subjectType);
                for (var i = 0; i < tuplePattern.Elements.Count; i++)
                {
                    var elementType = arity is not null
                        && TryFindTupleMember(subjectType, i + 1, out _, out _, out var tupleMemberType)
                            ? tupleMemberType
                            : compilation.Driver.Compilation.Module.Resolver.SysTypes.Object;
                    CollectPatternBindings(tuplePattern.Elements[i], elementType, compilation, bindings);
                }

                return;
            case PositionalPattern positionalPattern:
                var positionalType = TryResolveType(positionalPattern.Type, compilation) ?? subjectType;
                var outTypes = new List<TypeDesc>();
                var normalized = NormalizeType(positionalType, compilation);
                if (normalized is not null)
                {
                    var method = FindDeconstruct(normalized, positionalPattern.Elements.Count)
                        ?? FindExtensionDeconstruct(normalized, positionalPattern.Elements.Count, positionalPattern);
                    if (method is not null)
                    {
                        outTypes.AddRange(method.ParamSig.Skip(1)
                            .Select(parameter => parameter.Type is ByrefType byref
                                ? byref.ElemType
                                : compilation.Driver.Compilation.Module.Resolver.SysTypes.Object));
                    }
                }

                for (var i = 0; i < positionalPattern.Elements.Count; i++)
                {
                    var elementType = i < outTypes.Count
                        ? outTypes[i]
                        : IsScalar(positionalType)
                            ? positionalType
                            : compilation.Driver.Compilation.Module.Resolver.SysTypes.Object;
                    CollectPatternBindings(positionalPattern.Elements[i], elementType, compilation, bindings);
                }

                return;
            case PropertyPattern propertyPattern:
                var effective = propertyPattern.HasType
                    ? TryResolveType(propertyPattern.Type!, compilation) ?? subjectType
                    : subjectType;
                foreach (var subpattern in propertyPattern.Subpatterns)
                {
                    var memberType = FindMemberType(effective, subpattern.Name.Name, subpattern)
                        ?? compilation.Driver.Compilation.Module.Resolver.SysTypes.Object;
                    CollectPatternBindings(subpattern.Pattern, memberType, compilation, bindings);
                }

                return;
        }
    }

    private static void CheckExhaustive(IReadOnlyList<MatchArm> arms, TypeDesc subjectType, AstNode matchNode,
        BodyCompilation compilation)
    {
        var unguarded = arms.Where(arm => !arm.HasGuard).ToList();
        if (unblockedCoverage(unguarded, subjectType, compilation))
        {
            return;
        }

        if (subjectType == PrimType.Bool)
        {
            var covered = new HashSet<bool>();
            foreach (var arm in unguarded)
            {
                if (arm.Pattern is ConstantPattern { Value: LiteralNode { Value: bool value } })
                {
                    covered.Add(value);
                }
            }

            var missing = new List<string>();
            if (!covered.Contains(true))
            {
                missing.Add("true");
            }

            if (!covered.Contains(false))
            {
                missing.Add("false");
            }

            matchNode.AddError($"The match is not exhaustive; missing values: {string.Join(", ", missing)}");
            return;
        }

        if (subjectType is TypeDef enumDef && IsEnumLike(enumDef))
        {
            var missing = enumDef.Fields
                .Where(field => field.IsStatic && field.Name != "value__")
                .Where(field => !unguarded.Any(arm => EnumMemberOf(arm.Pattern, enumDef, compilation) == field.Name))
                .Select(field => field.Name)
                .ToList();
            if (missing.Count > 0)
            {
                matchNode.AddError($"The match is not exhaustive; missing values: {string.Join(", ", missing)}");
            }
            else
            {
                matchNode.AddError("The match is not exhaustive; add a catch-all case (default or _)");
            }

            return;
        }

        if (subjectType is TypeDef union && IsTaggedUnion(union))
        {
            var missing = UnionVariants(union)
                .Where(variant => !IsCoveredByArms(unguarded, variant, compilation))
                .Select(variant => variant.Name)
                .Distinct()
                .ToList();
            if (missing.Count > 0)
            {
                matchNode.AddError($"The match is not exhaustive; missing variants: {string.Join(", ", missing)}");
            }
            else
            {
                matchNode.AddError("The match is not exhaustive; add a catch-all case (default or _)");
            }

            return;
        }

        matchNode.AddError("The match is not exhaustive; add a catch-all case (default or _)");
    }

    private static bool unblockedCoverage(IReadOnlyList<MatchArm> unguarded, TypeDesc subjectType,
        BodyCompilation compilation) =>
        IsCoveredByArms(unguarded, subjectType, compilation);

    private static bool IsCoveredByArms(IReadOnlyList<MatchArm> unguarded, TypeDesc subjectType,
        BodyCompilation compilation)
    {
        if (unguarded.Any(arm => arm.IsDefault || IsIrrefutable(arm.Pattern, subjectType, compilation)))
        {
            return true;
        }

        if (subjectType == PrimType.Bool)
        {
            var covered = new HashSet<bool>();
            foreach (var arm in unguarded)
            {
                if (arm.Pattern is ConstantPattern { Value: LiteralNode { Value: bool value } })
                {
                    covered.Add(value);
                }
            }

            return covered.Contains(true) && covered.Contains(false);
        }

        if (subjectType is TypeDef enumDef && IsEnumLike(enumDef))
        {
            return enumDef.Fields
                .Where(field => field.IsStatic && field.Name != "value__")
                .All(field => unguarded.Any(arm => EnumMemberOf(arm.Pattern, enumDef, compilation) == field.Name));
        }

        if (subjectType is TypeDef union && IsTaggedUnion(union))
        {
            return UnionVariants(union).All(variant => IsCoveredByArms(unguarded, variant, compilation));
        }

        return false;
    }

    private static string? EnumMemberOf(Pattern pattern, TypeDef enumDef, BodyCompilation compilation)
    {
        if (pattern is ConstantPattern
            {
                Value: BinaryOperatorExpression
                {
                    Operator: "::",
                    Left: var left,
                    Right: Identifier identifier
                }
            }
            && TryResolveTypeName(left, compilation) is TypeDef owner && IsEnumLike(owner)
            && owner == enumDef
            && enumDef.Fields.Any(field =>
                field.IsStatic && field.Name != "value__" && field.Name == identifier.Name))
        {
            return identifier.Name;
        }

        if (pattern is NamePattern namePattern
            && TryResolveType(namePattern.Name, compilation) is null
            && enumDef.Fields.Any(field =>
                field.IsStatic && field.Name != "value__" && field.Name == NameText(namePattern.Name)))
        {
            return NameText(namePattern.Name);
        }

        return null;
    }

    private static bool IsIrrefutable(Pattern pattern, TypeDesc subjectType, BodyCompilation compilation)
    {
        switch (pattern)
        {
            case DiscardPattern:
            case BindingPattern:
                return true;
            case RangePattern rangePattern:
                return !rangePattern.HasStart && !rangePattern.HasEnd && IsNumericPrimitive(subjectType);
            case TypePattern typePattern:
            {
                var target = TryResolveType(typePattern.Type, compilation);
                return target is not null && TypeCovers(subjectType, target);
            }
            case NamePattern namePattern:
            {
                var target = TryResolveType(namePattern.Name, compilation);
                return target is not null && TypeCovers(subjectType, target);
            }
            case TuplePattern tuplePattern:
            {
                var arity = TupleArity(subjectType);
                if (arity is null || arity != tuplePattern.Elements.Count)
                {
                    return false;
                }

                for (var i = 0; i < tuplePattern.Elements.Count; i++)
                {
                    if (!TryFindTupleMember(subjectType, i + 1, out _, out _, out var memberType)
                        || !IsIrrefutable(tuplePattern.Elements[i], memberType, compilation))
                    {
                        return false;
                    }
                }

                return true;
            }
            case PositionalPattern positionalPattern:
            {
                var target = TryResolveType(positionalPattern.Type, compilation);
                if (target is null || !TypeCovers(subjectType, target))
                {
                    return false;
                }

                if (positionalPattern.Elements.Count == 0)
                {
                    return true;
                }

                var normalized = NormalizeType(target, compilation);
                if (normalized is not null)
                {
                    var method = FindDeconstruct(normalized, positionalPattern.Elements.Count)
                        ?? FindExtensionDeconstruct(normalized, positionalPattern.Elements.Count, positionalPattern);
                    if (method is not null)
                    {
                        var outTypes = method.ParamSig.Skip(1)
                            .Select(parameter => parameter.Type is ByrefType byref ? byref.ElemType : target)
                            .ToList();
                        return positionalPattern.Elements
                            .Select((element, i) => IsIrrefutable(element, outTypes[i], compilation))
                            .All(result => result);
                    }
                }

                if (!IsScalar(target))
                {
                    return false;
                }

                return positionalPattern.Elements.All(element => IsIrrefutable(element, target, compilation));
            }
            case PropertyPattern propertyPattern:
            {
                var effective = subjectType;
                if (propertyPattern.HasType)
                {
                    var target = TryResolveType(propertyPattern.Type!, compilation);
                    if (target is null || !TypeCovers(subjectType, target))
                    {
                        return false;
                    }

                    effective = target;
                }

                foreach (var subpattern in propertyPattern.Subpatterns)
                {
                    var memberType = FindMemberType(effective, subpattern.Name.Name, subpattern);
                    if (memberType is null || !IsIrrefutable(subpattern.Pattern, memberType, compilation))
                    {
                        return false;
                    }
                }

                return true;
            }
            default:
                return false;
        }
    }
}

