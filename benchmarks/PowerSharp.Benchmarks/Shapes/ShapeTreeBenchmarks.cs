// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using PowerSharp.Benchmarks.DocumentModel;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Benchmarks.Shapes;

/// <summary>
/// Times building a tree of 1,000 shapes (NFR-SHP-004) and the scaling of the repair of duplicate shape IDs at load (NFR-SHP-009; T09.24.03,
/// TR-SHP-016).
/// </summary>
public static class ShapeTreeBenchmarks
{
    /// <summary>The time budget of building 1,000 shapes, in milliseconds (NFR-SHP-004).</summary>
    public const double BuildBudgetMilliseconds = 8.0;

    /// <summary>The byte budget of building 1,000 shapes (NFR-SHP-004).</summary>
    public const long BuildBudgetBytes = 2 * 1024 * 1024;

    /// <summary>
    /// The largest ratio of the time per shape of the larger tree to that of the smaller one that still counts as linear (NFR-SHP-009). A quadratic
    /// repair gives the ratio of the sizes, which is 8.
    /// </summary>
    public const double LinearRatioLimit = 3.0;

    /// <summary>Times adding auto shapes to an empty tree.</summary>
    /// <param name="shapes">The shapes.</param>
    /// <param name="runs">The measured runs; the fastest is the result.</param>
    /// <returns>The time and the bytes.</returns>
    public static BudgetResult Build(int shapes = 1000, int runs = 5)
    {
        (double milliseconds, long bytes) = BudgetResult.Best(
            runs,
            static () =>
            {
                var presentation = Presentation.Create();
                _ = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
                return presentation;
            },
            presentation => AddShapes(presentation.Slides[0].Shapes.Shapes, shapes));
        return new BudgetResult(string.Create(CultureInfo.InvariantCulture, $"NFR-SHP-004 build {shapes} shapes"), milliseconds, bytes, BuildBudgetMilliseconds, BuildBudgetBytes);
    }

    /// <summary>Loads a deck whose shapes all have the same ID, at two sizes, and compares the times per shape.</summary>
    /// <param name="shapes">The shapes of the smaller deck; the larger one has eight times as many.</param>
    /// <param name="runs">The measured runs; the fastest is the result.</param>
    /// <returns>The times of the two loads.</returns>
    /// <exception cref="InvalidOperationException">A loaded deck has a duplicate ID.</exception>
    public static RepairScaling Repair(int shapes = 1000, int runs = 3)
    {
        return new RepairScaling(Load(1, runs), shapes, Load(shapes, runs), shapes * 8, Load(shapes * 8, runs));
    }

    internal static void AddShapes(ShapeCollection target, int count)
    {
        for (int i = 0; i < count; i++)
        {
            _ = target.AddAutoShape(PresetShape.Rectangle, new Rect2D(Length.FromPoints(i % 700), Length.FromPoints(i % 400), Length.FromPoints(20), Length.FromPoints(10)));
        }
    }

    private static double Load(int shapes, int runs)
    {
        byte[] deck = DeckWithOneId(shapes);
        using (var check = Presentation.Load(new MemoryStream(deck, writable: false)))
        {
            ShapeTree tree = check.Slides[0].Shapes;
            if (tree.Shapes.Count != shapes || tree.Descendants().Select(static shape => shape.Id).Distinct().Count() != tree.Descendants().Count())
            {
                throw new InvalidOperationException("The loaded deck lacks a shape or has a duplicate ID.");
            }
        }

        return BudgetResult.Best(
            runs,
            () => new MemoryStream(deck, writable: false),
            static stream =>
            {
                using var presentation = Presentation.Load(stream);
                _ = presentation.Slides[0].Shapes.Shapes.Count;
            }).Milliseconds;
    }

    // The minimal deck of literal ECMA-376 XML with one slide of rectangles that all say id="2".
    private static byte[] DeckWithOneId(int shapes)
    {
        OpcBuilder builder = MinimalPptx.CreateBuilder();
        int index = 0;
        while (builder.Parts[index].PartName != MinimalPptx.SlidePartName)
        {
            index++;
        }

        var xml = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n<p:sld xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\" xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"><p:cSld><p:spTree><p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>");
        for (int i = 0; i < shapes; i++)
        {
            _ = xml.Append("<p:sp><p:nvSpPr><p:cNvPr id=\"2\" name=\"Box\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"127000\" cy=\"127000\"/></a:xfrm><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></p:spPr></p:sp>");
        }

        _ = xml.Append("</p:spTree></p:cSld></p:sld>");
        OpcPart original = builder.Parts[index];
        var replacement = new OpcPart(original.PartName, original.ContentType, xml.ToString());
        foreach (OpcRelationship relationship in original.Relationships)
        {
            replacement.Relationships.Add(relationship);
        }

        builder.Parts[index] = replacement;
        return builder.Build();
    }
}

/// <summary>The result of <see cref="ShapeTreeBenchmarks.Repair"/>.</summary>
/// <param name="BaseMilliseconds">The time of the load of a deck with one shape, which every load pays and which is left out of the time per shape.</param>
/// <param name="SmallShapes">The shapes of the smaller deck.</param>
/// <param name="SmallMilliseconds">The time of its load.</param>
/// <param name="LargeShapes">The shapes of the larger deck.</param>
/// <param name="LargeMilliseconds">The time of its load.</param>
public readonly record struct RepairScaling(double BaseMilliseconds, int SmallShapes, double SmallMilliseconds, int LargeShapes, double LargeMilliseconds)
{
    /// <summary>Gets the time per shape of the larger deck divided by that of the smaller one.</summary>
    public double PerShapeRatio => ((LargeMilliseconds - BaseMilliseconds) / LargeShapes) / (Math.Max(SmallMilliseconds - BaseMilliseconds, double.Epsilon) / SmallShapes);

    /// <summary>Gets a value indicating whether the repair scales linearly (NFR-SHP-009).</summary>
    public bool WithinBudget => PerShapeRatio <= ShapeTreeBenchmarks.LinearRatioLimit;

    /// <inheritdoc/>
    public override string ToString()
    {
        return string.Create(
            CultureInfo.InvariantCulture,
            $"NFR-SHP-009 load with duplicate IDs: 1 shape {BaseMilliseconds:0.000} ms, {SmallShapes} shapes {SmallMilliseconds:0.000} ms, {LargeShapes} shapes {LargeMilliseconds:0.000} ms, per-shape ratio {PerShapeRatio:0.00} (limit {ShapeTreeBenchmarks.LinearRatioLimit})");
    }
}
