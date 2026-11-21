using Innovayse.Hostpanel.Plugins.Plesk.Domain;

namespace Innovayse.Hostpanel.Plugins.Plesk.Tests.Domain;

/// <summary>Tests for <see cref="PleskTargetPath"/>: only a path inside the panel is accepted.</summary>
public sealed class PleskTargetPathTests
{
    /// <summary>A host relative path, with or without a query, is a panel page.</summary>
    /// <param name="path">The path.</param>
    [Theory]
    [InlineData("/")]
    [InlineData("/smb/web/overview")]
    [InlineData("/admin/customer/list?x=1")]
    [InlineData("/a..b/c")]
    public void IsValid_AcceptsAPathInsideThePanel(string path)
    {
        PleskTargetPath.IsValid(path).Should().BeTrue();
    }

    /// <summary>
    /// An address, an authority, a climbing path or a value the packet cannot carry is not a panel page.
    /// </summary>
    /// <param name="path">The refused value.</param>
    [Theory]
    [InlineData("")]
    [InlineData("smb/web")]
    [InlineData("https://example.com/")]
    [InlineData("//example.com/x")]
    [InlineData("/a/../b")]
    [InlineData("/..")]
    [InlineData("/a\\b")]
    [InlineData("/a\nb")]
    [InlineData("/a\u0000b")]
    public void IsValid_RefusesWhatIsNotAPathInsideThePanel(string path)
    {
        PleskTargetPath.IsValid(path).Should().BeFalse();
    }

    /// <summary>The longest path is accepted and one character more is not.</summary>
    [Fact]
    public void IsValid_CapsTheLength()
    {
        PleskTargetPath.IsValid("/" + new string('a', PleskTargetPath.MaxLength - 1)).Should().BeTrue();
        PleskTargetPath.IsValid("/" + new string('a', PleskTargetPath.MaxLength)).Should().BeFalse();
    }

    /// <summary>A missing path is a programming error, not a refusal.</summary>
    [Fact]
    public void IsValid_Throws_WhenThePathIsNull()
    {
        var act = () => PleskTargetPath.IsValid(null!);

        act.Should().Throw<ArgumentNullException>();
    }
}
