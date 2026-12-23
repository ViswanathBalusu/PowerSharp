// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Shapes.Geometry;

/// <summary>
/// Handle inversion (FR-SHP-138, T09.26.01): for every handle of every preset the handle is put where a quarter, half and three quarters of its range put it,
/// and the solved geometry has it there again.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-138")]
public sealed class HandleSolverTests
{
    private static readonly Size2D s_size = new(new Length(2_000_000), new Length(1_200_000));

    [TestMethod]
    public void EveryPresetHandle_ReturnsToThePositionsOfItsRange()
    {
        List<string> missed = [];
        int solved = 0;
        foreach (PresetShape preset in Enum.GetValues<PresetShape>())
        {
            if (preset == PresetShape.Unknown)
            {
                continue;
            }

            var geometry = new PresetGeometry(preset, []);
            IReadOnlyList<EvaluatedHandle> handles = Handles(geometry);
            for (int h = 0; h < handles.Count; h++)
            {
                foreach (double share in new[] { 0.25, 0.5, 0.75 })
                {
                    PresetGeometry moved = geometry;
                    foreach (bool first in new[] { true, false })
                    {
                        EvaluatedHandleBinding binding = first ? Handles(moved)[h].First : Handles(moved)[h].Second;
                        if (binding is { Guide: { } name, Minimum: { } minimum, Maximum: { } maximum })
                        {
                            moved = moved.WithAdjustment(name, (long)(minimum + ((maximum - minimum) * share)));
                        }
                    }

                    EvaluatedHandle target = Handles(moved)[h];
                    var point = new Point2D(new Length((long)Math.Round(target.X)), new Length((long)Math.Round(target.Y)));
                    EvaluatedHandle result = Handles(geometry.WithHandlePosition(h, point, s_size))[h];
                    solved++;

                    // A point rounded to whole EMU and whole adjust values leave a few EMU on a handle whose value moves it by more than one.
                    if (Math.Abs(result.X - point.X.Emu) > 40 || Math.Abs(result.Y - point.Y.Emu) > 40)
                    {
                        missed.Add(string.Create(CultureInfo.InvariantCulture, $"{preset} handle {h} at {share}: ({result.X:0}, {result.Y:0}) for ({point.X.Emu}, {point.Y.Emu})"));
                    }
                }
            }
        }

        Assert.IsGreaterThan(300, solved);
        Assert.IsEmpty(missed, missed.Count + " of " + solved + ": " + string.Join("; ", missed.Take(40)));
    }

    [TestMethod]
    public void APointOutsideTheRange_StopsAtTheLimit()
    {
        var geometry = new PresetGeometry(PresetShape.RoundRectangle, []);

        PresetGeometry result = geometry.WithHandlePosition(0, new Point2D(new Length(5_000_000), Length.Zero), s_size);

        // The radius handle of a rounded rectangle ends at half the shorter side.
        Assert.AreEqual(600_000, Handles(result)[0].X, 40);
    }

    [TestMethod]
    public void AHandleThatDoesNotExist_Throws()
    {
        var geometry = new PresetGeometry(PresetShape.Rectangle, []);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => geometry.WithHandlePosition(0, default, s_size));
    }

    private static IReadOnlyList<EvaluatedHandle> Handles(PresetGeometry geometry)
    {
        return GeometryEvaluator.Evaluate(geometry, s_size.Width, s_size.Height).Handles;
    }
}
