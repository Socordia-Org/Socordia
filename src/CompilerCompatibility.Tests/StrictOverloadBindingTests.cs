using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.Semantics;
using Socordia.Semantics.Binding;
using Socordia.Semantics.Symbols;
using Xunit;

namespace CompilerCompatibility.Tests;

public class StrictOverloadBindingTests
{
    private static (CompilationUnit Unit, SemanticModel Model) Parse(string text, params (string Name, string Text)[] others)
    {
        var unit = CompilationUnit.FromText("main.scs", text.Replace("\r\n", "\n"));
        var units = new List<CompilationUnit> { unit };
        foreach (var (name, otherText) in others)
            units.Add(CompilationUnit.FromText(name, otherText.Replace("\r\n", "\n")));

        return (unit, new SemanticCompilation(units).GetModel(unit));
    }

    private static List<CallExpression> CallsIn(CompilationUnit unit, string name) =>
        AstTraversal.Descendants(unit.Declarations)
            .OfType<CallExpression>()
            .Where(call => call.Callee.Name == name)
            .ToList();

    [Fact]
    public void SameArityOverloads_DistinguishByArgumentType()
    {
        const string text = """
            func parse(v: i32) -> i32 { return v; }
            func parse(v: string) -> i32 { return 0; }
            func use() {
                let a = parse(1);
                let b = parse("hi");
            }
            """;
        var (unit, model) = Parse(text);
        var functions = unit.Declarations.Children.OfType<FunctionDefinition>()
            .Where(f => f.Signature.Name.Name == "parse")
            .ToList();
        var calls = CallsIn(unit, "parse");

        var intOverload = model.GetOverloads(calls[0]);
        var intSymbol = model.GetSymbolInfo(calls[0]);
        Assert.Equal(BindingResult.Success, intOverload.Result);
        Assert.Same(functions[0], intOverload.Selected?.Declaration);
        Assert.Equal(BindingResult.Success, intSymbol.Result);
        Assert.Same(functions[0], intSymbol.Symbol?.Declaration);

        var stringOverload = model.GetOverloads(calls[1]);
        var stringSymbol = model.GetSymbolInfo(calls[1]);
        Assert.Equal(BindingResult.Success, stringOverload.Result);
        Assert.Same(functions[1], stringOverload.Selected?.Declaration);
        Assert.Equal(BindingResult.Success, stringSymbol.Result);
        Assert.Same(functions[1], stringSymbol.Symbol?.Declaration);
    }

    [Fact]
    public void NotApplicableCall_ReturnsErrorWithNoSelectedFallbackAndKeepsCandidates()
    {
        const string text = """
            func parse(v: i32) -> i32 { return v; }
            func parse(v: string) -> i32 { return 0; }
            func use() {
                let bad = parse(true);
            }
            """;
        var (unit, model) = Parse(text);
        var call = Assert.Single(CallsIn(unit, "parse"));

        var result = model.GetOverloads(call);
        var info = model.GetSymbolInfo(call);

        Assert.Equal(BindingResult.Error, result.Result);
        Assert.Null(result.Selected);
        Assert.Equal(2, result.Candidates.Count);
        Assert.Contains(result.Diagnostics, diagnostic => diagnostic.Code == "SM0003");

        Assert.Equal(BindingResult.Error, info.Result);
        Assert.Null(info.Symbol);
        Assert.Equal(2, info.Candidates.Count);
    }

    [Fact]
    public void UnknownArgumentType_ReturnsIncompleteWithNoSelectedFallbackAndKeepsCandidates()
    {
        const string text = """
            func parse(v: i32) -> i32 { return v; }
            func parse(v: string) -> i32 { return 0; }
            func use() {
                let pending = parse(missingVar);
            }
            """;
        var (unit, model) = Parse(text);
        var call = Assert.Single(CallsIn(unit, "parse"));

        var result = model.GetOverloads(call);
        var info = model.GetSymbolInfo(call);

        Assert.Equal(BindingResult.Incomplete, result.Result);
        Assert.Null(result.Selected);
        Assert.Equal(2, result.Candidates.Count);

        Assert.Equal(BindingResult.Incomplete, info.Result);
        Assert.Null(info.Symbol);
        Assert.Equal(2, info.Candidates.Count);
    }

