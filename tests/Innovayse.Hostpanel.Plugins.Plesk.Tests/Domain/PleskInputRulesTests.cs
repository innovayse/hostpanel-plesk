using Innovayse.Hostpanel.Plugins.Plesk.Domain;

namespace Innovayse.Hostpanel.Plugins.Plesk.Tests.Domain;

/// <summary>Tests for <see cref="PleskInputRules"/>: which values never go into a Plesk request.</summary>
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
    public void HasControlCharacter_IsTrue_ForAControlCharacter(string value)
    {
        PleskInputRules.HasControlCharacter(value).Should().BeTrue();
    }

    /// <summary>Ordinary text, markup characters and non-ASCII letters are not control characters.</summary>
    /// <param name="value">The value.</param>
    [Theory]
    [InlineData("")]
    [InlineData("plain value")]
    [InlineData("a<b>&\"'")]
    [InlineData("Ողջույն пароль")]
    public void HasControlCharacter_IsFalse_ForOrdinaryText(string value)
    {
        PleskInputRules.HasControlCharacter(value).Should().BeFalse();
    }
}
