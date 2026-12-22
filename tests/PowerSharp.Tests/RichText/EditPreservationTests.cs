// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml.Linq;
using PowerSharp.AgentInterface.History;
using PowerSharp.RichText;
using PowerSharp.Testing;
using PowerSharp.Tests.RichText.Effective;
using static PowerSharp.Tests.RichText.EditFixture;

namespace PowerSharp.Tests.RichText;

/// <summary>What edits of text leave alone: unknown content, declared autofit values and the rest of the deck, and that each edit is one step (T11.10.06, spec 11 FR-TXT-244 and FR-TXT-245).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TXT-244")]
[Requirement("FR-TXT-245")]
public sealed class EditPreservationTests
{
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string Autofit = "<a:bodyPr><a:normAutofit fontScale=\"62500\" lnSpcReduction=\"20000\"/></a:bodyPr>";
    private const string Extension = "<a:extLst><a:ext uri=\"{AAAAAAAA-0000-0000-0000-000000000001}\"><x:thing v=\"1\"/></a:ext></a:extLst>";
    private const string Unknown = "<a:r><a:rPr i=\"1\"><a:solidFill><a:srgbClr val=\"FF0000\"/></a:solidFill>" + Extension + "</a:rPr><a:t>brave world</a:t></a:r>";
    private const string Linked = "<a:r><a:rPr><a:hlinkClick r:id=\"rId13\" tooltip=\"t\">" + Extension + "</a:hlinkClick></a:rPr><a:t>link</a:t></a:r>";

    private const string Alternate =
        "<mc:AlternateContent xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\"><mc:Choice Requires=\"a14\"><a14:m><m:oMath xmlns:m=\"http://schemas.openxmlformats.org/officeDocument/2006/math\">"
        + "<m:r><m:t>c</m:t></m:r></m:oMath></a14:m></mc:Choice><mc:Fallback><a:r><a:rPr/><a:t>fallback</a:t></a:r></mc:Fallback></mc:AlternateContent>";

    private static readonly string s_rich =
        P("<a:pPr marL=\"381000\" lvl=\"1\"/>", R("Hello ", "b=\"1\""), Unknown, "<a:endParaRPr sz=\"1200\"/>")
        + P(Linked, R(" x"), "<a:br/>", "<a:fld id=\"{B6F15528-21DE-4FAA-801E-634DDDAF4B2B}\" type=\"slidenum\"><a:rPr/><a:t>1</a:t></a:fld>")
        + P(R("m ", "b=\"1\""), Alternate, R(" end", "i=\"1\""))
        + P("<a:endParaRPr sz=\"1300\"/>");

    private static readonly Dictionary<string, Action<TextBody>> s_edits = new(StringComparer.Ordinal)
    {
        ["set text"] = static body => body.SetText("a\nb\vc"),
        ["set text, more paragraphs"] = static body => body.SetText("1\n2\n3\n4\n5\n6"),
        ["set text, clear"] = static body => body.SetText("a\nb", TextSetMode.ClearFormatting),
        ["set paragraph text"] = static body => body.Paragraphs[2].Text = "a",
        ["insert in a run"] = static body => At(body, "world", 0).SetText("new "),
        ["insert at a run boundary"] = static body => At(body, "brave", 0).SetText("X"),
        ["insert paragraphs"] = static body => At(body, "world", 0).SetText("1\n2\n3"),
        ["insert next to a block"] = static body => At(body, " end", 0).SetText("X"),
        ["split next to a block"] = static body => At(body, " end", 0).SetText("\n"),
        ["replace a run"] = static body => At(body, "brave world", 11).SetText("X"),
        ["delete in a run"] = static body => At(body, "brave", 5).Delete(),
        ["delete across paragraphs"] = static body => At(body, "world\nlink x", 9).Delete(),
        ["delete a paragraph mark before a block"] = static body => At(body, "\nm ", 1).Delete(),
        ["delete all"] = static body => body.GetRange(0, AgentText.GetLength(body)).Delete(),
        ["split a run"] = static body => body.Paragraphs[0].SplitAt(8),
        ["split before a block"] = static body => body.Paragraphs[2].SplitAt(2),
        ["split after a block"] = static body => body.Paragraphs[2].SplitAt(body.Paragraphs[2].Text.Length - 4),
        ["merge"] = static body => body.Paragraphs[0].MergeWithNext(),
        ["merge with a block"] = static body => body.Paragraphs[1].MergeWithNext(),
        ["insert a paragraph"] = static body => body.InsertParagraph(1, "new"),
        ["move a paragraph"] = static body => body.MoveParagraph(0, 2),
        ["increase the level"] = static body => body.Paragraphs[0].IncreaseLevel(),
        ["decrease the level"] = static body => body.Paragraphs[0].DecreaseLevel(),
        ["set a link"] = static body => At(body, "brave", 5).SetHyperlink(Link("n"), Link("h")),
        ["remove a link"] = static body => At(body, "link", 2).SetHyperlink(null),
    };

