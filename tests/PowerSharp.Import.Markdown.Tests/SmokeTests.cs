// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Import.Markdown.Tests;

// This project does not reference tests/PowerSharp.TestUtilities (yet), so the category is the literal of TestCategories.Unit.
[TestClass]
[TestCategory("Unit")]
public sealed class SmokeTests
{
    [TestMethod]
    public void AssemblyMarker_OwnTestProject_IsReachableAndInternal()
    {
        Assert.AreEqual("PowerSharp.Import.Markdown", typeof(AssemblyMarker).Assembly.GetName().Name);
        Assert.IsFalse(typeof(AssemblyMarker).IsVisible, "AssemblyMarker must stay internal; this project sees it through InternalsVisibleTo.");
    }
}