    [Fact]
    public void SameArityWithoutTypes_ReturnsIncomplete()
    {
        const string text = """
            func parse(v: i32) -> i32 { return v; }
            func parse(v: string) -> i32 { return 0; }
            func use() {
                let pending = parse(1);
            }
            """;
        var (unit, model) = Parse(text);
        var call = Assert.Single(CallsIn(unit, "parse"));

        var result = model.GetOverloads(call.Callee, argumentCount: 1);

        Assert.Equal(BindingResult.Incomplete, result.Result);
        Assert.Null(result.Selected);
        Assert.Equal(2, result.Candidates.Count);
    }

    [Fact]
    public void IdenticalOverloadsFromTwoImportedModules_ReturnAmbiguousWithNoSelectedFallback()
    {
        const string consumer = """
            module Consumer;
            import Alpha;
            import Beta;
            func use() -> i32 {
                return parse(1);
            }
            """;
        const string alpha = "module Alpha;\npublic func parse(v: i32) -> i32 { return v; }\n";
        const string beta = "module Beta;\npublic func parse(v: i32) -> i32 { return v; }\n";
        var (unit, model) = Parse(consumer, ("alpha.scs", alpha), ("beta.scs", beta));
        var call = Assert.Single(CallsIn(unit, "parse"));

        var result = model.GetOverloads(call);
        var info = model.GetSymbolInfo(call);

        Assert.Equal(BindingResult.Ambiguous, result.Result);
        Assert.Null(result.Selected);
        Assert.Equal(2, result.Candidates.Count);
        Assert.Contains(result.Diagnostics, diagnostic => diagnostic.Code == "SM0004");

        Assert.Equal(BindingResult.Ambiguous, info.Result);
        Assert.Null(info.Symbol);
        Assert.Equal(2, info.Candidates.Count);
    }

    [Fact]
    public void ImportedOverload_WinsWhenLocalOverloadIsNotTypeApplicable()
    {
        const string consumer = """
            module Consumer;
            import Alpha;
            func parse(v: i32) -> i32 { return v; }
            func use() {
                let a = parse(1);
                let b = parse("hi");
            }
            """;
        const string alpha = """
            module Alpha;
            public func parse(v: i32) -> i32 { return v; }
            public func parse(v: string) -> i32 { return 0; }
            """;
        var (unit, model) = Parse(consumer, ("alpha.scs", alpha));
        var calls = CallsIn(unit, "parse");

        var localResult = model.GetOverloads(calls[0]);
        Assert.Equal(BindingResult.Success, localResult.Result);
        Assert.Same(unit, localResult.Selected?.Unit);

        var importedResult = model.GetOverloads(calls[1]);
        Assert.Equal(BindingResult.Success, importedResult.Result);
        Assert.NotSame(unit, importedResult.Selected?.Unit);
        Assert.Equal("string", importedResult.Selected?.Parameters[0].Type?.Display);
    }

    [Fact]
    public void ExactMatch_BeatsImplicitWidening()
    {
        const string text = """
            func take(v: i64) -> i64 { return v; }
            func take(v: i32) -> i32 { return v; }
            func use() -> i32 {
                return take(1);
            }
            """;
        var (unit, model) = Parse(text);
        var call = Assert.Single(CallsIn(unit, "take"));

        var result = model.GetOverloads(call);

        Assert.Equal(BindingResult.Success, result.Result);
        Assert.Equal("i32", result.Selected?.Parameters[0].Type?.Display);
    }

    [Fact]
    public void TiedConversionMatches_AreAmbiguous()
    {
        const string text = """
            func widen(v: i64) -> i64 { return v; }
            func widen(v: f64) -> f64 { return v; }
            func use() {
                let r = widen(1);
            }
            """;
        var (unit, model) = Parse(text);
        var call = Assert.Single(CallsIn(unit, "widen"));

        var result = model.GetOverloads(call);

        Assert.Equal(BindingResult.Ambiguous, result.Result);
        Assert.Null(result.Selected);
        Assert.Equal(2, result.Candidates.Count);
    }