    public static IEnumerable<object[]> Edits => s_edits.Keys.Select(static name => new object[] { name });

    private static TextRange At(TextBody body, string text, int length)
    {
        return body.GetRange(AgentText.GetText(body).IndexOf(text, StringComparison.Ordinal), length);
    }

    private static string Plain(XElement element)
    {
        // Where a namespace is declared does not matter.
        var copy = new XElement(element);
        copy.DescendantsAndSelf().Attributes().Where(static attribute => attribute.IsNamespaceDeclaration).Remove();
        return copy.ToString(System.Xml.Linq.SaveOptions.DisableFormatting);
    }

    [TestMethod]
    [DynamicData(nameof(Edits))]
    public void AnEdit_IsOneStepThatCanBeUndone_AndMarksTheLayout(string name)
    {
        using Presentation deck = LoadDeck(s_rich, Autofit);
        PresentationHistory history = deck.EnableHistory(HistoryOptions.Default);
        TextBody body = BodyOf(deck);
        string before = TextBodyXml.Write(body);
        long version = deck.Version;
        Autofit? autofit = body.Properties.Autofit;
        Assert.IsFalse(body.IsLayoutDirty);

        s_edits[name](body);

        string after = TextBodyXml.Write(body);
        Assert.AreNotEqual(before, after);
        Assert.AreEqual(version + 1, deck.Version, "The edit is not one change.");
        Assert.HasCount(1, history.ChangeSets);
        Assert.IsTrue(body.IsLayoutDirty);
        Assert.AreEqual(autofit, body.Properties.Autofit);
        Assert.Contains("fontScale=\"62500\" lnSpcReduction=\"20000\"", after);

        _ = history.Undo();
        Assert.AreEqual(before, TextBodyXml.Write(body));
        _ = history.Redo();
        Assert.AreEqual(after, TextBodyXml.Write(body));
        _ = history.Undo();
        Assert.AreEqual(before, TextBodyXml.Write(body));
    }

    [TestMethod]
    [DynamicData(nameof(Edits))]
    public void AnEdit_OfALoadedDeck_IsSavedAsItIsInTheModel(string name)
    {
        using Presentation deck = LoadDeck(s_rich, Autofit);
        TextBody body = BodyOf(deck);

        s_edits[name](body);

        using Presentation saved = SaveAndLoad(deck);
        Assert.AreEqual(AgentText.GetText(body), AgentText.GetText(BodyOf(saved)));
        Assert.AreEqual(Links(body), Links(BodyOf(saved)));
        Assert.AreEqual(TextBodyXml.Write(body), TextBodyXml.Write(BodyOf(saved)));

        // What an untouched paragraph has in the file stays as it was.
        using Presentation original = LoadDeck(s_rich, Autofit);
        string[] left = [.. Paragraphs(saved).Select(Plain)];
        Assert.AreEqual(left.Length, body.Paragraphs.Count);
        if (name is not ("set text" or "set text, more paragraphs" or "set text, clear" or "delete all"))
        {
            Assert.AreEqual(Plain(Paragraphs(original)[^1]), left[^1]);
        }
    }

    [TestMethod]
    [Requirement("FR-TXT-214")]
    public void ASplitRun_CarriesItsUnknownContentOnBothHalves()
    {
        using Presentation deck = LoadDeck(P(Unknown), Autofit);
        string source = Plain(Paragraphs(deck)[0].Descendants(XName.Get("rPr", A)).Single());

        BodyOf(deck).GetRange(6, 0).SetText("\n");

        using Presentation saved = SaveAndLoad(deck);
        string[] properties = [.. Paragraphs(saved).Select(static paragraph => Plain(paragraph.Descendants(XName.Get("rPr", A)).Single()))];
        CollectionAssert.AreEqual(new[] { source, source }, properties);
        Assert.AreEqual("brave \nworld", AgentText.GetText(BodyOf(saved)));
    }

    [TestMethod]
    public void EditsAroundARun_LeaveItAsTheFileHadIt()
    {
        using Presentation deck = LoadDeck(P(R("one ", "b=\"1\""), Unknown, R(" two", "u=\"sng\"")), Autofit);
        string source = Plain(Paragraphs(deck)[0].Elements(XName.Get("r", A)).ElementAt(1));
        TextBody body = BodyOf(deck);

        At(body, " two", 4).SetText(" 2");
        At(body, "one", 3).Delete();
        body.GetRange(0, 0).SetText("1");

        using Presentation saved = SaveAndLoad(deck);
        XElement[] runs = [.. Paragraphs(saved)[0].Elements(XName.Get("r", A))];
        Assert.HasCount(3, runs);
        Assert.AreEqual(source, Plain(runs[1]));
        Assert.AreEqual("1 brave world 2", AgentText.GetText(BodyOf(saved)));
    }

