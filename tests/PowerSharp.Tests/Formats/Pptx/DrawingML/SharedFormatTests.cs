// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.DrawingML;

/// <summary>T10.24.05: shapes of a part with equal formatting get the same records when they are read, and a change of one shape stays with it (NFR-FMT-006).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("NFR-FMT-006")]
public sealed class SharedFormatTests
{
    [TestMethod]
    public void EqualFormattingOfAPart_IsReadOnceAndChangedPerShape()
    {
        using var created = Presentation.Create();
        Slide slide = created.Slides.Add(created.Masters[0].Layouts[0]);
        for (int i = 0; i < 4; i++)
        {
            AutoShape shape = slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, new Rect2D(Length.FromInches(i), Length.FromInches(1), Length.FromInches(1), Length.FromInches(1)));
            shape.Format.Fill = new SolidFill(ColorSpec.FromSrgb(10, i < 3 ? (byte)20 : (byte)21, 30));
            shape.Format.Line = new LineProperties { Width = Length.FromPoints(2), Fill = new SolidFill(ColorSpec.FromSrgb(1, 2, 3)) };
        }

        using var stream = new MemoryStream();
        created.Save(stream, DocumentFormat.Pptx);
        using var loaded = Presentation.Load(stream.ToArray());
        AutoShape[] shapes = [.. loaded.Slides[0].Shapes.Shapes.OfType<AutoShape>().TakeLast(4)];

        Assert.AreSame(shapes[0].Format.Fill, shapes[1].Format.Fill);
        Assert.AreSame(shapes[0].Format.Line, shapes[3].Format.Line);
        Assert.AreNotEqual(shapes[0].Format.Fill, shapes[3].Format.Fill);

        Fill? before = shapes[1].Format.Fill;
        shapes[0].Format.Fill = new SolidFill(ColorSpec.FromSrgb(200, 0, 0));
        Assert.AreSame(before, shapes[1].Format.Fill);
        Assert.AreNotEqual(before, shapes[0].Format.Fill);
    }
}
