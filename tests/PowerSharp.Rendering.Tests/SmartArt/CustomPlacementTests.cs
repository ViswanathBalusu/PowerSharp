// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Rendering.SmartArt;
using PowerSharp.Rendering.Tests.SmartArt.Oracle;
using PowerSharp.Rendering.Text;
using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.SmartArt;

[TestClass]
[Requirement("FR-SMA-183")]
public sealed class CustomPlacementTests
{
    public static IEnumerable<object[]> Placements => ObservedCases.Names("units/placement");

    // Scales, fixed sizes, offsets, angles, mirrored shapes and moves along a circle, in every kind of container.
    [TestMethod]
    [DynamicData(nameof(Placements))]
    public void CustomPlacement_MovesTheShapesAsInPowerPoint(string name)
    {
        ObservedCases.Check("units/placement", name);
    }

    // Files can hold any number; every shape stays a finite box, and what moves stays in the frame when it fits there.
    [TestMethod]
    [DataRow("lin", int.MaxValue)]
    [DataRow("lin", int.MinValue)]
    [DataRow("lin", 0)]
    [DataRow("lin", -1)]
    [DataRow("cycle", int.MaxValue)]
    [DataRow("cycle", int.MinValue)]
    [DataRow("cycle", 0)]
    [DataRow("composite", int.MaxValue)]
    [DataRow("composite", int.MinValue)]
    [DataRow("snake", int.MaxValue)]
    [DataRow("snake", int.MinValue)]
    public void CustomPlacement_WithExtremeValues_GivesFiniteShapes(string algorithm, int value)
    {
        PointCustomPlacement[] edits =
        [
            new() { SizeX = value },
            new() { SizeY = value },
            new() { ScaleX = value },
            new() { ScaleY = value },
            new() { LinearFactorX = value },
            new() { LinearFactorY = value },
            new() { NeighborFactorX = value },
            new() { NeighborFactorY = value },
            new() { RadialScale = value },
            new() { RadialIncrement = value },
            new() { Angle = value },
            new()
            {
                SizeX = value,
                SizeY = value,
                ScaleX = value,
                ScaleY = value,
                LinearFactorX = value,
                LinearFactorY = value,
                NeighborFactorX = value,
                NeighborFactorY = value,
                RadialScale = value,
                RadialIncrement = value,
                Angle = value,
            },
        ];
        for (int i = 0; i < edits.Length; i++)
        {
            using var diagram = new TestDiagram(
                $"<layoutNode name=\"root\"><alg type=\"{algorithm}\"/><constrLst><constr type=\"w\" for=\"ch\" forName=\"a\" val=\"40\"/><constr type=\"h\" for=\"ch\" forName=\"a\" val=\"20\"/></constrLst>"
                + "<forEach name=\"x1\" axis=\"ch\" ptType=\"node\"><layoutNode name=\"a\"><alg type=\"tx\"/><shape type=\"rect\"/><presOf axis=\"self\"/></layoutNode></forEach></layoutNode>",
                [new SmartArtNodeSpec("One"), new SmartArtNodeSpec("Two"), new SmartArtNodeSpec("Three")],
                "Calibri");
            PresentationInstance item = PresentationTreeBuilder.Build(diagram.Diagram.Data, diagram.Diagram.Definitions!.Layout!).Instances.Where(static item => item.LayoutNode.Name == "a").ElementAt(1);
            item.Existing!.PropertySet!.CustomPlacement = edits[i];

            IReadOnlyList<OutputShape> shapes = diagram.Run(160, 100, SharedFonts.Provider);

            const long Limit = 100_000_000_000;
            foreach (OutputShape shape in shapes)
            {
                string name = FormattableString.Invariant($"edit {i}: {shape.Bounds}");
                Assert.IsTrue(shape.Bounds.Width.Emu is >= 0 and < Limit && shape.Bounds.Height.Emu is >= 0 and < Limit, name);
                Assert.IsTrue(Math.Abs(shape.Bounds.X.Emu) < Limit && Math.Abs(shape.Bounds.Y.Emu) < Limit, name);
            }

            // Offsets do not move a shape out of the frame.
            if (i is >= 4 and <= 7)
            {
                Assert.HasCount(3, shapes);
                Assert.IsTrue(shapes[1].Bounds.X.Emu >= -1 && shapes[1].Bounds.Y.Emu >= -1, shapes[1].Bounds.ToString());
                Assert.IsTrue(shapes[1].Bounds.Right.Emu <= (160 * 36_000) + 1 && shapes[1].Bounds.Bottom.Emu <= (100 * 36_000) + 1, shapes[1].Bounds.ToString());
            }
        }
    }
}
