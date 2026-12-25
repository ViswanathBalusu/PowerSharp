// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Export.Pdf;
using PowerSharp.Graphics.Building;
using PowerSharp.Imaging;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Raster;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Integration.Tests.Cancellation;

/// <summary>
/// A cancelled render, export or describe leaves the presentation usable (spec 05 FR-DIA-199, T05.10.03). The cancellation is raised from the points where the operation
/// calls back into the caller's code (a page, a write, a node), swept from the first to the last.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Integration)]
[Requirement("FR-DIA-199")]
public sealed class ReadOnlyCancellationTests
{
    private const int Slides = 3;
    private const int MaxSampled = 8;

    [TestMethod]
    public void Describe_CancelledAtSampledNodes_ChangesNothing()
    {
        using Presentation presentation = Deck();
        Sweep(presentation, static (deck, source, point) =>
        {
            var contributor = new CancellingContributor(source, point);
            var contributors = new DeckViewContributors([.. DeckViewContributors.Default.Contributors, contributor]);
            string json = deck.Describe(new DescribeOptions(DetailLevel.Full) { Contributors = contributors }).ToJson();
            return (System.Text.Encoding.UTF8.GetBytes(json), contributor.Visits);
        });
    }

    [TestMethod]
    public void Render_CancelledDuringSceneConstruction_ChangesNothing()
    {
        using Presentation presentation = Deck();
        Sweep(presentation, static (deck, source, point) =>
        {
            var pages = new List<byte>();
            int calls = 0;
            var overlay = new CancellingOverlay(() => Point(source, point, ref calls));
            foreach (Slide slide in deck.Slides)
            {
                using RenderedImage image = slide.RenderToImage(render: new RenderOptions { Overlay = overlay }, cancellationToken: source.Token);
                using var png = new MemoryStream();
                image.Save(png, RasterFormat.Png);
                pages.AddRange(png.ToArray());
            }

            return ([.. pages], calls);
        });
    }

    [TestMethod]
    public void ImageExport_CancelledAtSampledPages_ChangesNothing()
    {
        using Presentation presentation = Deck();
        Sweep(presentation, static (deck, source, point) =>
        {
            int calls = 0;
            var pages = new List<MemoryStream>();
            deck.SaveAsImages(
                _ =>
                {
                    Point(source, point, ref calls);
                    var page = new MemoryStream();
                    pages.Add(page);
                    return page;
                },
                ct: source.Token);
            var all = new List<byte>();
            foreach (MemoryStream page in pages)
            {
                all.AddRange(page.ToArray());
            }

            return ([.. all], calls);
        });
    }

    [TestMethod]
    public void PdfExport_CancelledAtSampledPages_ChangesNothing()
    {
        using Presentation presentation = Deck();
        Sweep(presentation, static (deck, source, point) =>
        {
            // The export writes the file at its end, so the checkpoints are the pages that it composes.
            int calls = 0;
            var overlay = new CancellingOverlay(() => Point(source, point, ref calls));
            using var output = new MemoryStream();
            _ = deck.SaveAsPdf(output, new PdfExportOptions { Rendering = new RenderOptions { Overlay = overlay } }, source.Token);
            return (output.ToArray(), calls);
        });
    }

    private delegate (byte[] Output, int Points) ReadOperation(Presentation presentation, CancellationTokenSource source, int cancelAt);

    private static void Point(CancellationTokenSource source, int cancelAt, ref int calls)
    {
        if (++calls == cancelAt)
        {
            source.Cancel();
        }
    }

    private static void Sweep(Presentation presentation, ReadOperation operation)
    {
        using var never = new CancellationTokenSource();
        (byte[] expected, int points) = operation(presentation, never, 0);
        Assert.IsGreaterThan(1, points);
        long version = presentation.Version;
        byte[] state = Saved(presentation);

        int cancelled = 0;
        int step = Math.Max(1, points / MaxSampled);
        for (int at = 1; at <= points; at += step)
        {
            using var source = new CancellationTokenSource();
            try
            {
                _ = operation(presentation, source, at);
            }
            catch (OperationCanceledException)
            {
                cancelled++;
            }

            Assert.AreEqual(version, presentation.Version);
            CollectionAssert.AreEqual(state, Saved(presentation));
            using var again = new CancellationTokenSource();
            CollectionAssert.AreEqual(expected, operation(presentation, again, 0).Output, $"Output after a cancellation at point {at} of {points}.");
        }

        Assert.IsGreaterThan(0, cancelled, "No run of the sweep was cancelled.");
    }

    private static byte[] Saved(Presentation presentation)
    {
        using var stream = new MemoryStream();
        presentation.Save(stream, DocumentFormat.Pptx);
        return stream.ToArray();
    }

    private static Presentation Deck()
    {
        var presentation = Presentation.Create();
        for (int i = 0; i < Slides; i++)
        {
            Slide slide = presentation.Slides.Add(presentation.Layouts[6]);
            _ = slide.Shapes.Shapes.AddTextBox(new Rect2D(new Point2D(new Length(914400), new Length(914400)), new Size2D(new Length(5486400), new Length(914400))), "Page " + (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        return presentation;
    }

    private sealed class CancellingContributor(CancellationTokenSource source, int cancelAt) : DeckViewContributor<Slide>
    {
        private static readonly DeckViewField s_field = new("visit", DetailLevel.Full);
        private int _visits;

        public int Visits => _visits;

        public override IReadOnlyList<DeckViewField> Fields { get; } = [s_field];

        protected override void ContributeCore(Slide node, DeckViewNodeBuilder builder)
        {
            Point(source, cancelAt, ref _visits);
            source.Token.ThrowIfCancellationRequested();
        }
    }

    private sealed class CancellingOverlay(Action visit) : ISceneOverlay
    {
        public void Render(DisplayListBuilder builder, SceneMetrics metrics, PageRef page)
        {
            visit();
        }
    }
}
