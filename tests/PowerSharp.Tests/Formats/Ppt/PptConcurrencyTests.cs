// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Charts;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Ppt;

/// <summary>Eight loads and saves of different presentations at the same time give the bytes that they give one after the other (T22.27.04, NFR-PPT-006).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("NFR-PPT-006")]
public sealed class PptConcurrencyTests
{
    private const int Decks = 8;
    private const int Rounds = 3;
    private static readonly Guid s_seed = new("2f6c1b7a-94d3-4b1e-8a55-7e0c3d9f1a26");
    private static readonly TestClock s_clock = new();
    private static readonly SaveOptions s_save = new() { TimeProvider = s_clock };

    // Different content for each number: text, shapes, notes, tables and charts.
    private static byte[] SaveDeck(int number)
    {
        using var presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed, TimeProvider = s_clock });
        for (int i = 0; i <= number % 3; i++)
        {
            Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[i]);
            _ = slide.Shapes.Shapes.AddAutoShape(
                (PresetShape)(number * 7 % PresetShapeTokens.Count),
                new Rect2D(Length.FromCentimeters(1 + number), Length.FromCentimeters(2), Length.FromCentimeters(5), Length.FromCentimeters(3)),
                "Deck " + number.ToString(CultureInfo.InvariantCulture));
            slide.EnsureNotes().Text = "Notes " + number.ToString(CultureInfo.InvariantCulture);
        }

        var frame = new Rect2D(Length.FromCentimeters(2), Length.FromCentimeters(6), Length.FromCentimeters(12), Length.FromCentimeters(8));
        if (number % 4 == 1)
        {
            _ = presentation.Slides[0].Shapes.Shapes.AddChart(ChartType.ClusteredColumn, frame);
        }
        else if (number % 4 == 3)
        {
            _ = presentation.Slides[0].Shapes.Shapes.AddTable(2, 2 + number, frame);
        }

        return Save(presentation);
    }

    private static byte[] SaveAgain(byte[] file)
    {
        using var presentation = Presentation.Load(new MemoryStream(file));
        Assert.AreEqual(DocumentFormat.Ppt, presentation.SourceFormat);
        return Save(presentation);
    }

    private static byte[] Save(Presentation presentation)
    {
        using var stream = new MemoryStream();
        presentation.Save(stream, DocumentFormat.Ppt, s_save);
        return stream.ToArray();
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [TestCategory(TestCategories.Slow)]
    public void EightLoadsAndSaves_InParallel_MatchTheSequentialBytes()
    {
        byte[][] saved = [.. Enumerable.Range(0, Decks).Select(SaveDeck)];
        byte[][] again = [.. saved.Select(SaveAgain)];
        Assert.HasCount(Decks, saved.Select(Convert.ToHexString).Distinct().ToArray(), "The files must differ, or a mix-up would not be seen.");

        for (int round = 0; round < Rounds; round++)
        {
            byte[][] parallelSaved = new byte[Decks][];
            byte[][] parallelAgain = new byte[Decks][];
            var failures = new Exception?[Decks];
            using var start = new Barrier(Decks);

            // A thread for each file and not the pool, which may run fewer of them at once.
            Thread[] threads = [.. Enumerable.Range(0, Decks).Select(i => new Thread(() =>
            {
                try
                {
                    start.SignalAndWait();
                    parallelSaved[i] = SaveDeck(i);
                    parallelAgain[i] = SaveAgain(saved[i]);
                }
#pragma warning disable CA1031 // An exception on a thread of its own would end the test run.
                catch (Exception exception)
#pragma warning restore CA1031
                {
                    failures[i] = exception;
                }
            }))];
            foreach (Thread thread in threads)
            {
                thread.Start();
            }

            foreach (Thread thread in threads)
            {
                thread.Join();
            }

            for (int i = 0; i < Decks; i++)
            {
                string deck = string.Create(CultureInfo.InvariantCulture, $"deck {i}, round {round}");
                Assert.IsNull(failures[i], deck + ": " + failures[i]);
                CollectionAssert.AreEqual(saved[i], parallelSaved[i], deck);
                CollectionAssert.AreEqual(again[i], parallelAgain[i], deck + ", loaded and saved");
            }
        }
    }
}
