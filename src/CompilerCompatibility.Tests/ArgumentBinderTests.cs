using Socordia.Semantics.Binding;
using Xunit;

namespace CompilerCompatibility.Tests;

// The shared binder maps arguments to parameters in the same way for compiler metadata and source symbols.
public class ArgumentBinderTests
{
    private static ArgumentParameter[] Parameters(params ArgumentParameter[] parameters) => parameters;

    [Theory]
    [InlineData(1, 2, false, 0, false)]
    [InlineData(1, 2, false, 1, true)]
    [InlineData(1, 2, false, 2, true)]
    [InlineData(1, 2, false, 3, false)]
    [InlineData(1, 2, true, 0, false)]
    [InlineData(1, 2, true, 1, true)]
    [InlineData(1, 2, true, 5, true)]
    public void ArgumentCount_RespectsRequiredAndDeclaredParameters(
        int required, int declared, bool hasParams, int count, bool expected)
    {
        Assert.Equal(expected, ArgumentBinder.AcceptsArgumentCount(required, declared, hasParams, count));
    }

    [Fact]
    public void PositionalArguments_BindInDeclarationOrder()
    {
        var parameters = Parameters(
            new ArgumentParameter("left", true),
            new ArgumentParameter("right", true));

        var success = ArgumentBinder.TryBind([null, null], parameters, hasParameterNames: true,
            out var binding, out var failures);

        Assert.True(success);
        Assert.Empty(failures);
        Assert.Equal([0, 1], binding.ParameterOf);
        Assert.All(binding.Kinds, kind => Assert.Equal(ArgumentBindingKind.Parameter, kind));
    }

    [Fact]
    public void NamedArguments_BindByNameRegardlessOfOrder()
    {
        var parameters = Parameters(
            new ArgumentParameter("left", true),
            new ArgumentParameter("right", true));

        var success = ArgumentBinder.TryBind(["right", "left"], parameters, hasParameterNames: true,
            out var binding, out var failures);

        Assert.True(success);
        Assert.Empty(failures);
        Assert.Equal([1, 0], binding.ParameterOf);
    }

    [Fact]
    public void ParamsParameter_AbsorbsTrailingArguments()
    {
        var parameters = Parameters(
            new ArgumentParameter("prefix", true),
            new ArgumentParameter("values", false, isParams: true));

        var success = ArgumentBinder.TryBind([null, null, null], parameters, hasParameterNames: true,
            out var binding, out var failures);

        Assert.True(success);
        Assert.Empty(failures);
        Assert.Equal([0, 1, 1], binding.ParameterOf);
        Assert.Equal([ArgumentBindingKind.Parameter, ArgumentBindingKind.ParamsElement,
            ArgumentBindingKind.ParamsElement], binding.Kinds);
    }

    [Fact]
    public void ParamsElementSources_FindsTrailingParamsArguments()
    {
        var parameters = Parameters(
            new ArgumentParameter("prefix", true),
            new ArgumentParameter("values", false, isParams: true));

        ArgumentBinder.TryBind([null, null, null], parameters, hasParameterNames: true,
            out var binding, out _);

        Assert.Equal([1, 2], ArgumentBinder.ParamsElementSources(binding));
    }

    [Fact]
    public void SingleParamsArraySource_IsRecognizedWhenArrayAcceptsArgument()
    {
        var parameters = Parameters(
            new ArgumentParameter("prefix", true),
            new ArgumentParameter("values", false, isParams: true));

        ArgumentBinder.TryBind([null, null], parameters, hasParameterNames: true,
            out var binding, out _);

        Assert.Equal(1, ArgumentBinder.SingleParamsArraySource(binding, source => source == 1));
    }

    [Fact]
    public void SingleParamsArraySource_IsNotRecognizedForMultipleElements()
    {
        var parameters = Parameters(
            new ArgumentParameter("prefix", true),
            new ArgumentParameter("values", false, isParams: true));

        ArgumentBinder.TryBind([null, null, null], parameters, hasParameterNames: true,
            out var binding, out _);

        Assert.Equal(-1, ArgumentBinder.SingleParamsArraySource(binding, _ => true));
    }

    [Fact]
    public void NamedParamsArgument_BindsTheWholeArray()
    {
        var parameters = Parameters(
            new ArgumentParameter("prefix", true),
            new ArgumentParameter("values", false, isParams: true));

        var success = ArgumentBinder.TryBind([null, "values"], parameters, hasParameterNames: true,
            out var binding, out var failures);

        Assert.True(success);
        Assert.Empty(failures);
        Assert.Equal([0, 1], binding.ParameterOf);
        Assert.Equal(ArgumentBindingKind.ParamsArray, binding.Kinds[1]);
    }

