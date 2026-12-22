using Socordia.Semantics.Binding;
using Xunit;

namespace CompilerCompatibility.Tests;

public class OverloadPickerTests
{
    [Fact]
    public void EmptyCandidates_ReturnNull()
    {
        Assert.Null(OverloadPicker.PickExactFirst<string>([], _ => true));
    }

    [Fact]
    public void ExactCandidate_WinsOverEarlierConversionCandidate()
    {
        var picked = OverloadPicker.PickExactFirst(["conversion", "exact"], candidate => candidate == "exact");

        Assert.Equal("exact", picked);
    }

    [Fact]
    public void WithoutExactCandidate_TheFirstCandidateIsUsed()
    {
        var picked = OverloadPicker.PickExactFirst(["first", "second"], _ => false);

        Assert.Equal("first", picked);
    }

    [Fact]
    public void ExactMatches_ReturnEveryExactCandidate()
    {
        var exact = OverloadPicker.ExactMatches(["conversion", "exact", "other"], candidate => candidate != "conversion");

        Assert.Equal(["exact", "other"], exact);
    }

    [Fact]
    public void ExactMatches_WithoutExactCandidate_AreEmpty()
    {
        Assert.Empty(OverloadPicker.ExactMatches(["first", "second"], _ => false));
    }
}
