using System.Reflection;
using Cilica.AsmIO;
using Cilica.IR;
using Socordia.Semantics.Binding;
using Socordia.Semantics.Types;
using Xunit;

namespace CompilerCompatibility.Tests;

public class SemanticRulesTests
{
    private sealed class RuleModule : IDisposable
    {
        private readonly ModuleResolver _resolver;

        public RuleModule()
        {
            _resolver = new ModuleResolver();
            _resolver.AddTrustedSearchPaths();
            Module = _resolver.Create("RuleTests", new Version(1, 0));
            Module.AsmName = new AssemblyName("RuleTests");
        }

        public ModuleDef Module { get; }
        public ModuleResolver Resolver => _resolver;

        public void Dispose() => _resolver.Dispose();
    }

    [Fact]
    public void ConversionRules_WidenBoxAndRejectUnsupportedUnsignedWidening()
    {
        Assert.True(ConversionRules.CanAssignTo(PrimType.Int32, PrimType.Int64));
        Assert.False(ConversionRules.CanAssignTo(PrimType.Int64, PrimType.Int32));
        Assert.True(ConversionRules.CanAssignTo(PrimType.Int32, PrimType.Object));
        Assert.False(ConversionRules.CanAssignTo(PrimType.UInt32, PrimType.Int64));
        Assert.True(ConversionRules.CanAssignTo(PrimType.UInt32, PrimType.Double));
    }

    [Fact]
    public void ConversionRules_PromoteNumericOperandsToTheWidestNeededType()
    {
        Assert.Equal(PrimType.Int64, ConversionRules.CommonNumericType(PrimType.Int32, PrimType.Int64));
        Assert.Equal(PrimType.Double, ConversionRules.CommonNumericType(PrimType.Single, PrimType.Double));
        Assert.Null(ConversionRules.CommonNumericType(PrimType.UInt32, PrimType.Int64));
    }

    [Fact]
    public void DisjunctionRules_AcceptNestedMembers()
    {
        using var module = new RuleModule();
        var inner = CreateAnonymousUnion(module, PrimType.Int32, PrimType.String);
        var outer = CreateAnonymousUnion(module, inner, PrimType.Bool);

        Assert.True(DisjunctionTypeRules.IsAnonymousUnion(outer));
        Assert.True(DisjunctionTypeRules.Accepts(inner, PrimType.Int32));
        Assert.True(DisjunctionTypeRules.Accepts(outer, PrimType.Int32));
        Assert.True(ConversionRules.CanAssignTo(PrimType.Int32, outer));
        Assert.False(ConversionRules.CanAssignTo(PrimType.Int64, outer));
    }

    [Fact]
    public void GenericInference_BindsMethodTypeArgumentsAndRejectsConflicts()
    {
        using var module = new RuleModule();
        var parameter = new GenericParamType(0, true, "T", GenericParameterAttributes.None, []);
        var holder = module.Module.CreateType("Domain", "Helpers",
            TypeAttributes.Public | TypeAttributes.Abstract | TypeAttributes.Sealed,
            module.Resolver.Import(typeof(object)), []);
        var combine = holder.CreateMethod("Combine", new TypeSig(parameter),
            [
                new ParamDef(new TypeSig(parameter), "left"),
                new ParamDef(new TypeSig(parameter), "right")
            ],
            MethodAttributes.Public | MethodAttributes.Static, [parameter]);

        var inferred = new Dictionary<int, TypeDesc>();
        Assert.True(GenericInference.TryUnify(parameter, PrimType.Int32, 1, inferred));
        Assert.Equal(PrimType.Int32, inferred[0]);
        Assert.False(GenericInference.TryUnify(parameter, PrimType.String, 1, inferred));

        Assert.Null(GenericInference.SpecializeForOperands(combine, [PrimType.Int32, PrimType.String]));
        var specialized = GenericInference.SpecializeForOperands(combine, [PrimType.Int32, PrimType.Int32]);
        Assert.NotNull(specialized);
        Assert.Equal(PrimType.Int32, specialized!.ParamSig[0].Type);
        Assert.Equal(PrimType.Int32, specialized.ParamSig[1].Type);
    }

