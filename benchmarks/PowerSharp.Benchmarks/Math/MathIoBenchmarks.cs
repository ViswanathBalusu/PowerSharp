// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.IO;
using PowerSharp.Benchmarks.DocumentModel;
using PowerSharp.Equations;
using PowerSharp.Formats;
using PowerSharp.Formats.Pptx;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Benchmarks.Equations;

/// <summary>
/// Reading and writing equations against NFR-MTH-003, the size of the nodes against NFR-MTH-005 and the fallback picture against NFR-MTH-006 (T19.23.03, TR-MTH-011). Reading and writing go through whole decks, so a
/// result is the difference between a deck with an equation in each paragraph and the same deck with a letter there.
/// </summary>
public static class MathIoBenchmarks
{
    private const int EquationsPerSlide = 100;

    /// <summary>Loads a deck and reads every equation.</summary>
    /// <param name="equations">The number of equations; 1,000 in the budget.</param>
    /// <param name="runs">The number of counted runs.</param>
    /// <returns>The result.</returns>
    public static BudgetResult Read(int equations = 1000, int runs = 20)
    {
        (double plainTime, long plainBytes) = Load(equations, math: false, runs);
        (double time, long bytes) = Load(equations, math: true, runs);
        return new BudgetResult("NFR-MTH-003 read equations", System.Math.Max(time - plainTime, 0), bytes - plainBytes, 50, 0);
    }

    /// <summary>Saves a deck that was built and not loaded, so that every equation is written from the model.</summary>
    /// <param name="equations">The number of equations; 1,000 in the budget.</param>
    /// <param name="runs">The number of counted runs.</param>
    /// <returns>The result, which includes the compression.</returns>
    public static BudgetResult Write(int equations = 1000, int runs = 20)
    {
        (double plainTime, long plainBytes) = Save(equations, math: false, runs);
        (double time, long bytes) = Save(equations, math: true, runs);
        return new BudgetResult("NFR-MTH-003 write equations", System.Math.Max(time - plainTime, 0), bytes - plainBytes, 50, 0);
    }

    /// <summary>Keeps copies of a run and of an equation of <see cref="MathBenchmarkFormulas.FiftyAtomsNodes"/> nodes, and divides what the heap grew by.</summary>
    /// <param name="count">The number of copies.</param>
    /// <returns>The bytes of a run without its text, and the average of the nodes of the equation with their arguments. The time is not measured.</returns>
    public static BudgetResult[] NodeSizes(int count = 2000)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(count, 1);
        MathContent equation = MathConverter.ParseLatex(MathBenchmarkFormulas.FiftyAtoms, display: false);
        return
        [
            new BudgetResult("NFR-MTH-005 math run", 0, Size(count, static () => new MathRun("x")), 0, 120),
            new BudgetResult("NFR-MTH-005 node of an equation", 0, Size(count, equation.Clone) / MathBenchmarkFormulas.FiftyAtomsNodes, 0, 120),
        ];
    }

    /// <summary>Renders the fallback picture of a shape with an equation as a save asks for it.</summary>
    /// <param name="runs">The number of counted runs.</param>
    /// <returns>The result.</returns>
    /// <exception cref="InvalidOperationException">There is no picture.</exception>
    public static BudgetResult FallbackPicture(int runs = 30)
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        var bounds = new Rect2D(Length.FromPoints(50), Length.FromPoints(50), Length.FromPoints(400), Length.FromPoints(80));
        AutoShape shape = slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, bounds, "x");
        SetEquation(shape.TextBody!.Paragraphs[0], MathBenchmarkFormulas.FiftyAtoms);
        IMathSnapshotService service = RenderingLayoutServices.Default.MathSnapshot!;
        (double time, long bytes) = BudgetResult.Best(
            runs,
            () => shape,
            target =>
            {
                if (service.RenderPicture(target, 192, default).IsEmpty)
                {
                    throw new InvalidOperationException("The equation has no picture.");
                }
            },
            dispose: false);
        return new BudgetResult("NFR-MTH-006 fallback picture", time, bytes, 30, 0);
    }

    private static long Size(int count, Func<object> create)
    {
        object[] keep = new object[count];
        long before = RetainedMemory.Read();
        for (int i = 0; i < count; i++)
        {
            keep[i] = create();
        }

        long after = RetainedMemory.Read();
        GC.KeepAlive(keep);
        return (after - before) / count;
    }

    private static (double Milliseconds, long Bytes) Load(int equations, bool math, int runs)
    {
        using Presentation deck = Create(equations, math);
        using var stream = new MemoryStream();
        Save(deck, stream);
        byte[] file = stream.ToArray();
        return BudgetResult.Best(
            runs,
            () => file,
            data =>
            {
                using var loaded = Presentation.Load(data);
                int found = 0;
                foreach (Slide slide in loaded.Slides)
                {
                    foreach (Paragraph paragraph in ((AutoShape)slide.Shapes.Shapes[^1]).TextBody!.Paragraphs)
                    {
                        found += paragraph.Items[0] is MathItem { Content: not null } ? 1 : 0;
                    }
                }

                if (found != (math ? equations : 0))
                {
                    throw new InvalidOperationException("The deck does not have its equations.");
                }
            });
    }

    private static (double Milliseconds, long Bytes) Save(int equations, bool math, int runs)
    {
        using Presentation deck = Create(equations, math);
        using var stream = new MemoryStream(8 * 1024 * 1024);
        return BudgetResult.Best(
            runs,
            () =>
            {
                stream.SetLength(0);
                return deck;
            },
            target => Save(target, stream),
            dispose: false);
    }

    private static void Save(Presentation deck, MemoryStream stream)
    {
        deck.Save(stream, DocumentFormat.Pptx, new SaveOptions { Pptx = new PptxSaveOptions { MathFallback = MathFallbackPolicy.None } });
    }

    private static Presentation Create(int equations, bool math)
    {
        var presentation = Presentation.Create();
        TextBody? body = null;
        for (int i = 0; i < equations; i++)
        {
            if (i % EquationsPerSlide == 0)
            {
                Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
                body = slide.Shapes.Shapes.AddTextBox(new Rect2D(Length.FromPoints(10), Length.FromPoints(10), Length.FromPoints(600), Length.FromPoints(400)), "x").EnsureTextBody();
            }

            Paragraph paragraph = i % EquationsPerSlide == 0 ? body!.Paragraphs[0] : body!.AddParagraph("x");
            if (math)
            {
                string latex = string.Create(CultureInfo.InvariantCulture, $@"x_{{{i}}}=\frac{{a+b}}{{\sqrt{{c}}}}+\sum_{{k=1}}^nk^2");
                SetEquation(paragraph, latex);
            }
        }

        return presentation;
    }

    private static void SetEquation(Paragraph paragraph, string latex)
    {
        paragraph.RemoveItemAt(0);
        paragraph.InsertMath(0, MathItem.FromLatex(latex));
    }
}