    // The schema allows no element in a:t. The text of the selected branch is text of the run, and the block is not kept beside it, where every save would add its text once more.
    [TestMethod]
    [DataRow("<a:r><a:t><mc:AlternateContent xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\"><mc:Fallback>x</mc:Fallback></mc:AlternateContent></a:t></a:r>", "x")]
    [DataRow("<a:r><a:t>a<mc:AlternateContent xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\"><mc:Choice Requires=\"v9\" xmlns:v9=\"urn:test:v9\">c</mc:Choice><mc:Fallback>x</mc:Fallback></mc:AlternateContent>b</a:t></a:r>", "axb")]
    [DataRow("<a:fld id=\"{B6F15528-21DE-4FAA-801E-634DDDAF4B2B}\" type=\"x\"><a:t><mc:AlternateContent xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\"><mc:Fallback>x</mc:Fallback></mc:AlternateContent></a:t></a:fld>", "x")]
    [DataRow("<mc:AlternateContent xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\"><mc:Fallback><a:r><a:t><mc:AlternateContent><mc:Fallback>x</mc:Fallback></mc:AlternateContent></a:t></a:r></mc:Fallback></mc:AlternateContent>", "x")]
    public void ABlockInsideTheTextOfARun_DoesNotGrowTheText(string item, string text)
    {
        Presentation deck = LoadDeck(P(item));
        string? first = null;
        for (int i = 0; i < 3; i++)
        {
            Assert.AreEqual(text, AgentText.GetText(BodyOf(deck)), "Load " + i);
            deck.Slides[0].Name = "change " + i;
            Presentation saved = SaveAndLoad(deck);
            deck.Dispose();
            deck = saved;
            string written = Plain(Paragraphs(deck)[0]);
            first ??= written;
            Assert.AreEqual(first, written, "Save " + i);
        }

        deck.Dispose();
    }

    [TestMethod]
    public void ASplitLink_KeepsItsExtensionsOnBothHalves()
    {
        using Presentation deck = LoadDeck(P(Linked));

        _ = BodyOf(deck).Paragraphs[0].SplitAt(2);

        using Presentation saved = SaveAndLoad(deck);
        XElement[] links = [.. Paragraphs(saved).SelectMany(static paragraph => paragraph.Descendants(XName.Get("hlinkClick", A)))];
        Assert.HasCount(2, links);
        Assert.IsTrue(links.All(static link => link.Descendants(XName.Get("ext", A)).Count() == 1));
    }

    [TestMethod]
    public void Edits_LeaveAnAlternateContentBlockAsTheFileHadIt()
    {
        var name = XName.Get("AlternateContent", "http://schemas.openxmlformats.org/markup-compatibility/2006");
        foreach (string edit in new[] { "split next to a block", "split before a block", "split after a block", "delete a paragraph mark before a block", "merge with a block", "insert in a run" })
        {
            using Presentation deck = LoadDeck(s_rich);
            string source = Plain(Paragraphs(deck)[2].Elements(name).Single());

            s_edits[edit](BodyOf(deck));

            using Presentation saved = SaveAndLoad(deck);
            // The shape has an equation too, so the saved shape stands in a block of its own (SR-MTH-005); the first block in a paragraph is that of the choice.
            string written = Plain(PowerSharp.Tests.Formats.Pptx.PageRoundTrip.ReadSource(saved.Slides[0]).Descendants(name).First(static block => block.Parent!.Name.LocalName == "p"));
            Assert.AreEqual(source, written, edit);
        }
    }

    [TestMethod]
    public void Edits_OfTextInsideAnAlternateContentShape_AreSaved()
    {
        const string Sp = "<p:sp><p:nvSpPr><p:cNvPr id=\"2\" name=\"S\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/><p:txBody><a:bodyPr/><a:lstStyle/>";
        string shapes = "<mc:AlternateContent xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\"><mc:Choice Requires=\"v9\" xmlns:v9=\"urn:test:v9\">" + Sp + P(R("abcd", "b=\"1\"")) + "</p:txBody></p:sp></mc:Choice><mc:Fallback>"
            + Sp + P(R("old")) + "</p:txBody></p:sp></mc:Fallback></mc:AlternateContent>";
        using Presentation deck = PowerSharp.Tests.Formats.Pptx.PageRoundTrip.Load(PowerSharp.Tests.Formats.Pptx.AreaDecks.BuildSlide(shapes));

        // The reader does not select the choice, so the text of the shape is that of the fallback.
        Assert.AreEqual("old", AgentText.GetText(BodyOf(deck)));
        BodyOf(deck).GetRange(1, 1).SetText("X\nY");

        using Presentation saved = SaveAndLoad(deck);
        Assert.AreEqual("oX\nYd", AgentText.GetText(BodyOf(saved)));
    }
}