    [Fact]
    public void GenericInference_InfersConstructorTypeArguments()
    {
        using var module = new RuleModule();
        var parameter = new GenericParamType(0, false, "T", GenericParameterAttributes.None, []);
        var box = module.Module.CreateType("Domain", "Box`1",
            TypeAttributes.Public | TypeAttributes.Sealed,
            module.Resolver.Import(typeof(object)), [parameter]);
        var self = box.GetSpec([.. box.GenericParams]);
        box.CreateMethod(".ctor", new TypeSig(PrimType.Void),
            [
                new ParamDef(new TypeSig(self), "this"),
                new ParamDef(new TypeSig(parameter), "value")
            ],
            MethodAttributes.Public | MethodAttributes.SpecialName | MethodAttributes.RTSpecialName);

        var inferred = GenericInference.InferTypeArgumentsFromConstructor(box, [PrimType.Int32]);

        Assert.NotNull(inferred);
        Assert.Equal(PrimType.Int32, Assert.Single(inferred!.Value));
        Assert.Null(GenericInference.InferTypeArgumentsFromConstructor(box, []));
    }

    [Fact]
    public void ParameterRules_ReadRequiredOptionalParamsAndDefaults()
    {
        using var module = new RuleModule();
        var holder = module.Module.CreateType("Domain", "Calls",
            TypeAttributes.Public | TypeAttributes.Abstract | TypeAttributes.Sealed,
            module.Resolver.Import(typeof(object)), []);
        var required = new ParamDef(new TypeSig(PrimType.Int32), "required");
        var optional = new ParamDef(new TypeSig(PrimType.Int32), "optional",
            ParameterAttributes.Optional | ParameterAttributes.HasDefault)
        {
            DefaultValue = 7
        };
        var values = new ParamDef(new TypeSig(PrimType.String), "values");
        values.GetCustomAttribs(false).Add(new CustomAttrib(
            module.Resolver.Import(typeof(ParamArrayAttribute)).FindMethod(".ctor")));
        var method = holder.CreateMethod("Call", new TypeSig(PrimType.Void), [required, optional, values],
            MethodAttributes.Public | MethodAttributes.Static, null!);

        Assert.Equal(3, ParameterRules.DeclaredCount(method, 0));
        Assert.Equal(1, ParameterRules.RequiredCount(method, 0));
        Assert.Equal("values", ParameterRules.ParamsParameter(method)?.Name);
        Assert.True(ParameterRules.IsRequiredParameter(method, 0, 0));
        Assert.False(ParameterRules.IsRequiredParameter(method, 1, 0));
        Assert.False(ParameterRules.IsRequiredParameter(method, 2, 0));
        Assert.False(ParameterRules.TryGetDefaultValue(method, 0, out _));
        Assert.True(ParameterRules.TryGetDefaultValue(method, 1, out var defaultValue));
        Assert.Equal(7, defaultValue);
        var parameterNames = ParameterRules.ParameterNames(method, 0);
        Assert.NotNull(parameterNames);
        Assert.Equal("required", parameterNames![0]);
        Assert.Equal("optional", parameterNames[1]);
        Assert.Equal("values", parameterNames[2]);
        Assert.False(ParameterRules.AcceptsArgumentCount(method, 0, 0));
        Assert.True(ParameterRules.AcceptsArgumentCount(method, 1, 0));
        Assert.True(ParameterRules.AcceptsArgumentCount(method, 4, 0));

        var parameters = ParameterRules.CreateArgumentParameters(method, 0, out var names);
        Assert.NotNull(names);
        Assert.Equal("required", names![0]);
        Assert.Equal("optional", names[1]);
        Assert.Equal("values", names[2]);
        Assert.Collection(parameters,
            parameter =>
            {
                Assert.Equal("required", parameter.Name);
                Assert.True(parameter.IsRequired);
                Assert.False(parameter.IsParams);
            },
            parameter =>
            {
                Assert.Equal("optional", parameter.Name);
                Assert.False(parameter.IsRequired);
                Assert.False(parameter.IsParams);
            },
            parameter =>
            {
                Assert.Equal("values", parameter.Name);
                Assert.False(parameter.IsRequired);
                Assert.True(parameter.IsParams);
            });
    }

