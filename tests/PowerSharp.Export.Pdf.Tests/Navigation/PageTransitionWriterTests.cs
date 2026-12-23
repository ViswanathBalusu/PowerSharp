// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Transitions;

namespace PowerSharp.Export.Pdf.Tests.Navigation;

/// <summary>T27.13.05: the transitions of pages; the expected entries are those of the table of spec 27 section 6.15.</summary>
[TestClass]
public sealed partial class PageTransitionWriterTests
{
    private static IEnumerable<(TransitionKind Kind, TransitionOptions? Options, string Expected)> Table =>
    [
        (TransitionKind.Fade, null, "/S/Fade"),
        (TransitionKind.Dissolve, null, "/S/Dissolve"),
        (TransitionKind.Push, new SideDirectionOptions(SideDirection.Left), "/S/Push/Di 180"),
        (TransitionKind.Push, new SideDirectionOptions(SideDirection.Up), "/S/Push/Di 90"),
        (TransitionKind.Cover, new EightDirectionOptions(EightDirection.Down), "/S/Cover/Di 270"),
        (TransitionKind.Cover, new EightDirectionOptions(EightDirection.RightUp), "/S/Cover/Di 0"),
        (TransitionKind.Pull, new EightDirectionOptions(EightDirection.Right), "/S/Uncover/Di 0"),
        (TransitionKind.Wipe, new SideDirectionOptions(SideDirection.Down), "/S/Wipe/Di 270"),
        (TransitionKind.Split, new SplitOptions(TransitionOrientation.Vertical, InOutDirection.In), "/S/Split/Dm/V/M/I"),
        (TransitionKind.Split, new SplitOptions(TransitionOrientation.Horizontal, InOutDirection.Out), "/S/Split/Dm/H/M/O"),
        (TransitionKind.Blinds, new OrientationOptions(TransitionOrientation.Vertical), "/S/Blinds/Dm/V"),
        (TransitionKind.RandomBar, new OrientationOptions(TransitionOrientation.Horizontal), "/S/Blinds/Dm/H"),
        (TransitionKind.Zoom, new InOutOptions(InOutDirection.Out), "/S/Box/M/O"),
        (TransitionKind.Box, null, "/S/Box/M/I"),
        (TransitionKind.Flythrough, new FlyThroughOptions(InOutDirection.Out, false), "/S/Fly/M/O/Di 0/SS 1"),
        (TransitionKind.Glitter, new GlitterOptions(SideDirection.Up, GlitterPattern.Diamond), "/S/Glitter/Di 90"),
        (TransitionKind.Cut, null, "/S/R"),
        (TransitionKind.Morph, null, "/S/Fade"),
        (TransitionKind.Vortex, null, "/S/Fade"),
    ];

    [TestMethod]
    public void SaveAsPdf_EveryMappedTransition_WritesTheEntriesOfTheTable()
    {
        (TransitionKind Kind, TransitionOptions? Options, string Expected)[] table = [.. Table];
        using Presentation deck = TestDeck.Create(table.Length);
        for (int index = 0; index < table.Length; index++)
        {
            SlideTransition transition = deck.Slides[index].GetOrCreateTransition();
            transition.Set(table[index].Kind, table[index].Options);
            transition.Duration = TimeSpan.FromMilliseconds(1500);
        }

        string[] written = Transitions(Export(deck, TestDeck.Plain));

        Assert.HasCount(table.Length, written);
        for (int index = 0; index < table.Length; index++)
        {
            string expected = table[index].Expected;
            string entries = expected.Insert(expected.IndexOf('/', 3) is int cut and >= 0 ? cut : expected.Length, "/D 1.5");
            Assert.AreEqual(entries, written[index], string.Create(CultureInfo.InvariantCulture, $"{table[index].Kind} {index}"));
        }
    }

    [TestMethod]
    public void SaveAsPdf_AdvanceAfter_WritesDur()
    {
        using Presentation deck = TestDeck.Create(2);
        SlideTransition transition = deck.Slides[1].GetOrCreateTransition();
        transition.AdvanceAfter = TimeSpan.FromSeconds(7);

        string file = Export(deck, TestDeck.Plain);

        Assert.AreEqual(1, Regex.Count(file, @"/Dur 7[^0-9]"));
        Assert.HasCount(1, Transitions(file));
    }

    [TestMethod]
    public void SaveAsPdf_WithoutTheOptionOrUnderPdfA_WritesNoTransition()
    {
        using Presentation deck = TestDeck.Create(1);
        SlideTransition transition = deck.Slides[0].GetOrCreateTransition();
        transition.Set(TransitionKind.Fade);
        transition.AdvanceAfter = TimeSpan.FromSeconds(3);

        foreach (PdfExportOptions options in new[] { TestDeck.Plain with { Navigation = new PdfNavigationOptions() }, TransitionsOf(TestDeck.Plain) with { Compliance = PdfCompliance.PdfA2b } })
        {
            using var output = new MemoryStream();
            _ = deck.SaveAsPdf(output, options);
            string file = TestDeck.ExportedPdfText(output.ToArray());
            Assert.DoesNotContain("/Trans ", file);
            Assert.DoesNotContain("/Dur", file);
        }
    }

    private static PdfExportOptions TransitionsOf(PdfExportOptions options)
    {
        return options with { Navigation = options.Navigation with { PageTransitions = true } };
    }

    private static string Export(Presentation deck, PdfExportOptions options)
    {
        using var output = new MemoryStream();
        _ = deck.SaveAsPdf(output, TransitionsOf(options));
        return TestDeck.ExportedPdfText(output.ToArray());
    }

    // The entries of the transition dictionaries in the order of the pages, without the type and the line breaks.
    private static string[] Transitions(string file)
    {
        return [.. Dictionaries().Matches(file).Select(static match => match.Groups[1].Value.ReplaceLineEndings(string.Empty))];
    }

    [GeneratedRegex(@"<<\s*/Type\s*/Trans(/S.*?)>>", RegexOptions.Singleline)]
    private static partial Regex Dictionaries();
}