    [Fact]
    public void NamedArguments_WithoutParameterNames_Fail()
    {
        var parameters = Parameters(
            new ArgumentParameter(null, true),
            new ArgumentParameter(null, true));

        var success = ArgumentBinder.TryBind(["left"], parameters, hasParameterNames: false,
            out _, out var failures);

        Assert.False(success);
        var failure = Assert.Single(failures);
        Assert.Equal(ArgumentBindingFailureKind.ParameterNamesMissing, failure.Kind);
    }

    [Fact]
    public void InvalidArguments_ReportEveryFailure()
    {
        var parameters = Parameters(
            new ArgumentParameter("left", true),
            new ArgumentParameter("right", true));

        var success = ArgumentBinder.TryBind(["right", "left", "right", null, "missing"], parameters,
            hasParameterNames: true, out _, out var failures);

        Assert.False(success);
        Assert.Equal([ArgumentBindingFailureKind.DuplicateParameter,
            ArgumentBindingFailureKind.PositionalAfterNamed,
            ArgumentBindingFailureKind.UnknownName], failures.Select(failure => failure.Kind));
    }

    [Fact]
    public void TryBindNames_BindsNamesWithoutRequiredness()
    {
        var success = ArgumentBinder.TryBindNames(["left", "right"], [null, "right"],
            out var binding, out var failures);

        Assert.True(success);
        Assert.Empty(failures);
        Assert.Equal([0, 1], binding.ParameterOf);
    }

    [Fact]
    public void TryBindNames_RejectsTooManyPositionalArguments()
    {
        var success = ArgumentBinder.TryBindNames(["only"], [null, null], out _, out var failures);

        Assert.False(success);
        Assert.Equal([ArgumentBindingFailureKind.TooManyArguments], failures.Select(failure => failure.Kind));
    }

    [Fact]
    public void TryBindNames_RejectsPositionalAfterNamed()
    {
        var success = ArgumentBinder.TryBindNames(["left", "right"], ["right", null], out _, out var failures);

        Assert.False(success);
        Assert.Equal([ArgumentBindingFailureKind.PositionalAfterNamed], failures.Select(failure => failure.Kind));
    }

    [Fact]
    public void TryBindNames_RejectsUnknownAndDuplicateNames()
    {
        var success = ArgumentBinder.TryBindNames(["left", "right"], ["left", "left", "missing"],
            out _, out var failures);

        Assert.False(success);
        Assert.Equal([ArgumentBindingFailureKind.DuplicateParameter,
            ArgumentBindingFailureKind.UnknownName], failures.Select(failure => failure.Kind));
    }

    [Fact]
    public void MissingRequired_ReportsTheParameterName()
    {
        var parameters = Parameters(
            new ArgumentParameter("left", true),
            new ArgumentParameter("right", false));

        var success = ArgumentBinder.TryBind([], parameters, hasParameterNames: true,
            out _, out var failures);

        Assert.False(success);
        var failure = Assert.Single(failures);
        Assert.Equal(ArgumentBindingFailureKind.MissingRequired, failure.Kind);
        Assert.Equal("left", failure.ParameterName);
    }

    [Fact]
    public void TryBindNames_WithShapes_CanAllowMissingRequiredForPartialCalls()
    {
        var parameters = Parameters(
            new ArgumentParameter("left", true),
            new ArgumentParameter("right", false));
        string?[] argumentNames = ["right"];

        Assert.False(ArgumentBinder.TryBindNames(parameters, argumentNames, allowMissingRequired: false,
            out _, out var rejected));
        Assert.Equal([ArgumentBindingFailureKind.MissingRequired], rejected.Select(failure => failure.Kind));

        Assert.True(ArgumentBinder.TryBindNames(parameters, argumentNames, allowMissingRequired: true,
            out var binding, out var failures));
        Assert.Empty(failures);
        Assert.Equal([1], binding.ParameterOf);
    }

    [Fact]
    public void TryBindNames_WithShapes_StillRejectsOtherFailuresWhenMissingRequiredIsAllowed()
    {
        var parameters = Parameters(
            new ArgumentParameter("left", true),
            new ArgumentParameter("right", true));
        string?[] argumentNames = ["missing"];

        Assert.False(ArgumentBinder.TryBindNames(parameters, argumentNames, allowMissingRequired: true,
            out _, out var failures));
        Assert.Contains(failures, failure => failure.Kind == ArgumentBindingFailureKind.UnknownName);
        Assert.Contains(failures, failure => failure.Kind == ArgumentBindingFailureKind.MissingRequired);
    }
}