    [Fact]
    public void NamedArguments_DisambiguateAndRejectUnknownNames()
    {
        const string text = """
            func pick(a: i32) -> i32 { return a; }
            func pick(b: i32) -> i32 { return b; }
            func use() {
                let ok = pick(b: 1);
                let bad = pick(z: 1);
            }
            """;
        var (unit, model) = Parse(text);
        var calls = CallsIn(unit, "pick");

        var ok = model.GetOverloads(calls[0]);
        Assert.Equal(BindingResult.Success, ok.Result);
        Assert.Equal("b", ok.Selected?.Parameters[0].Name);

        var bad = model.GetOverloads(calls[1]);
        Assert.Equal(BindingResult.Error, bad.Result);
        Assert.Null(bad.Selected);
        Assert.Equal(2, bad.Candidates.Count);
    }

    [Fact]
    public void ParamsExpandedMapping_ExposesElementTargetType()
    {
        const string text = """
            func sum(...values: i32) -> i32 { return 0; }
            func use() {
                let r = sum(1, 2);
            }
            """;
        var (unit, model) = Parse(text);
        var call = Assert.Single(CallsIn(unit, "sum"));

        var result = model.GetOverloads(call);

        Assert.Equal(BindingResult.Success, result.Result);
        Assert.Equal(2, result.Arguments.Count);
        Assert.All(result.Arguments, mapping =>
        {
            Assert.True(mapping.IsParamsElement);
            Assert.Equal("i32", mapping.TargetType?.Display);
        });
    }

    [Fact]
    public void NormalFormOverload_BeatsExpandedParamsOverload()
    {
        const string text = """
            func log(message: string) { }
            func log(message: string, ...args: obj) { }
            func use() {
                log("hi");
            }
            """;
        var (unit, model) = Parse(text);
        var call = Assert.Single(CallsIn(unit, "log"));

        var result = model.GetOverloads(call);

        Assert.Equal(BindingResult.Success, result.Result);
        Assert.Single(result.Selected!.Parameters);
    }

    [Fact]
    public void NestedCallArgument_UsesSelectedInnerOverloadReturnType()
    {
        const string text = """
            func parse(v: i32) -> i32 { return v; }
            func parse(v: string) -> string { return v; }
            func sink(v: i32) -> i32 { return v; }
            func sink(v: string) -> string { return v; }
            func use() {
                let a = sink(parse("text"));
                let b = sink(parse(1));
            }
            """;
        var (unit, model) = Parse(text);
        var calls = CallsIn(unit, "sink");

        var stringSink = model.GetOverloads(calls[0]);
        Assert.Equal(BindingResult.Success, stringSink.Result);
        Assert.Equal("string", stringSink.Selected?.Parameters[0].Type?.Display);

        var intSink = model.GetOverloads(calls[1]);
        Assert.Equal(BindingResult.Success, intSink.Result);
        Assert.Equal("i32", intSink.Selected?.Parameters[0].Type?.Display);
    }

    [Fact]
    public void GenericClrTypes_CompareTypeArgumentsAndRejectOpenGenericAssignability()
    {
        var openList = typeof(List<>);
        var listOfInt = new TypeSymbol("List<i32>", TypeSymbolKind.LibraryType, "System.Collections.Generic",
            openList.Assembly.FullName, [new TypeSymbol("i32", TypeSymbolKind.Primitive)], openList);
        var listOfString = new TypeSymbol("List<string>", TypeSymbolKind.LibraryType, "System.Collections.Generic",
            openList.Assembly.FullName, [new TypeSymbol("string", TypeSymbolKind.Primitive)], openList);
        var otherListOfInt = new TypeSymbol("List<i32>", TypeSymbolKind.LibraryType, "System.Collections.Generic",
            openList.Assembly.FullName, [new TypeSymbol("i32", TypeSymbolKind.Primitive)], openList);

        Assert.True(SemanticTypeRules.IsExact(listOfInt, otherListOfInt));
        Assert.False(SemanticTypeRules.IsExact(listOfInt, listOfString));
        Assert.False(SemanticTypeRules.CanAssignTo(listOfInt, listOfString));
    }

