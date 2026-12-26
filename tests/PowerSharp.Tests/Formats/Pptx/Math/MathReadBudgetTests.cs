// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Equations;
using PowerSharp.Formats;
using PowerSharp.Formats.Pptx;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Omml;

/// <summary>What an equation costs when a deck is loaded (NFR-MTH-003, T19.23.05). The time is measured by the benchmark; allocation does not depend on the load of the computer.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("NFR-MTH-003")]
public sealed class MathReadBudgetTests
{
    private const int Equations = 200;

    // Measured on 2026-12-25: 41,000 bytes before the nodes were attached without another walk and the readers shared their buffers.
    private const int MaxBytesPerEquation = 36_000;

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void Load_EachEquation_StaysWithinItsAllocation()
    {
        byte[] plain = CreateDeck(withMath: false);
        byte[] math = CreateDeck(withMath: true);

        // The first loads fill the pools and the static tables.
        _ = Load(plain);
        _ = Load(math);

        // Tests that run at the same time take buffers from the same pools, which then have none for a while; that only ever adds to a measurement.
        long perEquation = Enumerable.Range(0, 5).Min(_ => Load(math) - Load(plain)) / Equations;

        TestContext.WriteLine(perEquation.ToString(CultureInfo.InvariantCulture) + " bytes for each equation");
        Assert.IsLessThan(MaxBytesPerEquation, perEquation);
    }

    private static long Load(byte[] file)
    {
        long before = GC.GetAllocatedBytesForCurrentThread();
        using var loaded = Presentation.Load(file);
        TextBody body = ((AutoShape)loaded.Slides[0].Shapes.Shapes[^1]).TextBody!;
        Assert.HasCount(Equations, body.Paragraphs);
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    private static byte[] CreateDeck(bool withMath)
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        var bounds = new Rect2D(Length.FromPoints(10), Length.FromPoints(10), Length.FromPoints(600), Length.FromPoints(400));
        TextBody body = slide.Shapes.Shapes.AddTextBox(bounds, "x").EnsureTextBody();
        for (int i = 0; i < Equations; i++)
        {
            Paragraph paragraph = i == 0 ? body.Paragraphs[0] : body.AddParagraph("x");
            if (withMath)
            {
                paragraph.RemoveItemAt(0);
                paragraph.InsertMath(0, MathItem.FromLatex(string.Create(CultureInfo.InvariantCulture, $@"x_{{{i}}}=\frac{{a+b}}{{\sqrt{{c}}}}+\sum_{{k=1}}^nk^2")));
            }
        }

        using var stream = new MemoryStream();
        presentation.Save(stream, DocumentFormat.Pptx, new SaveOptions { Pptx = new PptxSaveOptions { MathFallback = MathFallbackPolicy.None } });
        return stream.ToArray();
    }
}
