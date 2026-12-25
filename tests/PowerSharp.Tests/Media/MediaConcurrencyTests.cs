// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Objects;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Lint.Media;
using PowerSharp.Tests.Agent.Operations.Objects;

namespace PowerSharp.Tests.Media;

/// <summary>T15.22.05: media and objects of an unmodified deck are read from eight threads at once (spec 15 section 10, NFR-MED-007).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("NFR-MED-007")]
public sealed class MediaConcurrencyTests
{
    [TestMethod]
    public void MediaOleZoomAndModels_ReadFromEightThreads_GiveOneResult()
    {
        using Presentation film = MediaLintDecks.Video("video/mp4", 5);
        using Presentation ole = MediaLintDecks.Ole(asIcon: true);
        using Presentation zoom = MediaLintDecks.Zoom(hidden: false);
        using Presentation model = MediaLintDecks.ModelDeck(withPoster: true);
        Presentation[] decks = [film, ole, zoom, model];

        AssertOneResult(i => Describe(decks[i % decks.Length]), decks.Length);
    }

    [TestMethod]
    public void InkAndTheDataOfAnObject_ReadFromEightThreads_GiveOneResult()
    {
        var deck = new ObjectFixture();
        OleObjectFrame frame = deck.Slide.Shapes.Shapes.AddOleObject(new OleEmbeddingRequest(new byte[] { 1, 2, 3 }, "notes.txt"), MediaLintDecks.Box);
        _ = deck.Slide.Shapes.Shapes.AddInk(
            [new InkTrace(null, Pen(), [new InkPoint(default, default, null, null), new InkPoint(Length.FromInches(1), Length.FromInches(1), null, null)], null, null)]);

        AssertOneResult(
            _ =>
            {
                using Stream data = ((EmbeddedOle)frame.Source).Data.OpenNativeData();
                using var copy = new MemoryStream();
                data.CopyTo(copy);
                return Describe(deck.Presentation) + Convert.ToHexString(copy.ToArray());
            },
            1);
    }

    private static InkBrush Pen()
    {
        return new InkBrush(null, ColorSpec.FromHex("000000"), new Length(18_000), new Length(18_000), InkTip.Ellipse, new Ratio(0), false, false, false, true, InkEffect.None, null);
    }

    private static void AssertOneResult(Func<int, string> read, int kinds)
    {
        string[] expected = [.. Enumerable.Range(0, kinds).Select(read)];
        string[] results = new string[64];
        _ = Parallel.For(0, results.Length, new ParallelOptions { MaxDegreeOfParallelism = 8 }, i => results[i] = read(i));

        for (int i = 0; i < results.Length; i++)
        {
            Assert.AreEqual(expected[i % kinds], results[i]);
        }
    }

    private static string Describe(Presentation presentation)
    {
        return presentation.Describe(new DescribeOptions(DetailLevel.Full)).Deck.ToString()!;
    }
}
