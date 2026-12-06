using Blackwing.Api.Features.Accounts;
using Blackwing.Persistence.Identity;

namespace Blackwing.UnitTests;

public sealed class AccountRulesTests
{
    [Theory]
    [InlineData("  Carlos  ", "Carlos")]
    [InlineData("Á", "Á")]
    public void Display_names_are_trimmed(string input, string expected)
    {
        Assert.True(AccountRules.TryNormalizeDisplayName(input, out var normalized));
        Assert.Equal(expected, normalized);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Empty_display_names_are_rejected(string? input) =>
        Assert.False(AccountRules.TryNormalizeDisplayName(input, out _));

    [Fact]
    public void Display_names_longer_than_the_limit_are_rejected() =>
        Assert.False(AccountRules.TryNormalizeDisplayName(new string('a', BlackwingUser.MaximumDisplayNameLength + 1), out _));

    [Theory]
    [InlineData("admin", BlackwingRoles.Admin)]
    [InlineData(" User ", BlackwingRoles.User)]
    public void Roles_parse_case_insensitively(string input, string expected)
    {
        Assert.True(AccountRules.TryParseRole(input, out var role));
        Assert.Equal(expected, role);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Owner")]
    public void Unknown_roles_are_rejected(string? input) => Assert.False(AccountRules.TryParseRole(input, out _));

    [Fact]
    public void User_names_are_required_and_bounded()
    {
        Assert.NotNull(AccountRules.ValidateUserName(" "));
        Assert.NotNull(AccountRules.ValidateUserName(new string('a', AccountRules.MaximumUserNameLength + 1)));
        Assert.Null(AccountRules.ValidateUserName("lucia"));
    }
}
