// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Blobs;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Options;

/// <summary>
/// Tests that <see cref="LoadOptions"/> exposes <see cref="SourceAccess"/> as <c>SourceAccess</c> (T01.07.03, FR-ARC-041, spec 07
/// section 3.4, spec 05 section 3.6).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class SourceAccessCompositionTests
{
    [TestMethod]
    [Requirement("FR-ARC-041")]
    public void SourceAccess_Default_IsKeepOpen()
    {
        Assert.AreEqual(SourceAccess.KeepOpen, new LoadOptions().SourceAccess);
    }

    [TestMethod]
    [Requirement("FR-ARC-041")]
    public void With_SourceAccess_CopiesAndLeavesTheOriginalUnchanged()
    {
        var original = new LoadOptions();

        LoadOptions changed = original with { SourceAccess = SourceAccess.CopyToTemp };

        Assert.AreEqual(SourceAccess.CopyToTemp, changed.SourceAccess);
        Assert.AreEqual(SourceAccess.KeepOpen, original.SourceAccess);
        Assert.AreNotEqual(original, changed);
        Assert.AreEqual(changed, original with { SourceAccess = SourceAccess.CopyToTemp });
        changed.Validate();
    }

    [TestMethod]
    [Requirement("FR-ARC-041")]
    public void Validate_AcceptsEveryMemberAndRejectsOtherValuesNamingTheProperty()
    {
        foreach (SourceAccess access in Enum.GetValues<SourceAccess>())
        {
            (new LoadOptions { SourceAccess = access }).Validate();
        }

        ArgumentException exception = Assert.Throws<ArgumentException>(new LoadOptions { SourceAccess = (SourceAccess)9 }.Validate);

        Assert.AreEqual("SourceAccess", exception.ParamName);
    }
}
