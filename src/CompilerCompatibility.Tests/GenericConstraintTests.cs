using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// `where T : ...` constraints on generic classes and structs: the metadata carries the C# constraint attributes and
// constraint types, and an instantiation is rejected when an argument does not satisfy them.
public class GenericConstraintTests
{
    private static readonly Lazy<Assembly> Compiled = new(() => Assembly.LoadFrom(
        CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "generic-constraints.scs"),
            null, null, "GenericConstraintTestOut")));

    private static Type Named(string name) => Compiled.Value.GetTypes().Single(type => type.Name == name);

    private static object? Call(string name) =>
        Named("Globals").GetMethod(name, BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null);

    private static Exception CompileError(string text)
    {
        var source = Path.Combine(Path.GetTempPath(), $"scs_{Guid.NewGuid():N}.scs");
        File.WriteAllText(source, text);

        try
        {
            return Assert.ThrowsAny<Exception>(() => CompilerRunner.CompileWith([source]));
        }
        finally
        {
            File.Delete(source);
        }
    }

    [Fact]
    public void ReferenceNewAndStructConstraints_SetTheGenericParameterAttributes()
    {
        var reference = Assert.Single(Named("ReferenceBox`1").GetGenericArguments());
        Assert.True(reference.GenericParameterAttributes.HasFlag(GenericParameterAttributes.ReferenceTypeConstraint));

        var value = Assert.Single(Named("ValueBox`1").GetGenericArguments());
        Assert.True(value.GenericParameterAttributes.HasFlag(GenericParameterAttributes.NotNullableValueTypeConstraint));
        Assert.True(value.GenericParameterAttributes.HasFlag(GenericParameterAttributes.DefaultConstructorConstraint));
        Assert.Equal(typeof(ValueType), Assert.Single(value.GetGenericParameterConstraints()));

        var structValue = Assert.Single(Named("StructBox`1").GetGenericArguments());
        Assert.True(structValue.GenericParameterAttributes.HasFlag(GenericParameterAttributes.NotNullableValueTypeConstraint));
        Assert.Equal(typeof(ValueType), Assert.Single(structValue.GetGenericParameterConstraints()));

        var constructible = Assert.Single(Named("NewBox`1").GetGenericArguments());
        Assert.True(constructible.GenericParameterAttributes.HasFlag(GenericParameterAttributes.DefaultConstructorConstraint));

        var taggedNew = Assert.Single(Named("TaggedNewBox`1").GetGenericArguments());
        Assert.True(taggedNew.GenericParameterAttributes.HasFlag(GenericParameterAttributes.ReferenceTypeConstraint));
        Assert.True(taggedNew.GenericParameterAttributes.HasFlag(GenericParameterAttributes.DefaultConstructorConstraint));
        Assert.Contains(taggedNew.GetGenericParameterConstraints(), type => type.Name == "IMarker");
    }

    [Fact]
    public void TypeAndTypeParameterConstraints_AreEmittedAsConstraintTypes()
    {
        var tagged = Assert.Single(Named("TaggedBox`1").GetGenericArguments());
        Assert.Equal("IMarker", Assert.Single(tagged.GetGenericParameterConstraints()).Name);

        var baseType = Assert.Single(Named("BaseBox`1").GetGenericArguments());
        Assert.Equal("BaseThing", Assert.Single(baseType.GetGenericParameterConstraints()).Name);

        var pair = Named("PairConstraint`2").GetGenericArguments();
        var constraint = Assert.Single(pair[0].GetGenericParameterConstraints());
        Assert.True(constraint.IsGenericParameter);
        Assert.Equal("U", constraint.Name);

        var multi = Named("MultiClauseBox`2").GetGenericArguments();
        Assert.True(multi[0].GenericParameterAttributes.HasFlag(GenericParameterAttributes.ReferenceTypeConstraint));
        Assert.True(multi[1].GenericParameterAttributes.HasFlag(GenericParameterAttributes.NotNullableValueTypeConstraint));
    }

    [Fact]
    public void ConstraintSatisfyingTypeArguments_CompileAndRun()
    {
        Assert.Equal("ref", Call("refBox"));
        Assert.Equal(7, Call("valueBox"));
        Assert.Equal(9, Call("structBox"));
        Assert.Equal(5, Call("taggedBox"));
        Assert.Equal(5, Call("pairConstraint"));
        Assert.IsType(Named("Empty"), Call("newBox"));
        Assert.IsType(Named("DerivedThing"), Call("baseBox"));
        Assert.Equal(5, Call("outerBox"));
        Assert.Equal(7, Call("unmanagedBox"));
        Assert.Equal(4, Call("unmanagedOuter"));
        Assert.Equal("text", Call("notNullBox"));
        Assert.Equal(3, Call("defaultBox"));
        Assert.Equal(8, Call("selfComparableBox"));
    }

    [Fact]
    public void UnmanagedNotNullAndDefaultConstraints_HaveTheirMetadata()
    {
        var unmanaged = Assert.Single(Named("UnmanagedBox`1").GetGenericArguments());
        Assert.True(unmanaged.GenericParameterAttributes.HasFlag(GenericParameterAttributes.NotNullableValueTypeConstraint));
        Assert.True(unmanaged.GenericParameterAttributes.HasFlag(GenericParameterAttributes.DefaultConstructorConstraint));
        Assert.Equal(typeof(ValueType), Assert.Single(unmanaged.GetGenericParameterConstraints()));
        Assert.Contains(unmanaged.GetCustomAttributesData(), attribute => attribute.AttributeType.Name == "IsUnmanagedAttribute");

        var notNull = Assert.Single(Named("NotNullBox`1").GetGenericArguments());
        Assert.Contains(notNull.GetCustomAttributesData(), attribute => attribute.AttributeType.Name == "NullableAttribute");

        var defaulted = Assert.Single(Named("DefaultBox`1").GetGenericArguments());
        Assert.Equal(GenericParameterAttributes.None, defaulted.GenericParameterAttributes);
        Assert.Empty(defaulted.GetGenericParameterConstraints());
        Assert.DoesNotContain(defaulted.GetCustomAttributesData(), attribute => attribute.AttributeType.Name is "NullableAttribute" or "IsUnmanagedAttribute");
    }

    [Fact]
    public void ReferenceTypeConstraint_IsChecked()
    {
        var error = CompileError("""
            class ReferenceBox<T> includes Constructor where T : class { let Value: T; }
            func main() { let box = ReferenceBox<i32>::new(1); }
            """);

        Assert.Contains("violates the 'class' constraint", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ValueTypeConstraint_IsChecked()
    {
        var error = CompileError("""
            class ValueBox<T> includes Constructor where T : struct { let Value: T; }
            func main() { let box = ValueBox<string>::new("x"); }
            """);

        Assert.Contains("violates the 'struct' constraint", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void NewConstraint_IsChecked()
    {
        // A class always gets a parameterless constructor from the compiler, so only a type without one, such as an
        // interface, breaks the constraint.
        var error = CompileError("""
            interface IShape { }
            class NewBox<T> includes Constructor where T : new() { let Value: T; }
            func main() { let box = NewBox<IShape>::new(); }
            """);

        Assert.Contains("violates the 'new()' constraint", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void InterfaceConstraint_IsChecked()
    {
        var error = CompileError("""
            interface IMarker { func Mark() -> i32; }
            class NotTagged { }
            class TaggedBox<T> includes Constructor where T : IMarker { let Value: T; }
            func main() { let box = TaggedBox<NotTagged>::new(); }
            """);

        Assert.Contains("violates the constraint 'IMarker'", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TypeParameterConstraint_IsChecked()
    {
        var error = CompileError("""
            interface IMarker { func Mark() -> i32; }
            class Tagged : IMarker includes Constructor { }
            implement Tagged { func Mark() -> i32 { return 5; } }
            class PairConstraint<T, U> includes Constructor where T : U { let Value: T; }
            func main() { let pair = PairConstraint<IMarker, Tagged>::new(); }
            """);

        Assert.Contains("violates the constraint 'U'", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void NestedGenericConstraint_IsChecked()
    {
        var error = CompileError("""
            interface IMarker { func Mark() -> i32; }
            class TaggedBox<T> includes Constructor where T : IMarker { let Value: T; }
            class Outer<T> includes Constructor { let Box: TaggedBox<T>; }
            func main() { }
            """);

        Assert.Contains("violates the constraint 'IMarker'", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void UnmanagedConstraint_RejectsReferenceTypesAndManagedStructs()
    {
        var reference = CompileError("""
            class UnmanagedBox<T> includes Constructor where T : unmanaged { let Value: T; }
            func main() { let box = UnmanagedBox<string>::new("x"); }
            """);
        Assert.Contains("violates the 'unmanaged' constraint", reference.Message, StringComparison.Ordinal);

        var managed = CompileError("""
            struct ManagedPair includes Constructor { let Name: string; }
            class UnmanagedBox<T> includes Constructor where T : unmanaged { let Value: T; }
            func main() { let box = UnmanagedBox<ManagedPair>::new(ManagedPair::new("x")); }
            """);
        Assert.Contains("violates the 'unmanaged' constraint", managed.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void InvalidConstraintDeclarations_AreReported()
    {
        var classAndStruct = CompileError("class Bad<T> includes Constructor where T : class, struct { let Value: T; } func main() { }");
        Assert.Contains("cannot have both 'class' and 'struct'", classAndStruct.Message, StringComparison.Ordinal);

        var structAndNew = CompileError("class Bad<T> includes Constructor where T : struct, new() { let Value: T; } func main() { }");
        Assert.Contains("cannot combine 'struct' and 'new()'", structAndNew.Message, StringComparison.Ordinal);

        var newNotLast = CompileError(
            "interface IMarker { func Mark() -> i32; } class Bad<T> includes Constructor where T : new(), IMarker { let Value: T; } func main() { }");
        Assert.Contains("must be the last constraint", newNotLast.Message, StringComparison.Ordinal);

        var unknownParameter = CompileError("class Bad<T> includes Constructor where X : class { let Value: T; } func main() { }");
        Assert.Contains("not declared", unknownParameter.Message, StringComparison.Ordinal);

        var missingConstraint = CompileError("class Bad<T> includes Constructor where T : Missing { let Value: T; } func main() { }");
        Assert.Contains("was not found", missingConstraint.Message, StringComparison.Ordinal);
    }
}
