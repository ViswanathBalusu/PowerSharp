// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Fuzz.Targets;
using PowerSharp.Testing;

namespace PowerSharp.Fuzz.Tests;

/// <summary>Tests of the targets of scene construction (T24.28.01, TR-SCN-018) and of the rasterizer (T25.15.03, TR-RAS-012).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class RenderingTargetsTests
{
    private static IFuzzTarget Target(string name)
    {
        Assert.IsTrue(TargetRegistry.CreateDefault().TryGet(name, out IFuzzTarget? target), $"The target '{name}' is not registered.");
        return target;
    }

    [TestMethod]
    [Requirement("TR-SCN-018")]
    [Requirement("TR-RAS-012")]
    [DataRow("scene-build")]
    [DataRow("raster")]
    [Timeout(TestTimeouts.Slow)]
    public void Seeds_PassTheOracle(string name)
    {
        IFuzzTarget target = Target(name);

        foreach (ReadOnlyMemory<byte> seed in target.Seeds)
        {
            Assert.IsLessThanOrEqualTo(FuzzCampaignOptions.DefaultMaxInputLength, seed.Length);
            FuzzExecution execution = Engine.RunInput(target, seed.Span);

            Assert.IsNull(execution.Verdict.Primary, $"{execution.Verdict.Primary?.Kind} {execution.Verdict.Primary?.Message}");
        }
    }

    /// <summary>
    /// Each seed after those of the reader has a slide, the picture of a shape, a master and a layout; its notes page from the notes master and with each of three placements of the notes; and a
    /// handout of each of the nine kinds.
    /// </summary>
    [TestMethod]
    [Requirement("TR-SCN-018")]
    [Requirement("FR-SCN-511")]
    public void SceneSeeds_BuildEveryKindOfPage()
    {
        IFuzzTarget target = Target("scene-build");

        foreach (ReadOnlyMemory<byte> seed in target.Seeds.Skip(PptxSeedPackages.Templates.Count))
        {
            FuzzExecution execution = Engine.RunInput(target, seed.Span);

            Assert.AreEqual(4 + 4 + 9, execution.Result.Elements);
        }
    }
}
