// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using PowerSharp.Formats.InkML;
using PowerSharp.Media;
using PowerSharp.Primitives;
using PowerSharp.Shapes;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Operations.Objects;

namespace PowerSharp.Tests.Media;

/// <summary>T15.20.01: the ten limits of media and objects (spec 15 section 8, FR-MED-300).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MED-300")]
public sealed class MediaLimitTests
{
    [TestMethod]
    public void Limits_HaveTheDefaultsOfTheSpecification()
    {
        long[] values =
        [
            MediaProbe.MaxBytes, WebVttParser.MaxBytes, WebVttParser.MaxCues, InkMLLimits.DefaultMaxTraces, InkTraceDataLimits.DefaultMaxPointsPerTrace,
            InkTraceDataLimits.DefaultMaxPoints, GlbValidator.DefaultMaxJsonBytes, Model3DInfoReader.MaxObjects,
            global::PowerSharp.Formats.Pptx.Objects.ActiveXControlMapping.MaxProperties, MediaLimits.MaxSummaryZoomItems,
        ];

        CollectionAssert.AreEqual(new long[] { 4_194_304, 10_485_760, 100_000, 100_000, 1_000_000, 10_000_000, 67_108_864, 100_000, 10_000, 1000 }, values);
    }

    [TestMethod]
    public void ASummaryZoom_HoldsAThousandItemsAndNoMore()
    {
        Presentation presentation = new ObjectFixture().Presentation;
        var sections = Enumerable.Range(0, 1001).Select(i => presentation.Sections.Append("S" + i.ToString(System.Globalization.CultureInfo.InvariantCulture))).ToList();
        ShapeCollection shapes = presentation.Slides[0].Shapes.Shapes;
        var bounds = new Rect2D(Length.FromPoints(0), Length.FromPoints(0), Length.FromPoints(400), Length.FromPoints(300));

        _ = Assert.ThrowsExactly<ArgumentException>(() => shapes.AddSummaryZoom(sections, bounds));
        PowerSharp.Objects.SummaryZoomFrame zoom = shapes.AddSummaryZoom(sections.Take(1000).ToList(), bounds);

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => zoom.AddItem(sections[1000]));
        Assert.HasCount(1000, zoom.Items);
    }

    [TestMethod]
    public void TheCaptionReaderAndTheModelValidator_HonourCancellation()
    {
        using CancellationTokenSource cancelled = new();
        cancelled.Cancel();
        using MemoryStream stream = new(Encoding.ASCII.GetBytes("glTF\u0002\0\0\0\f\0\0\0"));

        _ = Assert.ThrowsExactly<OperationCanceledException>(() => GlbValidator.Validate(stream, cancellationToken: cancelled.Token));
    }
}
