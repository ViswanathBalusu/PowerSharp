// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;

namespace PowerSharp.Packaging.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("IR-ARC-001")]
public sealed class SmokeTests
{
    [TestMethod]
    public void AssemblyMarker_OwnTestProject_IsReachableAndInternal()
    {
        Assert.AreEqual("PowerSharp.Packaging", typeof(AssemblyMarker).Assembly.GetName().Name);
        Assert.IsFalse(typeof(AssemblyMarker).IsVisible, "AssemblyMarker must stay internal; this project sees it through InternalsVisibleTo.");
    }
}
