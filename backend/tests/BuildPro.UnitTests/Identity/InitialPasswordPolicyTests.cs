using BuildPro.Application.Identity;

namespace BuildPro.UnitTests.Identity;

public sealed class InitialPasswordPolicyTests
{
    [Theory]
    [InlineData("Granite-Harbor-Lantern-4471", null)]
    [InlineData("كلمة-مرور-عربية-طويلة-2026", null)]
    [InlineData("", InitialPasswordPolicy.TooShort)]
    [InlineData(null, InitialPasswordPolicy.TooShort)]
    [InlineData("Short-Secret-1", InitialPasswordPolicy.TooShort)]
    [InlineData(" Granite-Harbor-Lantern-4471", InitialPasswordPolicy.SurroundingWhitespace)]
    [InlineData("Granite-Harbor-Lantern-4471 ", InitialPasswordPolicy.SurroundingWhitespace)]
    [InlineData("Granite\u0000Harbor-Lantern-4471", InitialPasswordPolicy.InvalidCharacters)]
    [InlineData("Granite​Harbor-Lantern-4471", InitialPasswordPolicy.InvalidCharacters)]
    [InlineData("PasswordPassword", InitialPasswordPolicy.Common)]
    [InlineData("newcomer@example.test", InitialPasswordPolicy.MatchesIdentity)]
    [InlineData("NEWCOMER-LOCALPART", null)]
    [InlineData("Synthetic Newcomer Person", InitialPasswordPolicy.MatchesIdentity)]
    public void Applies_the_approved_rules(string? password, string? expected) =>
        Assert.Equal(expected, InitialPasswordPolicy.Problem(password, "newcomer@example.test", "Synthetic Newcomer Person"));

    [Fact]
    public void Counts_unicode_scalars_and_bounds_the_length()
    {
        Assert.Null(InitialPasswordPolicy.Problem(new string('a', 14) + "😀", "x@example.test", "X"));
        Assert.Equal(InitialPasswordPolicy.TooLong, InitialPasswordPolicy.Problem(new string('a', 129), "x@example.test", "X"));
        Assert.Null(InitialPasswordPolicy.Problem(new string('a', 128), "x@example.test", "X"));
        Assert.Equal(InitialPasswordPolicy.InvalidCharacters, InitialPasswordPolicy.Problem(new string('a', 15) + "\uD800", "x@example.test", "X"));
        Assert.Equal(InitialPasswordPolicy.MatchesIdentity, InitialPasswordPolicy.Problem("localpart-is-long", "localpart-is-long@example.test", "X"));
    }
}
