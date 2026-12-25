// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using PowerSharp.Animation;
using PowerSharp.Formats.Pptx.Animation;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Testing.Corpus;
using PowerSharp.Tests.Formats.Pptx.Repairs;
using static PowerSharp.Tests.Formats.Pptx.Animation.TimingFixtures;

namespace PowerSharp.Tests.Formats.Pptx.Animation;

/// <summary>
/// A timing is read from the bytes of its part, from the XML that is kept of it, or from a tree (T20.29.06), and an edited one is written from the same bytes (T20.29.07). A comment in front of the slide sends the part to the
/// framework reader, and one in the timing the timing to the tree: the model and what is saved are the same.
/// </summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("NFR-ANI-001")]
[Requirement("NFR-ANI-002")]
public sealed class TimingSourceTests
{
    private const string Comment = "<!--c-->";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void Samples_AreTheSameFromEverySource()
    {
        foreach (string timing in (string[])[TimingSamples.Everything, TimingSamples.Unknown, Timing(Par("id=\"2\" dur=\"1\""))])
        {
            AssertSameFromEverySource(AnimationDeck.Build(timing, shapes: ShapeXml), "sample");
        }
    }

    // Every deck is loaded and saved three times.
    [TestMethod]
    [Timeout(120_000)]
    public void Corpus_IsTheSameFromEverySource()
    {
        int decks = 0;
        foreach (CorpusFile file in Corpus.Default.Files.Where(static file => file.IsCached && file.Size < 5_000_000))
        {
            byte[] package = file.ReadAllBytes();
            if (HasTiming(package))
            {
                AssertSameFromEverySource(package, file.Id);
                decks++;
            }
        }

        if (decks == 0)
        {
            Assert.Inconclusive("The corpus is not in the cache: " + Corpus.FetchCommand);
        }

        TestContext.WriteLine(decks + " decks");
    }

    private static void AssertSameFromEverySource(byte[] package, string what)
    {
        string[] fromPart = Describe(package);
        CollectionAssert.AreEqual(fromPart, Describe(Change(package, static xml => Insert(xml, "<p:cSld"))), what + ": from the kept XML");
        CollectionAssert.AreEqual(fromPart, Describe(Change(package, static xml => Insert(xml, "<p:tnLst"))), what + ": from the tree");
    }

    // The timing of each slide as the model has it, and as it is saved after an edit of its first node with a duration.
    private static string[] Describe(byte[] package)
    {
        Presentation presentation;
        try
        {
            presentation = AnimationDeck.Load(package);
        }
        catch (PowerSharpException exception)
        {
            return [exception.GetType().Name];
        }

        using (presentation)
        {
            var result = new List<string>();
            foreach (Slide slide in presentation.Slides)
            {
                if (slide.Timing is not { } timing)
                {
                    result.Add("none");
                    continue;
                }

                result.Add(timing.IsReadOnly + " " + (timing.IsReadOnly ? null : new TimingWriter().Write(timing)));
                if (!timing.IsReadOnly && timing.RootOrNull is { } root && SlideTiming.Subtree(root).FirstOrDefault(static node => node.Timing.Duration is { IsIndefinite: false }) is { } node)
                {
                    node.Timing.Duration = TimeValue.FromMilliseconds(4321);
                    result.Add("changed " + new TimingWriter().Write(timing));
                }
            }

            byte[] saved = AnimationDeck.Save(presentation);
            result.AddRange(AnimationDeck.Names(saved).Where(static name => name.StartsWith("/ppt/slides/slide", StringComparison.Ordinal)).Select(name => name + AnimationDeck.Tail(saved, name).Replace(Comment, string.Empty, StringComparison.Ordinal)));
            return [.. result];
        }
    }

    private static bool HasTiming(byte[] package)
    {
        try
        {
            return AnimationDeck.Names(package).Any(name => IsSlide(name) && AnimationDeck.Text(package, name).Contains("<p:timing", StringComparison.Ordinal));
        }
        catch (InvalidDataException)
        {
            return false;
        }
    }

    private static bool IsSlide(string name)
    {
        return name.StartsWith("/ppt/slides/slide", StringComparison.Ordinal);
    }

    private static string Insert(string xml, string before)
    {
        int place = xml.IndexOf(before, StringComparison.Ordinal);
        return place < 0 ? xml : xml.Insert(place, Comment);
    }

    private static byte[] Change(byte[] package, Func<string, string> change)
    {
        using var result = new MemoryStream();
        result.Write(package);
        using (var zip = new ZipArchive(result, ZipArchiveMode.Update, leaveOpen: true))
        {
            foreach (ZipArchiveEntry entry in zip.Entries.Where(static entry => IsSlide("/" + entry.FullName)).ToArray())
            {
                using Stream content = entry.Open();
                using var reader = new StreamReader(content, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, leaveOpen: true);
                byte[] changed = Encoding.UTF8.GetBytes(change(reader.ReadToEnd()));
                content.Position = 0;
                content.Write(changed);
                content.SetLength(changed.Length);
            }
        }

        return result.ToArray();
    }
}
