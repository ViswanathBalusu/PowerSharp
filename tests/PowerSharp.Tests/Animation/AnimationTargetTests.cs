// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Animation;

/// <summary>The records of targets (T20.06.01).</summary>
[TestClass]
[Requirement("FR-ANI-090")]
[Requirement("FR-ANI-091")]
public sealed class AnimationTargetTests
{
    [TestMethod]
    public void Targets_AreEqualByValue()
    {
        var id = Guid.NewGuid();
        var sound = BlobId.Compute([1]);
        foreach (Func<AnimationTarget> create in new Func<AnimationTarget>[]
        {
            static () => new SlideTarget(),
            static () => new InkTarget(4),
            () => new SoundTarget(sound, "a", true),
            static () => new ShapeTarget(4),
            static () => new ShapeTarget(4, new BackgroundSubTarget()),
            static () => new ShapeTarget(4, new SubShapeSubTarget(5)),
            static () => new ShapeTarget(4, new OleChartSubTarget(OleChartElementKind.Series, 1)),
            static () => new ShapeTarget(4, new ParagraphRangeSubTarget(1, 2)),
            static () => new ShapeTarget(4, new CharacterRangeSubTarget(1, 2)),
            () => new ShapeTarget(4, new DiagramElementSubTarget(id, DiagramBuildStep.Shape)),
            static () => new ShapeTarget(4, new ChartElementSubTarget(1, null, ChartBuildStep.Series)),
        })
        {
            Assert.AreEqual(create(), create());
            Assert.AreEqual(create().GetHashCode(), create().GetHashCode());
            Assert.AreNotEqual(new ShapeTarget(9), create());
        }

        Assert.AreNotEqual<ShapeSubTarget>(new ParagraphRangeSubTarget(1, 2), new CharacterRangeSubTarget(1, 2));
    }

    [TestMethod]
    public void ValuesThatNoTargetHas_AreRefused()
    {
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => new ParagraphRangeSubTarget(2, 1));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => new CharacterRangeSubTarget(2, 1));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => new ChartElementSubTarget(-1, null));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => new ChartElementSubTarget(null, -1));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => new ChartElementSubTarget(null, null, (ChartBuildStep)9));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => new OleChartSubTarget((OleChartElementKind)9));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => new DiagramElementSubTarget(Guid.Empty, (DiagramBuildStep)9));
        _ = Assert.ThrowsExactly<ArgumentException>(static () => new SoundTarget(default));
        Assert.AreEqual(1u, new ParagraphRangeSubTarget(1, 1).End);
    }
}
