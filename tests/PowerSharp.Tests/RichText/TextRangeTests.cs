// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.RichText;
using PowerSharp.Testing;
using static PowerSharp.Tests.RichText.EditFixture;

namespace PowerSharp.Tests.RichText;
/// <summary>Creation, boundaries and staleness of <see cref="TextRange"/> (T11.10.02, spec 11 IR-TXT-005 and FR-TXT-237).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("IR-TXT-005")]
[Requirement("FR-TXT-237")]
public sealed class TextRangeTests
{
    private const string Field = "<a:fld id=\"{B6F15528-21DE-4FAA-801E-634DDDAF4B2B}\" type=\"slidenum\"><a:t>123</a:t></a:fld>";

    [TestMethod]
    public void GetRange_OfTheBody_GivesTheTextAcrossParagraphs()
    {
        TextBody body = Read(P(R("abc"), "<a:br/>", R("de")) + P(R("fgh")));

        TextRange range = body.GetRange(2, 6);

        Assert.AreSame(body, range.Body);
        Assert.AreEqual(2, range.Start);
        Assert.AreEqual(6, range.Length);
        Assert.AreEqual("c\nde\nf", range.Text);
        Assert.AreEqual("2..8", range.ToString());
        Assert.AreEqual(string.Empty, body.GetRange(10, 0).Text);
    }

    [TestMethod]
    public void GetRange_OfAParagraph_CountsFromTheParagraph()
    {
        TextBody body = Read(P(R("abc")) + P(R("defg")));

        TextRange range = body.Paragraphs[1].GetRange(1, 2);

        Assert.AreEqual("ef", range.Text);
        Assert.AreEqual(5, range.Start);
        Assert.AreEqual(body.GetRange(5, 2), range);
        Assert.IsTrue(body.GetRange(5, 2) == range);
        Assert.IsTrue(body.GetRange(5, 1) != range);
        Assert.AreEqual(body.GetRange(5, 2).GetHashCode(), range.GetHashCode());
    }

