// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Media;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Operations.Media;
using static PowerSharp.Tests.Agent.Lint.Media.MediaLintDecks;

namespace PowerSharp.Tests.Agent.Lint.Media;

/// <summary>T15.19.05: every rule of media and objects that suggests operations has its finding cleared by applying them (TR-MED-013).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-MED-013")]
public sealed class MediaLintFixVerificationTests
{
    [TestMethod]
    public void Psl1506_DeletingTheControlClearsIt()
    {
        Verify("PSL1506", static () => Control(present: true), static () => Control(present: false), fixes: true);
    }

    [TestMethod]
    public void Psl1507_TheIconFormClearsIt()
    {
        Verify("PSL1507", static () => Ole(asIcon: false), static () => Ole(asIcon: true), fixes: true);
    }

    [TestMethod]
    public void Psl1508_AVisibleTargetClearsIt()
    {
        Verify("PSL1508", static () => Zoom(hidden: true), static () => Zoom(hidden: false), fixes: true);
    }

    [TestMethod]
    public void Psl1510_TheSuggestedTrimAndBookmarksClearIt()
    {
        Verify("PSL1510", static () => Film(static film =>
        {
            _ = film.AddBookmark("early", TimeSpan.FromSeconds(1));
            film.Trim = new MediaTrim(TimeSpan.FromSeconds(5), TimeSpan.Zero);
        }), static () => MediaOps.Deck(), fixes: true);
    }
}
