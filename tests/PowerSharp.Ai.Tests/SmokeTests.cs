// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;

namespace PowerSharp.Ai.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("IR-ARC-001")]
public sealed class SmokeTests
{
    /// <summary>Compiles the paths that every test uses once, so that the first test does not pay for them out of its own time limit.</summary>
    [AssemblyInitialize]
    public static async Task WarmUpAsync(TestContext context)
    {
        using TestSession test = await TestSession.CreateAsync();
        _ = await test.InvokeAsync("render_slide", "{\"slide\":\"slide#1\",\"maxLongEdge\":64}");
        await test.Session.SaveAsync(test.Deck, Stream.Null, DocumentFormat.Pptx, cancellationToken: context.CancellationToken);
    }

    [TestMethod]
    public void AssemblyMarker_OwnTestProject_IsReachableAndInternal()
    {
        Assert.AreEqual("PowerSharp.Ai", typeof(AssemblyMarker).Assembly.GetName().Name);
        Assert.IsFalse(typeof(AssemblyMarker).IsVisible, "AssemblyMarker must stay internal; this project sees it through InternalsVisibleTo.");
    }
}