    [Fact]
    public void Disjunctions_AcceptExactNestedMembersWithoutNumericWidening()
    {
        var i32 = new TypeSymbol("i32", TypeSymbolKind.Primitive);
        var i64 = new TypeSymbol("i64", TypeSymbolKind.Primitive);
        var str = new TypeSymbol("string", TypeSymbolKind.Primitive);
        var inner = new TypeSymbol("string | i64", TypeSymbolKind.Disjunction, members: [str, i64]);
        var outer = new TypeSymbol("(string | i64) | bool", TypeSymbolKind.Disjunction,
            members: [inner, new TypeSymbol("bool", TypeSymbolKind.Primitive)]);

        Assert.True(SemanticTypeRules.CanAssignTo(i64, outer));
        Assert.True(SemanticTypeRules.CanAssignTo(str, outer));
        Assert.False(SemanticTypeRules.CanAssignTo(i32, outer));
    }

    [Fact]
    public void UnboundTypeSymbol_DoesNotMatchObject()
    {
        var unknown = TypeSymbol.FromName("MissingType");
        var obj = new TypeSymbol("obj", TypeSymbolKind.Primitive);

        Assert.True(SemanticTypeRules.IsUnbound(unknown));
        Assert.False(SemanticTypeRules.CanAssignTo(unknown, obj));
    }

    [Fact]
    public void StructuredSourceArrays_KeepElementIdentityAndPropagateUnbound()
    {
        const string alpha = "module Alpha;\npublic class Item { }\n";
        const string beta = "module Beta;\npublic class Item { }\n";
        const string consumer = """
            module Consumer;
            import Alpha;
            func take(values: Alpha.Item[]) { }
            func take(values: Beta.Item[]) { }
            func use(a: Alpha.Item[], b: Beta.Item[], missing: MissingType[]) { }
            """;
        var (unit, model) = Parse(consumer, ("alpha.scs", alpha), ("beta.scs", beta));
        var useFunc = unit.Declarations.Children.OfType<FunctionDefinition>()
            .Single(function => function.Signature.Name.Name == "use");
        var parameters = useFunc.Signature.Parameters.ToList();

        var alphaArray = model.GetTypeInfo(parameters[0]).Type!;
        var betaArray = model.GetTypeInfo(parameters[1]).Type!;
        var missingArray = model.GetTypeInfo(parameters[2]).Type!;

        Assert.True(SemanticTypeRules.IsExact(alphaArray, alphaArray));
        Assert.False(SemanticTypeRules.IsExact(alphaArray, betaArray));
        Assert.False(SemanticTypeRules.CanAssignTo(alphaArray, betaArray));
        Assert.False(SemanticTypeRules.IsUnbound(alphaArray));
        Assert.True(SemanticTypeRules.IsUnbound(missingArray));
        Assert.True(SemanticTypeRules.TryGetParamsElementType(alphaArray, out var alphaElement));
        Assert.Same(alphaArray.TypeArguments[0], alphaElement);
        Assert.Equal("Alpha", alphaElement.Namespace);
    }

    [Fact]
    public void CanAssignPrimitiveTo_MatchesCompilerCanAssignToForMappedAndUnmappedPrimitives()
    {
        Assert.True(ConversionRules.CanAssignPrimitiveTo(
            Socordia.Semantics.Types.PrimitiveTypeKind.I32,
            Socordia.Semantics.Types.PrimitiveTypeKind.I64));
        Assert.False(ConversionRules.CanAssignPrimitiveTo(
            Socordia.Semantics.Types.PrimitiveTypeKind.U8,
            Socordia.Semantics.Types.PrimitiveTypeKind.I32));
        Assert.False(ConversionRules.CanAssignPrimitiveTo(
            Socordia.Semantics.Types.PrimitiveTypeKind.I32,
            Socordia.Semantics.Types.PrimitiveTypeKind.Decimal));
        Assert.False(ConversionRules.CanAssignPrimitiveTo(
            Socordia.Semantics.Types.PrimitiveTypeKind.F16,
            Socordia.Semantics.Types.PrimitiveTypeKind.F32));
        Assert.False(ConversionRules.CanAssignPrimitiveTo(
            Socordia.Semantics.Types.PrimitiveTypeKind.None,
            Socordia.Semantics.Types.PrimitiveTypeKind.Object));
        Assert.True(ConversionRules.CanAssignPrimitiveTo(
            Socordia.Semantics.Types.PrimitiveTypeKind.Decimal,
            Socordia.Semantics.Types.PrimitiveTypeKind.Decimal));
        Assert.True(ConversionRules.CanAssignPrimitiveTo(
            Socordia.Semantics.Types.PrimitiveTypeKind.String,
            Socordia.Semantics.Types.PrimitiveTypeKind.Object));
    }

