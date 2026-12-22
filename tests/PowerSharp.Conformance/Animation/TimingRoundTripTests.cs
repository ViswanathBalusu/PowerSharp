// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml.Linq;
using PowerSharp.Animation;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Conformance.Animation;

/// <summary>Every timing of the corpus comes back, copied and written from the model (T20.01.01).</summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("TR-ANI-002")]
[Requirement("SR-ANI-001")]
[Requirement("SR-ANI-018")]
[Requirement("SR-ANI-070")]
[Requirement("SR-ANI-216")]
public sealed class TimingRoundTripTests
{
    // No file of the corpus has it on the root of a timing.
    private const string Mark = "0,0; 1,1";

    /// <summary>Gets or sets the context.</summary>
    public TestContext TestContext { get; set; } = null!;

    public static IEnumerable<string> Files()
    {
        return CorpusApi.Query("not hostile and not malformed").Where(static file => file.Format is "pptx" or "pptm" or "potx" or "potm" or "ppsx" or "ppsm").Select(static file => file.Id);
    }

    [TestMethod]
    [DynamicData(nameof(Files))]
    [Timeout(120_000, CooperativeCancellation = true)]
    public void EveryTiming_OfTheCorpus_ComesBack(string id)
    {
        PowerSharp.Testing.Corpus.CorpusFile file = CorpusApi.Default.Get(id);
        if (!file.IsCached)
        {
            Assert.Inconclusive(id + " is not in the cache; run: " + CorpusApi.FetchCommand);
        }

        byte[] source = file.ReadAllBytes();
        SortedDictionary<string, XElement> before = TimingParts.Read(source);
        if (before.Count == 0)
        {
            return;
        }

        TestContext.WriteLine(id + ": " + string.Join(' ', before.Values.SelectMany(static timing => timing.DescendantsAndSelf()).Select(static element => element.Name.LocalName).Distinct().Order(StringComparer.Ordinal)));
        Check(source, before);
    }

    [TestMethod]
    public void EveryElement_ComesBack()
    {
        byte[] source = TimingParts.Deck(TimingSamples.Everything);
        SortedDictionary<string, XElement> before = TimingParts.Read(source);
        XElement timing = before.Values.Single();
        Assert.IsEmpty(TimingSchema.Validate(timing));
        CollectionAssert.IsSubsetOf(TimingSchema.ElementNames.ToArray(), timing.DescendantsAndSelf().Select(static element => element.Name.LocalName).ToArray());
        Check(source, before);
    }

    private static void Check(byte[] source, SortedDictionary<string, XElement> before)
    {
        using (Presentation presentation = TimingParts.Load(source))
        {
            AssertEqual(before, TimingParts.Read(TimingParts.Save(presentation, rewrite: true)));
        }

        // A change at the root makes the writer write the whole tree from the model.
        using Presentation edited = TimingParts.Load(source);
        foreach (SlideTiming timing in TimingParts.TimingsOf(edited).Where(static timing => !timing.IsReadOnly && timing.HasRoot))
        {
            timing.Root.Timing.TimeFilter = Mark;
        }

        SortedDictionary<string, XElement> after = TimingParts.Read(TimingParts.Save(edited));
        int marks = 0;
        foreach (XElement timing in after.Values)
        {
            XAttribute[] marked = [.. timing.Descendants(TimingParts.P + "cTn").Take(1).Attributes("tmFilter")];
            marks += marked.Length;
            marked.Remove();
        }

        Assert.AreEqual(before.Values.Count(static timing => timing.Elements(TimingParts.P + "tnLst").Elements().Any()), marks);
        AssertEqual(before, after);
    }

    private static void AssertEqual(SortedDictionary<string, XElement> expected, SortedDictionary<string, XElement> actual)
    {
        Assert.AreEqual(string.Join(' ', expected.Keys), string.Join(' ', actual.Keys));
        foreach ((string part, XElement timing) in expected)
        {
            Assert.AreEqual(timing.ToString(System.Xml.Linq.SaveOptions.DisableFormatting), actual[part].ToString(System.Xml.Linq.SaveOptions.DisableFormatting), part);
        }
    }
}
