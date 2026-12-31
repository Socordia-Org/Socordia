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

    // Unsigned integers zero-extend when widened to wider integers, decimals and floats.
    [Fact]
    public void ConversionRules_WidenBoxAndZeroExtendUnsigned()
    {
        Assert.True(ConversionRules.CanAssignTo(PrimType.Int32, PrimType.Int64));
        Assert.False(ConversionRules.CanAssignTo(PrimType.Int64, PrimType.Int32));
        Assert.True(ConversionRules.CanAssignTo(PrimType.Int32, PrimType.Object));
        Assert.True(ConversionRules.CanAssignTo(PrimType.UInt32, PrimType.Int64));
        Assert.True(ConversionRules.CanAssignTo(PrimType.UInt32, PrimType.Double));
    }

    [Fact]
    public void ConversionRules_PromoteNumericOperandsToTheWidestNeededType()
    {
        Assert.Equal(PrimType.Int64, ConversionRules.CommonNumericType(PrimType.Int32, PrimType.Int64));
        Assert.Equal(PrimType.Double, ConversionRules.CommonNumericType(PrimType.Single, PrimType.Double));
        Assert.Equal(PrimType.Int64, ConversionRules.CommonNumericType(PrimType.UInt32, PrimType.Int64));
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

    [Fact]
    public void TypeHierarchy_FindsInheritedMethodsAndFields()
    {
        using var module = new RuleModule();
        var baseType = module.Module.CreateType("Domain", "HierarchyBase",
            TypeAttributes.Public, module.Resolver.Import(typeof(object)), []);
        baseType.CreateField("BaseField", new TypeSig(PrimType.Int32), FieldAttributes.Public);
        baseType.CreateMethod("BaseMethod", new TypeSig(PrimType.Void),
            [new ParamDef(new TypeSig(baseType.CreateByref()), "this")], MethodAttributes.Public);
        var derived = module.Module.CreateType("Domain", "HierarchyDerived",
            TypeAttributes.Public, baseType, []);
        derived.CreateField("DerivedField", new TypeSig(PrimType.String), FieldAttributes.Public);
        derived.CreateMethod("DerivedMethod", new TypeSig(PrimType.Void),
            [new ParamDef(new TypeSig(derived.CreateByref()), "this")], MethodAttributes.Public);

        Assert.Equal(["DerivedMethod", "BaseMethod"],
            TypeHierarchy.InstanceMethods(derived).Select(method => method.Name).Take(2));
        Assert.Equal("BaseField", TypeHierarchy.FindField(derived, "BaseField")?.Name);
        Assert.Null(TypeHierarchy.FindField(derived, "MissingField"));
        Assert.Equal(["DerivedField", "BaseField"],
            TypeHierarchy.InstanceFields(derived).Select(field => field.Name));
    }

    [Fact]
    public void ArgumentTypeRules_ResolveParamsElementAndByrefTargets()
    {
        var array = PrimType.String.CreateArray();
        Assert.True(ArgumentTypeRules.TryGetParamsElementType(array, out var element));
        Assert.Equal(PrimType.String, element);
        Assert.False(ArgumentTypeRules.TryGetParamsElementType(PrimType.Int32, out element));
        Assert.Equal(PrimType.Int32, element);

        using var module = new RuleModule();
        var holder = module.Module.CreateType("Domain", "Arguments",
            TypeAttributes.Public | TypeAttributes.Abstract | TypeAttributes.Sealed,
            module.Resolver.Import(typeof(object)), []);
        var method = CreateParamsMethod(module, holder, PrimType.Int32.CreateByref(), array);

        var byrefBinding = new ArgumentBinding([0, 1], [ArgumentBindingKind.Parameter, ArgumentBindingKind.ParamsArray], 2);
        Assert.Equal(PrimType.Int32, ArgumentTypeRules.GetArgumentTargetType(method, byrefBinding, 0, 0));
        Assert.Equal(PrimType.Int32.CreateByref(),
            ArgumentTypeRules.GetArgumentTargetType(method, byrefBinding, 0, 0, unwrapByref: false));
        Assert.Equal(array, ArgumentTypeRules.GetArgumentTargetType(method, byrefBinding, 1, 0));

        var elementBinding = new ArgumentBinding([0, 1, 1],
            [ArgumentBindingKind.Parameter, ArgumentBindingKind.ParamsElement, ArgumentBindingKind.ParamsElement], 2);
        Assert.Equal(PrimType.String, ArgumentTypeRules.GetArgumentTargetType(method, elementBinding, 2, 0));
        Assert.Null(ArgumentTypeRules.GetArgumentTargetType(method,
            new ArgumentBinding([-1], [ArgumentBindingKind.Parameter], 2), 0, 0));
    }

    [Fact]
    public void ArgumentTypeRules_AcceptConvertibleArgumentsParamsAndExtensionReceivers()
    {
        using var module = new RuleModule();
        var holder = module.Module.CreateType("Domain", "ArgumentChecks",
            TypeAttributes.Public | TypeAttributes.Abstract | TypeAttributes.Sealed,
            module.Resolver.Import(typeof(object)), []);
        var method = CreateParamsMethod(module, holder, PrimType.Int32, PrimType.Int32.CreateArray());

        var fixedBinding = new ArgumentBinding([0], [ArgumentBindingKind.Parameter], 2);
        Assert.True(ArgumentTypeRules.Accepts(method, fixedBinding, [PrimType.Int16], 0));
        Assert.False(ArgumentTypeRules.Accepts(method, fixedBinding, [PrimType.String], 0));
        Assert.False(ArgumentTypeRules.Accepts(method, fixedBinding, [], 0));

        var elementBinding = new ArgumentBinding([0, 1, 1],
            [ArgumentBindingKind.Parameter, ArgumentBindingKind.ParamsElement, ArgumentBindingKind.ParamsElement], 2);
        Assert.True(ArgumentTypeRules.Accepts(method, elementBinding, [PrimType.Int32, PrimType.Int32, PrimType.Int16], 0));
        Assert.False(ArgumentTypeRules.Accepts(method, elementBinding, [PrimType.Int32, PrimType.String, PrimType.Int32], 0));

        var normalFormBinding = new ArgumentBinding([0, 1],
            [ArgumentBindingKind.Parameter, ArgumentBindingKind.ParamsElement], 2);
        Assert.True(ArgumentTypeRules.Accepts(method, normalFormBinding, [PrimType.Int32, PrimType.Int32.CreateArray()], 0));
        Assert.False(ArgumentTypeRules.Accepts(method, normalFormBinding, [PrimType.Int32, PrimType.String], 0));

        var extensionHolder = module.Module.CreateType("Domain", "ExtensionChecks",
            TypeAttributes.Public | TypeAttributes.Abstract | TypeAttributes.Sealed,
            module.Resolver.Import(typeof(object)), []);
        var extensionMethod = CreateParamsMethod(module, extensionHolder, PrimType.Int32, PrimType.Int32.CreateArray());
        Assert.True(ArgumentTypeRules.Accepts(extensionMethod, new ArgumentBinding([], [], 2), [], 1, PrimType.Int32));
        Assert.False(ArgumentTypeRules.Accepts(extensionMethod,
            new ArgumentBinding([], [], 2), [], 1, PrimType.String));
    }

    [Fact]
    public void ArgumentTypeRules_ExactMatchingDoesNotAllowImplicitConversions()
    {
        using var module = new RuleModule();
        var holder = module.Module.CreateType("Domain", "ExactChecks",
            TypeAttributes.Public | TypeAttributes.Abstract | TypeAttributes.Sealed,
            module.Resolver.Import(typeof(object)), []);
        var method = CreateParamsMethod(module, holder, PrimType.Int32.CreateByref(), PrimType.Int32.CreateArray());
        var binding = new ArgumentBinding([0, 1], [ArgumentBindingKind.Parameter, ArgumentBindingKind.ParamsArray], 2);

        Assert.True(ArgumentTypeRules.IsExact(method, binding,
            [PrimType.Int32.CreateByref(), PrimType.Int32.CreateArray()], 0));
        Assert.False(ArgumentTypeRules.IsExact(method, binding,
            [PrimType.Int32, PrimType.Int32.CreateArray()], 0));
        Assert.False(ArgumentTypeRules.IsExact(method,
            new ArgumentBinding([0], [ArgumentBindingKind.Parameter], 2), [PrimType.Int16], 0));

        var extensionMethod = CreateParamsMethod(module, holder, PrimType.Object, PrimType.Int32.CreateArray());
        Assert.False(ArgumentTypeRules.IsExact(extensionMethod, new ArgumentBinding([], [], 2), [], 1,
            PrimType.Int32));
        Assert.True(ArgumentTypeRules.IsExact(extensionMethod, new ArgumentBinding([], [], 2), [], 1,
            PrimType.Object));
    }

    private static MethodDef CreateParamsMethod(RuleModule module, TypeDef holder, TypeDesc firstType,
        TypeDesc paramsType)
    {
        var first = new ParamDef(new TypeSig(firstType), "first");
        var values = new ParamDef(new TypeSig(paramsType), "values");
        values.GetCustomAttribs(false).Add(new CustomAttrib(
            module.Resolver.Import(typeof(ParamArrayAttribute)).FindMethod(".ctor")));
        return holder.CreateMethod("Call", new TypeSig(PrimType.Void), [first, values],
            MethodAttributes.Public | MethodAttributes.Static, null!);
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
