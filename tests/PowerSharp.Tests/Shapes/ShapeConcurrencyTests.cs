// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Shapes;

/// <summary>
/// Eight threads evaluate the geometry, the transforms and the bounds of the same unmodified deck at once and get what one thread gets (NFR-SHP-008,
/// T09.24.04).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("NFR-SHP-008")]
public sealed class ShapeConcurrencyTests
{
    private const int Threads = 8;

    private const int Decks = 4;

    private const int ReadsPerThread = 5;

    [TestMethod]
    [Timeout(120_000)]
    public void EightReaders_GetTheSameGeometryTransformsAndBounds()
    {
        for (int deck = 0; deck < Decks; deck++)
        {
            // A new deck each time, so that the threads start on caches that are empty.
            using Presentation presentation = Deck();
            string[] results = new string[Threads];
            var errors = new Exception?[Threads];
            using var start = new Barrier(Threads);
            Thread[] threads = [.. Enumerable.Range(0, Threads).Select(index => new Thread(() =>
            {
                try
                {
                    start.SignalAndWait();
                    string first = Read(presentation);
                    for (int read = 1; read < ReadsPerThread; read++)
                    {
                        if (!string.Equals(first, Read(presentation), StringComparison.Ordinal))
                        {
                            throw new InvalidOperationException("Two reads of one thread differ.");
                        }
                    }

                    results[index] = first;
                }
                catch (Exception error)
                {
                    errors[index] = error;
                }
            }))];
            Array.ForEach(threads, static thread => thread.Start());
            Array.ForEach(threads, static thread => thread.Join());

            CollectionAssert.AreEqual(new Exception?[Threads], errors, string.Join(Environment.NewLine, errors.Select(static error => error?.ToString())));
            using Presentation alone = Deck();
            string expected = Read(alone);
            foreach (string result in results)
            {
                Assert.AreEqual(expected, result);
            }
        }
    }

    private static Presentation Deck()
    {
        var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        ShapeTree tree = slide.Shapes;
        PresetShape[] presets = [.. Enum.GetValues<PresetShape>().Where(static preset => preset != PresetShape.Unknown)];
        for (int i = 0; i < presets.Length; i++)
        {
            _ = tree.Shapes.AddAutoShape(presets[i], new Rect2D(Length.FromPoints(i * 3 % 600), Length.FromPoints(i * 7 % 400), Length.FromPoints(40 + (i % 30)), Length.FromPoints(30 + (i % 20))));
        }

        // Nested groups, so that a transform passes through more than one coordinate space.
        Shape[] inner = [.. tree.Shapes.Skip(2).Take(4)];
        GroupShape group = tree.Group(inner);
        _ = tree.Group([group, .. tree.Shapes.Skip(10).Take(3).Where(shape => shape != group)]);
        return presentation;
    }

    private static string Read(Presentation presentation)
    {
        var text = new StringBuilder();
        foreach (Shape shape in presentation.Slides[0].Shapes.Descendants())
        {
            ShapeFrame frame = shape.GetEffectiveFrame().Value;
            text.Append(CultureInfo.InvariantCulture, $"{shape.Id}|{frame}|{shape.GetLocalToSlideTransform()}|");
            foreach (BoundsKind kind in Enum.GetValues<BoundsKind>())
            {
                text.Append(CultureInfo.InvariantCulture, $"{shape.GetSlideBounds(kind)}|");
            }

            if (shape is AutoShape auto && auto.Geometry is { } geometry)
            {
                EvaluatedGeometry evaluated = GeometryEvaluator.Evaluate(geometry, frame.Bounds.Width, frame.Bounds.Height);
                text.Append(CultureInfo.InvariantCulture, $"{evaluated.PathBounds}|{evaluated.TextRect}|");
                foreach (EvaluatedPath path in evaluated.Paths)
                {
                    foreach (EvaluatedSegment segment in path.Segments)
                    {
                        text.Append(CultureInfo.InvariantCulture, $"{segment};");
                    }
                }

                foreach (EvaluatedConnectionSite site in evaluated.ConnectionSites)
                {
                    text.Append(CultureInfo.InvariantCulture, $"{site};");
                }
            }

            text.Append('\n');
        }

        return text.ToString();
    }
}
