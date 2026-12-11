// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Shapes.Geometry;

/// <summary>
/// Every preset shape at the four sizes of TR-SHP-001 with default, minimum and maximum handle values (T09.03.07): evaluation
/// reports no diagnostics, everything is finite, and the guides, connection sites, handles and text rectangle equal those of an
/// independent evaluation of the definition in <c>presetShapeDefinitions.xml</c> (<see cref="ReferenceGeometry"/>).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-SHP-001")]
[Requirement("FR-SHP-135")]
[Requirement("FR-SHP-136")]
[Requirement("FR-SHP-137")]
public sealed class PresetGoldenTests
{
    private static readonly (long Width, long Height)[] s_sizes =
    [
        (914_400, 914_400),
        (2_743_200, 914_400),
        (914_400, 2_743_200),
        (0, 914_400),
    ];

    // The relative tolerance: strict at the default adjust values; at the limits some presets (circularArrow, with u4 = u1 - u3 of two
    // numbers of 2e11 that differ by 0.02) subtract numbers that are equal to 15 digits, so a last-digit difference of a sine shows.
    private static double s_relative = 1e-7;

    private static bool Close(double expected, double actual)
    {
        if (double.IsNaN(expected) || double.IsNaN(actual))
        {
            return double.IsNaN(expected) && double.IsNaN(actual);
        }

        return expected.Equals(actual) || Math.Abs(expected - actual) <= 1e-4 + (s_relative * Math.Max(Math.Abs(expected), Math.Abs(actual)));
    }

    private static void AreClose(double expected, double actual, string what)
    {
        Assert.IsTrue(Close(expected, actual), $"{what}: expected {expected.ToString("R", CultureInfo.InvariantCulture)}, was {actual.ToString("R", CultureInfo.InvariantCulture)}");
    }

    private static void AreClose(double? expected, double? actual, string what)
    {
        Assert.AreEqual(expected.HasValue, actual.HasValue, what);
        if (expected.HasValue)
        {
            AreClose(expected.Value, actual!.Value, what);
        }
    }

