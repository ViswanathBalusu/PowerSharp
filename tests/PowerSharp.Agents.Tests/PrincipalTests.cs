// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;

namespace PowerSharp.Agents.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-020")]
public sealed class PrincipalTests
{
    [TestMethod]
    [DataRow("")]
    [DataRow("  ")]
    public void Constructor_IdThatIdentifiesNobody_IsRefused(string id)
    {
        Assert.AreEqual("Id", Assert.Throws<ArgumentException>(() => new Principal(id)).ParamName);
        Assert.AreEqual("Id", Assert.Throws<ArgumentException>(() => TestHost.Ann with { Id = id }).ParamName);
    }

    [TestMethod]
    public void Constructor_HalfOfASurrogatePair_IsRefused()
    {
        // Both would be written as the same bytes. An attribute cannot hold such text.
        foreach (string text in (string[])["a\ud800", "a\udc00", "\udc00\ud800"])
        {
            Assert.AreEqual("Id", Assert.Throws<ArgumentException>(() => new Principal(text)).ParamName);
            Assert.AreEqual("DisplayName", Assert.Throws<ArgumentException>(() => new Principal("a", text)).ParamName);
        }

        _ = new Principal("\ud83d\ude80");
    }

    [TestMethod]
    public void Constructor_TooLong_IsRefusedWithoutTheValue()
    {
        string text = new('x', Principal.MaxIdLength + 1);

        Assert.DoesNotContain("xxxx", Assert.Throws<ArgumentException>(() => new Principal(text)).Message);
        Assert.DoesNotContain("xxxx", Assert.Throws<ArgumentException>(() => new Principal("a", text)).Message);
        _ = new Principal(text[1..], text[..Principal.MaxDisplayNameLength]);
    }

    [TestMethod]
    public void ToString_Always_ShowsNoPersonalData()
    {
        Assert.AreEqual("Principal", TestHost.Ann.ToString());
        string context = new RunContext(TestHost.Ann, "w", "t", "r", ChangeChannel.Web).ToString();
        Assert.DoesNotContain(TestHost.Ann.Id, context);
        Assert.DoesNotContain(TestHost.Ann.DisplayName!, context);
    }
}
