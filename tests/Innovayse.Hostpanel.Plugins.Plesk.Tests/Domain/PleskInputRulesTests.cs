using Innovayse.Hostpanel.Plugins.Plesk.Domain;

namespace Innovayse.Hostpanel.Plugins.Plesk.Tests.Domain;

/// <summary>Tests for <see cref="PleskInputRules"/>: which values are never put into a Plesk request.</summary>
public sealed class PleskInputRulesTests
{
    /// <summary>A control character anywhere in a value makes it unsendable.</summary>
    /// <param name="value">The value.</param>
    [Theory]
    [InlineData("a\nb")]
    [InlineData("a\rb")]
    [InlineData("a\tb")]
    [InlineData("a\0b")]
    [InlineData("a\u0001b")]
    [InlineData("a\u007Fb")]
    [InlineData("a\u0085b")]
    [InlineData("a\uFFFEb")]
    [InlineData("a\uFFFFb")]
    public void IsSendable_IsFalse_ForAControlCharacterOrANonCharacter(string value)
    {
        PleskInputRules.IsSendable(value).Should().BeFalse();
    }

    /// <summary>
    /// A surrogate with no partner makes a value unsendable: the packet writer cannot encode it. The values are built
    /// at run time and checked in one test, because a lone surrogate cannot be a test case's display name.
    /// </summary>
    [Fact]
    public void IsSendable_IsFalse_ForALoneSurrogate()
    {
        var high = '\uD800';
        var low = '\uDC00';
        var values = new[] { $"a{high}b", $"a{high}", $"{low}a", $"a{low}{high}b", $"{high}{high}{low}{high}" };

        values.Should().OnlyContain(value => !PleskInputRules.IsSendable(value));
    }

    /// <summary>
    /// Ordinary text, markup characters, non-ASCII letters and a well formed surrogate pair can be
    /// sent.
    /// </summary>
    /// <param name="value">The value.</param>
    [Theory]
    [InlineData("")]
    [InlineData("plain value")]
    [InlineData("a<b>&\"'")]
    [InlineData("Ողջույն пароль")]
    [InlineData("pair 😀 here")]
    public void IsSendable_IsTrue_ForOrdinaryText(string value)
    {
        PleskInputRules.IsSendable(value).Should().BeTrue();
    }
}
