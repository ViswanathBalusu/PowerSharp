// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Graphics.Backends;
using PowerSharp.Testing;

namespace PowerSharp.Graphics.Tests.Backends;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-070")]
public sealed class BackendCapabilitiesTests
{
    [TestMethod]
    public void Flags_MatchSpec03Section5()
    {
        int[] values = [0, 1, 2, 4, 8, 16, 32, 64, 128, 256, 512, 1024, 2048, 4096];
        BackendCapabilities[] members =
        [
            BackendCapabilities.None,
            BackendCapabilities.BlendModes,
            BackendCapabilities.SoftMasks,
            BackendCapabilities.Effects,
            BackendCapabilities.RectGradients,
            BackendCapabilities.ShapeGradients,
            BackendCapabilities.PatternPaint,
            BackendCapabilities.ImageTiling,
            BackendCapabilities.TextAsGlyphs,
            BackendCapabilities.Links,
            BackendCapabilities.StructureTags,
            BackendCapabilities.Isolation,
            BackendCapabilities.SweepGradients,
            BackendCapabilities.CompositeOperators,
        ];

        CollectionAssert.AreEqual(values, members.Select(member => (int)member).ToArray());
        CollectionAssert.AreEqual(members, Enum.GetValues<BackendCapabilities>());
        Assert.AreEqual(typeof(int), Enum.GetUnderlyingType(typeof(BackendCapabilities)));
        Assert.IsTrue(typeof(BackendCapabilities).IsDefined(typeof(FlagsAttribute), inherit: false));
    }

    [TestMethod]
    public void Flags_EveryNonZeroMemberIsASingleBitSoTheyCombine()
    {
        BackendCapabilities all = BackendCapabilities.None;
        foreach (BackendCapabilities member in Enum.GetValues<BackendCapabilities>().Where(m => m != BackendCapabilities.None))
        {
            Assert.AreEqual(1, int.PopCount((int)member), member.ToString());
            Assert.AreEqual(BackendCapabilities.None, all & member, member + " overlaps an earlier flag.");
            all |= member;
        }

        Assert.AreEqual(8191, (int)all);
        Assert.IsTrue(all.HasFlag(BackendCapabilities.Effects));
        Assert.IsFalse(BackendCapabilities.Links.HasFlag(BackendCapabilities.StructureTags));
    }
}