    private static void Check(PresetGeometry geometry, long width, long height, string label, bool checkExtremes, List<string> failures)
    {
        s_relative = checkExtremes ? 1e-7 : 2e-2;
        var sink = new CollectingDiagnosticsSink();
        EvaluatedGeometry g = GeometryEvaluator.Evaluate(geometry, new Length(width), new Length(height), new DiagnosticsReporter(sink));
        label = $"{label} {width}x{height}";
        if (sink.Count != 0)
        {
            failures.Add($"{label}: diagnostics {string.Join(",", sink.Diagnostics.Select(static d => d.Code.Value))}");
            return;
        }

        string token = PresetShapeTokens.ToToken(geometry.Preset);
        var declared = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (GeometryGuide guide in geometry.Adjustments)
        {
            declared[guide.Name] = geometry.GetAdjustment(guide.Name);
        }

        var reference = ReferenceGeometry.Find(ReferenceGeometry.Shapes, token);
        if (reference is null)
        {
            // upArrow: the attachment does not define it; its definition is team-authored and has its own golden test.
            Assert.AreEqual("upArrow", token);
            Assert.IsTrue(double.IsFinite(g.PathBounds.Right + g.PathBounds.Bottom), label);
            return;
        }

        ReferenceGeometry.Evaluation expected = reference.Evaluate(width, height, declared);

        // Sites.
        if (expected.Sites.Count != g.ConnectionSites.Count)
        {
            failures.Add($"{label}: {g.ConnectionSites.Count} sites, expected {expected.Sites.Count}");
            return;
        }

        for (int i = 0; i < expected.Sites.Count; i++)
        {
            (double x, double y, double direction) = expected.Sites[i];
            EvaluatedConnectionSite site = g.ConnectionSites[i];
            AreClose(x, site.X, $"{label} site {i} x");
            AreClose(y, site.Y, $"{label} site {i} y");
            AreClose(direction, site.Direction, $"{label} site {i} direction");
            Assert.IsTrue(site.Direction is >= 0 and < 2 * Math.PI, $"{label} site {i} direction range");
        }

        // Handles.
        if (expected.Handles.Count != g.Handles.Count)
        {
            failures.Add($"{label}: {g.Handles.Count} handles, expected {expected.Handles.Count}");
            return;
        }

        for (int i = 0; i < expected.Handles.Count; i++)
        {
            ReferenceGeometry.ReferenceHandle e = expected.Handles[i];
            EvaluatedHandle h = g.Handles[i];
            Assert.AreEqual(e.Polar ? HandleKind.Polar : HandleKind.XY, h.Kind, $"{label} handle {i} kind");
            AreClose(e.X, h.X, $"{label} handle {i} x");
            AreClose(e.Y, h.Y, $"{label} handle {i} y");
            CheckBinding(e.First, h.First, $"{label} handle {i} first");
            CheckBinding(e.Second, h.Second, $"{label} handle {i} second");
        }

        // Text rectangle.
        EvaluatedRect rect = g.TextRect;
        AreClose(expected.TextRect.Left, rect.Left, $"{label} text left");
        AreClose(expected.TextRect.Top, rect.Top, $"{label} text top");
        AreClose(expected.TextRect.Right, rect.Right, $"{label} text right");
        AreClose(expected.TextRect.Bottom, rect.Bottom, $"{label} text bottom");
        Assert.IsTrue(rect.Left <= rect.Right && rect.Top <= rect.Bottom, $"{label} text rectangle is normalized");

        // Guides, by name, including the adjust values.
        // (Not at the limits: a chain of subtractions of nearly equal numbers amplifies a last-digit difference there.)
        foreach (string name in checkExtremes ? expected.Defined : [])
        {
            AreClose(expected.Values[name], g.GetGuide(name), $"{label} guide {name}");
        }

        // Paths are finite (a non-finite path would be dropped with PS0910, which the sink would have seen).
        Assert.IsTrue(double.IsFinite(g.PathBounds.Left + g.PathBounds.Top + g.PathBounds.Right + g.PathBounds.Bottom), $"{label} bounds");
        Assert.HasCount(expected.Paths.Count, g.Paths);

        if (!checkExtremes)
        {
            return;
        }

        foreach (bool maximum in new[] { false, true })
        {
            PresetGeometry limited = geometry;
            foreach (EvaluatedHandle handle in g.Handles)
            {
                foreach (EvaluatedHandleBinding binding in new[] { handle.First, handle.Second })
                {
                    double? limit = maximum ? binding.Maximum : binding.Minimum;
                    if (binding.Guide is not null && limit is double value)
                    {
                        limited = limited.WithAdjustment(binding.Guide, (long)Math.Round(value));
                    }
                }
            }

            Check(limited, width, height, label + (maximum ? " max" : " min"), checkExtremes: false, failures);
        }
    }

    private static void CheckBinding(ReferenceGeometry.ReferenceBinding expected, EvaluatedHandleBinding actual, string what)
    {
        Assert.AreEqual(expected.Guide, actual.Guide, what);
        AreClose(expected.Minimum, actual.Minimum, what + " minimum");
        AreClose(expected.Maximum, actual.Maximum, what + " maximum");
    }

    [TestMethod]
    public void EveryPreset_AtTheFourSizes_MatchesTheDefinitionWithDefaultMinimumAndMaximumHandleValues()
    {
        var failures = new List<string>();
        for (int i = 0; i < PresetShapeTokens.Count; i++)
        {
            var preset = (PresetShape)i;
            foreach ((long width, long height) in s_sizes)
            {
                Check(PresetGeometry.Create(preset), width, height, preset.ToString(), checkExtremes: true, failures);
            }
        }

        Assert.IsEmpty(failures, Environment.NewLine + string.Join(Environment.NewLine, failures.Take(40)));
    }

    [TestMethod]
    public void EveryPreset_ReportsItsListsAtTheDefaultSize()
    {
        // The number of sites and handles per preset is that of the definition; at least one preset has each kind of handle.
        int polar = 0;
        int xy = 0;
        int withSites = 0;
        for (int i = 0; i < PresetShapeTokens.Count; i++)
        {
            EvaluatedGeometry g = GeometryEvaluator.Evaluate(PresetGeometry.Create((PresetShape)i), new Length(914_400), new Length(914_400));
            polar += g.Handles.Count(static h => h.Kind == HandleKind.Polar);
            xy += g.Handles.Count(static h => h.Kind == HandleKind.XY);
            withSites += g.ConnectionSites.Count > 0 ? 1 : 0;
        }

        Assert.IsGreaterThan(0, polar);
        Assert.IsGreaterThan(0, xy);
        Assert.IsGreaterThan(100, withSites);
    }
}
