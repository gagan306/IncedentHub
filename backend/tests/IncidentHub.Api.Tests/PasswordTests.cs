using IncidentHub.Api.Common;

namespace IncidentHub.Api.Tests;

public class PasswordTests
{
    [Fact]
    public void Hash_is_verifiable_and_not_plain_text()
    {
        var hash = Passwords.Hash("a-long-password");

        Assert.DoesNotContain("a-long-password", hash);
        Assert.True(Passwords.Verify("a-long-password", hash));
        Assert.False(Passwords.Verify("another-password", hash));
    }

    [Fact]
    public void Same_password_gets_different_hashes()
    {
        Assert.NotEqual(Passwords.Hash("same-password"), Passwords.Hash("same-password"));
    }

    [Fact]
    public void Invalid_stored_hash_is_rejected()
    {
        Assert.False(Passwords.Verify("password", "not-a-real-hash"));
    }
}
