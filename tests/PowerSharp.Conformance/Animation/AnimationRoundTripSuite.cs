// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Xml.Linq;
using PowerSharp.Animation;
using PowerSharp.Testing;

namespace PowerSharp.Conformance.Animation;

/// <summary>
/// The timings and transitions of the animation corpus come back (T20.27.02, TR-ANI-002): copied, with every part written again, and written from the model after a change that is taken back. Every difference of a file is
/// reported with its part.
/// </summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("TR-ANI-002")]
public sealed class AnimationRoundTripSuite
{
    private const string Mark = "0,0; 1,1";

    /// <summary>Gets or sets the context.</summary>
    public TestContext TestContext { get; set; } = null!;

    public static IEnumerable<string> Files()
    {
        return AnimationCorpus.Decks().Select(static deck => deck.Id);
    }

    [TestMethod]
    [DynamicData(nameof(Files))]
    [Timeout(120_000, CooperativeCancellation = true)]
    public void EveryTimingAndTransition_ComesBack(string id)
    {
        byte[] source = AnimationCorpus.Decks().Single(deck => deck.Id == id).ReadAllBytes();
        SortedDictionary<string, string> before = Read(source);
        Assert.IsNotEmpty(before);
        TestContext.WriteLine(id + ": " + before.Count + " timings and transitions");

        var differences = new List<string>();
        using (Presentation presentation = TimingParts.Load(source))
        {
            Compare("copied", before, Read(TimingParts.Save(presentation)), differences);
            Compare("written again", before, Read(TimingParts.Save(presentation, rewrite: true)), differences);
        }

        using (Presentation presentation = TimingParts.Load(source))
        {
            Touch(presentation);
            Compare("written from the model", before, Read(TimingParts.Save(presentation)), differences);
        }

        Assert.AreEqual(string.Empty, string.Join("\n", differences), id);
    }

    // Each timing and each transition is changed. What was changed is taken out of the comparison: the filter of the root, and nothing of a transition, which gets its old value back.
    private static void Touch(Presentation presentation)
    {
        foreach (SlideTiming timing in TimingParts.TimingsOf(presentation).Where(static timing => !timing.IsReadOnly && timing.HasRoot))
        {
            timing.Root.Timing.TimeFilter = Mark;
        }

        foreach (Slide slide in presentation.Slides)
        {
            if (slide.Transition is { } transition)
            {
                TimeSpan? after = transition.AdvanceAfter;
                transition.AdvanceAfter = TimeSpan.FromSeconds(77);
                transition.AdvanceAfter = after;
            }
        }
    }

    // Every element of both kinds, also those of the choices and the fallback, in the order of the part.
    private static SortedDictionary<string, string> Read(byte[] package)
    {
        var found = new SortedDictionary<string, string>(StringComparer.Ordinal);
        using var zip = new ZipArchive(new MemoryStream(package, writable: false));
        foreach (ZipArchiveEntry entry in zip.Entries.Where(static entry => entry.FullName.StartsWith("ppt/slide", StringComparison.Ordinal) && entry.FullName.EndsWith(".xml", StringComparison.Ordinal)))
        {
            using Stream stream = entry.Open();
            int number = 0;
            foreach (XElement element in XDocument.Load(stream).Descendants().Where(static element => element.Name == TimingParts.P + "timing" || element.Name == TimingParts.P + "transition"))
            {
                foreach (XAttribute mark in element.Descendants(TimingParts.P + "cTn").Take(1).Attributes("tmFilter").Where(static mark => mark.Value == Mark).ToArray())
                {
                    mark.Remove();
                }

                found.Add($"{entry.FullName} {element.Name.LocalName} {number++}", TimingParts.Normalize(element).ToString(System.Xml.Linq.SaveOptions.DisableFormatting));
            }
        }

        return found;
    }

    private static void Compare(string how, SortedDictionary<string, string> expected, SortedDictionary<string, string> actual, List<string> differences)
    {
        foreach (string place in expected.Keys.Union(actual.Keys).Order(StringComparer.Ordinal))
        {
            string? was = expected.GetValueOrDefault(place);
            string? became = actual.GetValueOrDefault(place);
            if (was != became)
            {
                differences.Add($"{how}: {place}\n  was    {was}\n  became {became}");
            }
        }
    }
}
