using Shouldly;
using Xunit;

namespace ParaDraft.Core.Tests;

public class AppVersionComparerTests
{
    [Theory]
    [InlineData(null, "")]
    [InlineData("", "")]
    [InlineData("v1.2.3", "1.2.3")]
    [InlineData("V0.1.0+abc123", "0.1.0")]
    [InlineData("1.0.0-beta.1+sha.42", "1.0.0-beta.1")]
    public void Normalize_StripsPrefixAndBuildMetadata(string? raw, string expected) =>
        AppVersionComparer.Normalize(raw).ShouldBe(expected);

    [Theory]
    [InlineData("0.1.0", "0.1.1", true)]
    [InlineData("0.1.0", "0.2.0", true)]
    [InlineData("0.1.0", "1.0.0", true)]
    [InlineData("0.1.0", "0.1.0", false)]
    [InlineData("0.2.0", "0.1.9", false)]
    [InlineData("1.0.0-beta.1", "1.0.0-beta.2", true)]
    [InlineData("1.0.0-beta.2", "1.0.0", true)]
    [InlineData("1.0.0", "1.0.0-rc.1", false)]
    [InlineData("v0.1.0+build", "v0.1.1", true)]
    [InlineData("invalid", "0.1.0", false)]
    public void IsNewerVersion_ComparesSemVerCorrectly(string current, string candidate, bool expected) =>
        AppVersionComparer.IsNewerVersion(current, candidate).ShouldBe(expected);
}
