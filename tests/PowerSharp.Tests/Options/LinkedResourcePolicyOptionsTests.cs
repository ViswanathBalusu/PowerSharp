// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Resources;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Options;

/// <summary>Tests of the linked-resource policy of the save options (T05.11.01, spec 05 section 3.5).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DIA-243")]
public sealed class LinkedResourcePolicyOptionsTests
{
    private static readonly string[] s_expectedNames = ["KeepLinks", "EmbedResolved"];

    [TestMethod]
    public void Policy_HasExactlyKeepLinksAndEmbedResolved()
    {
        // Spec 05 section 3.5: public enum LinkedResourceSavePolicy { KeepLinks, EmbedResolved }.
        string[] names = Enum.GetNames<LinkedResourceSavePolicy>();

        CollectionAssert.AreEqual(s_expectedNames, names);
        Assert.AreEqual(0, (int)LinkedResourceSavePolicy.KeepLinks);
        Assert.AreEqual(1, (int)LinkedResourceSavePolicy.EmbedResolved);
    }

    [TestMethod]
    public void LinkedResources_Default_IsKeepLinks()
    {
        Assert.AreEqual(LinkedResourceSavePolicy.KeepLinks, new SaveOptions().LinkedResources);
        Assert.AreEqual(default(LinkedResourceSavePolicy), new SaveOptions().LinkedResources);
    }

    [TestMethod]
    public void With_LinkedResources_CopiesAndLeavesTheOriginalAndOtherMembersUnchanged()
    {
        var clock = new TestClock();
        SaveOptions original = new() { TimeProvider = clock, UpdateModifiedTime = true };

        SaveOptions copy = original with { LinkedResources = LinkedResourceSavePolicy.EmbedResolved };

        Assert.AreEqual(LinkedResourceSavePolicy.EmbedResolved, copy.LinkedResources);
        Assert.AreEqual(LinkedResourceSavePolicy.KeepLinks, original.LinkedResources);
        Assert.AreSame(clock, copy.TimeProvider);
        Assert.IsTrue(copy.UpdateModifiedTime);
    }

    [TestMethod]
    public void Equality_DiffersByPolicy()
    {
        SaveOptions embed = new() { LinkedResources = LinkedResourceSavePolicy.EmbedResolved };

        Assert.AreEqual(new SaveOptions(), new SaveOptions { LinkedResources = LinkedResourceSavePolicy.KeepLinks });
        Assert.AreEqual(embed, new SaveOptions { LinkedResources = LinkedResourceSavePolicy.EmbedResolved });
        Assert.AreNotEqual(new SaveOptions(), embed);
    }

    [TestMethod]
    public void Validate_EveryDefinedPolicy_DoesNotThrow()
    {
        new SaveOptions { LinkedResources = LinkedResourceSavePolicy.KeepLinks }.Validate();
        new SaveOptions { LinkedResources = LinkedResourceSavePolicy.EmbedResolved }.Validate();
    }

    [TestMethod]
    public void Validate_UndefinedPolicy_ThrowsArgumentExceptionNamingTheProperty()
    {
        SaveOptions options = new() { LinkedResources = (LinkedResourceSavePolicy)2 };

        ArgumentException thrown = Assert.Throws<ArgumentException>(options.Validate);

        Assert.AreEqual("LinkedResources", thrown.ParamName);
        StringAssert.Contains(thrown.Message, "LinkedResourceSavePolicy", StringComparison.Ordinal);
    }

    [TestMethod]
    public void LinkedResources_IsAMemberOfSaveOptionsOnly()
    {
        // The policy is a save-time choice (FR-DIA-243); loading never embeds anything.
        Assert.IsNull(typeof(LoadOptions).GetProperty("LinkedResources"));
        Assert.IsNotNull(typeof(SaveOptions).GetProperty("LinkedResources"));
    }
}
