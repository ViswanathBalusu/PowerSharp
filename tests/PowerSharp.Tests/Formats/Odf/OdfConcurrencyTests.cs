// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Odf;

/// <summary>Loads and saves of different presentations at the same time give what they give one after the other (T23.26.03, NFR-ODP-006).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("NFR-ODP-006")]
public sealed class OdfConcurrencyTests
{
    private const int Decks = 12;
    private static readonly Guid s_seed = new("5d0e4a3e-6d5a-4c7e-9a3b-0c1d2e3f4a5b");
    private static readonly TestClock s_clock = new();
    private static readonly SaveOptions s_save = new() { TimeProvider = s_clock };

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
        }

        using var stream = new MemoryStream();
        presentation.Save(stream, number % 2 == 0 ? DocumentFormat.Odp : DocumentFormat.Fodp, s_save);
        return stream.ToArray();
    }

    private static byte[] SaveAgain(byte[] bytes)
    {
        using var presentation = Presentation.Load(new MemoryStream(bytes));
        using var stream = new MemoryStream();
        presentation.Save(stream, presentation.SourceFormat!.Value, s_save);
        return stream.ToArray();
    }

    [TestMethod]
    public void LoadsAndSaves_InParallel_MatchTheSequentialOutput()
    {
        byte[][] saved = [.. Enumerable.Range(0, Decks).Select(SaveDeck)];
        byte[][] again = [.. saved.Select(SaveAgain)];
        byte[][] parallelSaved = new byte[Decks][];
        byte[][] parallelAgain = new byte[Decks][];

        Parallel.For(0, Decks, new ParallelOptions { MaxDegreeOfParallelism = 4 }, i =>
        {
            parallelSaved[i] = SaveDeck(i);
            parallelAgain[i] = SaveAgain(saved[i]);
        });

        for (int i = 0; i < Decks; i++)
        {
            CollectionAssert.AreEqual(saved[i], parallelSaved[i], "deck " + i.ToString(CultureInfo.InvariantCulture));
            CollectionAssert.AreEqual(again[i], parallelAgain[i], "deck " + i.ToString(CultureInfo.InvariantCulture) + " loaded and saved");
        }
    }
}