    [Fact]
    public void PrintOverload_SelectsExactStringAndIntegerOverloads()
    {
        const string text = """
            func use() {
                print("hi");
                print(42);
            }
            """;
        var (unit, model) = Parse(text);
        var calls = CallsIn(unit, "print");

        var strResult = model.GetOverloads(calls[0]);
        Assert.Equal(BindingResult.Success, strResult.Result);
        Assert.Single(strResult.Parameters);
        Assert.Equal("string", strResult.Parameters[0].Type?.Display);

        var intResult = model.GetOverloads(calls[1]);
        Assert.Equal(BindingResult.Success, intResult.Result);
        Assert.Single(intResult.Parameters);
        Assert.Equal("i32", intResult.Parameters[0].Type?.Display);
    }

    [Fact]
    public void ChainedCall_ResolvesLeftCallAsFreeFunctionWithoutRecursing()
    {
        const string text = """
            class Box {
                public func GetV() -> i32 { return 1; }
            }
            func make() -> Box { return Box::new(); }
            func use() -> i32 {
                return make().GetV();
            }
            """;
        var (unit, model) = Parse(text);
        var makeCall = Assert.Single(CallsIn(unit, "make"));
        var getVCall = Assert.Single(CallsIn(unit, "GetV"));

        var makeResult = model.GetOverloads(makeCall);
        Assert.Equal(BindingResult.Success, makeResult.Result);
        Assert.Equal("make", makeResult.Selected?.Name);

        var getVResult = model.GetOverloads(getVCall);
        Assert.Equal(BindingResult.Success, getVResult.Result);
        Assert.Equal("GetV", getVResult.Selected?.Name);
    }

    [Fact]
    public void OverloadPicker_SelectStrict_ReportsUnambiguousAndAmbiguousStates()
    {
        var exact = OverloadPicker.SelectStrict(
            ["conv", "exact"],
            candidate => candidate == "exact");
        Assert.Equal(BindingResult.Success, exact.Result);
        Assert.Equal("exact", exact.Selected);

        var tiedExact = OverloadPicker.SelectStrict(
            ["e1", "e2", "conv"],
            candidate => candidate.StartsWith("e", StringComparison.Ordinal));
        Assert.Equal(BindingResult.Ambiguous, tiedExact.Result);
        Assert.Null(tiedExact.Selected);
        Assert.Equal(["e1", "e2"], tiedExact.Matches);

        var singleConv = OverloadPicker.SelectStrict(["conv"], _ => false);
        Assert.Equal(BindingResult.Success, singleConv.Result);
        Assert.Equal("conv", singleConv.Selected);

        var tiedConv = OverloadPicker.SelectStrict(["c1", "c2"], _ => false);
        Assert.Equal(BindingResult.Ambiguous, tiedConv.Result);
        Assert.Null(tiedConv.Selected);
        Assert.Equal(["c1", "c2"], tiedConv.Matches);

        var ranked = OverloadPicker.SelectStrict(
            ["params", "normal"],
            _ => true,
            candidate => (candidate == "normal" ? 0 : 1, 0));
        Assert.Equal(BindingResult.Success, ranked.Result);
        Assert.Equal("normal", ranked.Selected);

        var fewerOptionals = OverloadPicker.SelectStrict(
            ["twoOpt", "zeroOpt"],
            _ => true,
            candidate => (0, candidate == "zeroOpt" ? 0 : 2));
        Assert.Equal(BindingResult.Success, fewerOptionals.Result);
        Assert.Equal("zeroOpt", fewerOptionals.Selected);

        var empty = OverloadPicker.SelectStrict<string>([], _ => true);
        Assert.Equal(BindingResult.Error, empty.Result);
        Assert.Null(empty.Selected);
        Assert.Empty(empty.Matches);
    }
}