    [Fact]
    public void ParameterRules_SkipReceiverParameters()
    {
        using var module = new RuleModule();
        var holder = module.Module.CreateType("Domain", "Receivers",
            TypeAttributes.Public | TypeAttributes.Abstract | TypeAttributes.Sealed,
            module.Resolver.Import(typeof(object)), []);
        var receiver = new ParamDef(new TypeSig(PrimType.Object), "this");
        var required = new ParamDef(new TypeSig(PrimType.Int32), "required");
        var optional = new ParamDef(new TypeSig(PrimType.Int32), "optional",
            ParameterAttributes.Optional | ParameterAttributes.HasDefault)
        {
            DefaultValue = 4
        };
        var method = holder.CreateMethod("Call", new TypeSig(PrimType.Void), [receiver, required, optional],
            MethodAttributes.Public | MethodAttributes.Static, null!);

        Assert.Equal(2, ParameterRules.DeclaredCount(method, 1));
        Assert.Equal(1, ParameterRules.RequiredCount(method, 1));
        Assert.True(ParameterRules.IsRequiredParameter(method, 0, 1));
        Assert.False(ParameterRules.IsRequiredParameter(method, 1, 1));
        Assert.False(ParameterRules.TryGetDefaultValue(method, 1, out _));
        Assert.True(ParameterRules.TryGetDefaultValue(method, 2, out var defaultValue));
        Assert.Equal(4, defaultValue);
        var parameterNames = ParameterRules.ParameterNames(method, 1);
        Assert.NotNull(parameterNames);
        Assert.Equal("required", parameterNames![0]);
        Assert.Equal("optional", parameterNames[1]);
        Assert.False(ParameterRules.AcceptsArgumentCount(method, 0, 1));
        Assert.True(ParameterRules.AcceptsArgumentCount(method, 1, 1));

        var parameters = ParameterRules.CreateArgumentParameters(method, 1, out var names);
        Assert.NotNull(names);
        Assert.Equal("required", names![0]);
        Assert.Equal("optional", names[1]);
        Assert.Collection(parameters,
            parameter =>
            {
                Assert.Equal("required", parameter.Name);
                Assert.True(parameter.IsRequired);
                Assert.False(parameter.IsParams);
            },
            parameter =>
            {
                Assert.Equal("optional", parameter.Name);
                Assert.False(parameter.IsRequired);
                Assert.False(parameter.IsParams);
            });
    }

    private static TypeDef CreateAnonymousUnion(RuleModule module, params TypeDesc[] members)
    {
        var union = module.Module.CreateType(DisjunctionTypeNames.AnonymousNamespace,
            DisjunctionTypeNames.AnonymousName(members.Select(member => member.Name)),
            TypeAttributes.Public | TypeAttributes.Sealed | TypeAttributes.SequentialLayout,
            module.Resolver.Import(typeof(ValueType)), []);
        union.GetCustomAttribs(false).Add(new CustomAttrib(
            module.Resolver.Import(typeof(System.Runtime.CompilerServices.UnionAttribute)).FindMethod(".ctor")));

        foreach (var member in members)
        {
            union.CreateMethod(".ctor", new TypeSig(PrimType.Void),
                [new ParamDef(new TypeSig(union.CreateByref()), "this"), new ParamDef(new TypeSig(member), "value")],
                MethodAttributes.Public | MethodAttributes.SpecialName | MethodAttributes.RTSpecialName);
        }

        return union;
    }
}
