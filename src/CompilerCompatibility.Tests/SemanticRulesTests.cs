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