    [TestMethod]
    public void GetRange_OutsideTheText_Throws()
    {
        TextBody body = Read(P(R("abc")) + P(R("d")));

        Assert.AreEqual("start", Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => body.GetRange(-1, 0)).ParamName);
        Assert.AreEqual("start", Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => body.GetRange(6, 0)).ParamName);
        Assert.AreEqual("length", Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => body.GetRange(3, 3)).ParamName);
        Assert.AreEqual("length", Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => body.GetRange(3, int.MaxValue)).ParamName);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => body.Paragraphs[0].GetRange(0, 4));
        Assert.ThrowsExactly<InvalidOperationException>(() => new Paragraph().GetRange(0, 0));
    }

    [TestMethod]
    public void GetRange_ThatSplitsAFieldOrASurrogatePair_NamesTheNearestOffsets()
    {
        TextBody body = Read(P(R("a")) + P(R("b"), Field, R("\U0001F600c")));

        ArgumentException atStart = Assert.ThrowsExactly<ArgumentException>(() => body.GetRange(4, 2));
        ArgumentException atEnd = Assert.ThrowsExactly<ArgumentException>(() => body.GetRange(2, 3));
        ArgumentException surrogate = Assert.ThrowsExactly<ArgumentException>(() => body.GetRange(7, 1));

        Assert.AreEqual("start", atStart.ParamName);
        Assert.Contains("1 and 4", atStart.Message);
        Assert.AreEqual("length", atEnd.ParamName);
        Assert.Contains("1 and 4", atEnd.Message);
        Assert.Contains("surrogate pair", surrogate.Message);
        Assert.Contains("4 and 6", surrogate.Message);
        Assert.AreEqual("123", body.GetRange(3, 3).Text);
    }

    [TestMethod]
    public void GetRange_OverAMathItem_CountsItAsOneCharacter()
    {
        using Presentation deck = LoadDeck(P(R("x"), "<a14:m><m:oMath xmlns:m=\"http://schemas.openxmlformats.org/officeDocument/2006/math\"><m:r><m:t>abc</m:t></m:r></m:oMath></a14:m>"));
        TextBody body = BodyOf(deck);

        Assert.AreEqual(2, AgentText.GetLength(body));
        body.GetRange(1, 1).Delete();

        Assert.AreEqual("x", AgentText.GetText(body));
        Assert.HasCount(1, body.Paragraphs[0].Items);
    }

    [TestMethod]
    public void ARange_AfterAnyChangeOfItsBody_CannotBeUsed()
    {
        (string Name, Action<TextBody> Change)[] changes =
        [
            ("text", static body => ((Run)body.Paragraphs[0].Items[0]).Text = "xyz"),
            ("run property", static body => ((Run)body.Paragraphs[0].Items[0]).Properties.Bold = true),
            ("paragraph property", static body => body.Paragraphs[1].Properties.Level = 2),
            ("item", static body => body.Paragraphs[1].AppendRun("x")),
            ("paragraph", static body => body.AddParagraph("x")),
            ("move", static body => body.MoveParagraph(0, 1)),
            ("body property", static body => body.Properties.Autofit = new Autofit.Shape()),
        ];
        foreach ((string name, Action<TextBody> change) in changes)
        {
            TextBody body = Read(P(R("abc")) + P(R("d")));
            TextRange range = body.GetRange(0, 2);
            Assert.AreEqual("ab", range.Text, name);

            change(body);

            Assert.ThrowsExactly<InvalidOperationException>(() => range.Text, name);
            Assert.ThrowsExactly<InvalidOperationException>(() => range.ToRef(), name);
            Assert.ThrowsExactly<InvalidOperationException>(() => range.SetText("x"), name);
            Assert.ThrowsExactly<InvalidOperationException>(range.Delete, name);
            Assert.ThrowsExactly<InvalidOperationException>(() => range.SetHyperlink(null), name);
            Assert.AreEqual(0, range.Start, name);
        }
    }

    [TestMethod]
    public void ARange_AfterAnUndo_CannotBeUsed()
    {
        using Presentation deck = LoadDeck(P(R("abc")) + P(R("d")));
        PowerSharp.AgentInterface.History.PresentationHistory history = deck.EnableHistory(PowerSharp.AgentInterface.History.HistoryOptions.Default);
        TextBody body = BodyOf(deck);
        Action[] edits = [() => body.AddParagraph("x"), () => body.MoveParagraph(0, 1), () => body.Paragraphs[0].AppendRun("x"), () => body.RemoveParagraphAt(0)];
        foreach (Action edit in edits)
        {
            edit();
            TextRange afterEdit = body.GetRange(0, 1);
            _ = history.Undo();
            Assert.ThrowsExactly<InvalidOperationException>(() => afterEdit.Text);
            TextRange afterUndo = body.GetRange(0, 1);
            _ = history.Redo();
            Assert.ThrowsExactly<InvalidOperationException>(() => afterUndo.Text);
            _ = history.Undo();
        }
    }

    [TestMethod]
    public void ARange_FromBeforeAChangeThatWasUndone_CannotBeUsed_AlsoAfterNewRangesAndChanges()
    {
        using Presentation deck = LoadDeck(P(R("abc")) + P(R("d")));
        PowerSharp.AgentInterface.History.PresentationHistory history = deck.EnableHistory(PowerSharp.AgentInterface.History.HistoryOptions.Default);
        TextBody body = BodyOf(deck);
        TextRange first = body.GetRange(0, 1);
        Assert.AreEqual(first, body.GetRange(0, 1), "Without a change in between, ranges of the same offsets are equal.");

        body.AddParagraph("x");
        _ = history.Undo();

        Assert.ThrowsExactly<InvalidOperationException>(() => first.Text);
        TextRange second = body.GetRange(0, 1);
        Assert.AreNotEqual(first, second);
        Assert.AreEqual("a", second.Text);
        Assert.ThrowsExactly<InvalidOperationException>(() => first.Text);
    }

    [TestMethod]
    public void TheDefaultRange_CannotBeUsed()
    {
        Assert.ThrowsExactly<InvalidOperationException>(() => default(TextRange).Body);
        Assert.ThrowsExactly<InvalidOperationException>(() => default(TextRange).Text);
        Assert.ThrowsExactly<InvalidOperationException>(() => default(TextRange).Delete());
        Assert.AreEqual(default, default(TextRange));
    }

    [TestMethod]
    public void ToRef_InOneParagraph_NamesTheParagraph()
    {
        using Presentation deck = LoadDeck(P(R("abc")) + P(R("defg")));
        TextBody body = BodyOf(deck);

        string inOne = body.GetRange(5, 2).ToRef().ToString();
        string across = body.GetRange(1, 5).ToRef().ToString();

        Assert.EndsWith("/para:1@1..3", inOne);
        Assert.EndsWith("/text@1..6", across);
    }
}
