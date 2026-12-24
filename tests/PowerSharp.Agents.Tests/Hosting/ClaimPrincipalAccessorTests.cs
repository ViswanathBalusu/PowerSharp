// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Claims;
using PowerSharp.Testing;

namespace PowerSharp.Agents.Tests.Hosting;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-003")]
public sealed class ClaimPrincipalAccessorTests
{
    [TestMethod]
    public void User_WhoHasSignedIn_IsThePrincipal()
    {
        Principal? principal = ClaimPrincipalAccessor.Default.GetPrincipal(User("Test", (ClaimTypes.NameIdentifier, "ann-subject"), (ClaimTypes.Name, "Ann Example")));
        Assert.AreEqual(TestHost.Ann, principal);
    }

    [TestMethod]
    public void OtherClaim_IsTakenWhenTheApplicationSaysSo()
    {
        ClaimsPrincipal user = User("Test", (ClaimTypes.NameIdentifier, "one"), ("sub", "two"));
        Assert.AreEqual("two", new ClaimPrincipalAccessor("sub").GetPrincipal(user)?.Id);
        _ = Assert.Throws<ArgumentException>(() => new ClaimPrincipalAccessor(" "));
    }

    [TestMethod]
    public void User_WithoutAUsableId_IsNobody()
    {
        Assert.IsNull(Get(new ClaimsPrincipal()));
        Assert.IsNull(Get(User(null, (ClaimTypes.NameIdentifier, "ann-subject"))), "Nobody has checked it.");
        Assert.IsNull(Get(User("Test", (ClaimTypes.Name, "Ann"))));
        Assert.IsNull(Get(User("Test", (ClaimTypes.NameIdentifier, "  "))));
        Assert.IsNull(Get(User("Test", (ClaimTypes.NameIdentifier, "\ud800"))));
        Assert.IsNull(Get(User("Test", (ClaimTypes.NameIdentifier, new string('a', Principal.MaxIdLength + 1)))));
        Assert.IsNull(Get(User("Test", (ClaimTypes.NameIdentifier, "ann"), (ClaimTypes.NameIdentifier, "bob"))), "It could be either.");
        Assert.AreEqual("ann", Get(User("Test", (ClaimTypes.NameIdentifier, "ann"), (ClaimTypes.NameIdentifier, "ann")))?.Id);
        Assert.IsNull(Get(User("Test", (ClaimTypes.NameIdentifier, "ann"), (ClaimTypes.Name, new string('a', 1_000))))!.DisplayName);
    }

    private static Principal? Get(ClaimsPrincipal user)
    {
        return ClaimPrincipalAccessor.Default.GetPrincipal(user);
    }

    private static ClaimsPrincipal User(string? authentication, params (string Type, string Value)[] claims)
    {
        return new ClaimsPrincipal(new ClaimsIdentity(claims.Select(claim => new Claim(claim.Type, claim.Value)), authentication));
    }
}
