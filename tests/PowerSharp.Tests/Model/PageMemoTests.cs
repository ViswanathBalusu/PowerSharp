// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Privacy;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Model;

/// <summary>What is remembered of the pages of a deck, and that the checks which use it see every change (NFR-AGT-001).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("NFR-AGT-001")]
public sealed class PageMemoTests
{
    private static readonly byte[] s_png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");
    private static readonly Rect2D s_box = new(Length.FromPoints(10), Length.FromPoints(10), Length.FromPoints(200), Length.FromPoints(100));

    [TestMethod]
    public void Get_ReadsAPageAgainOnlyWhenItOrSomethingSharedChanged()
    {
        using Presentation deck = CreateDeck();
        (Slide first, Slide second) = (deck.Slides[0], deck.Slides[1]);
        object key = new();
        var read = new List<SlideBase>();
        string[] all = ReadAll();
        CollectionAssert.AreEqual(new SlideBase[] { first, second, first.Layout! }, read);

        Assert.AreSame(all[0], ReadAll()[0]);
        CollectionAssert.AreEqual(new SlideBase[] { first, second, first.Layout! }, read);

        read.Clear();
        ((AutoShape)second.Shapes.Shapes[0]).TextBody!.SetText("other");
        _ = ReadAll();
        CollectionAssert.AreEqual(new SlideBase[] { second }, read);

        read.Clear();
        first.Layout!.Name = "Other";
        _ = ReadAll();
        CollectionAssert.AreEqual(new SlideBase[] { first, second, first.Layout! }, read);

        // Another key is another value.
        Assert.AreNotSame(all[0], PageMemo.For(deck).Get(first, new object(), static page => new string('x', 2)));

        string[] ReadAll()
        {
            return [.. new SlideBase[] { first, second, first.Layout! }.Select(page => PageMemo.For(deck).Get(page, key, of =>
            {
                read.Add(of);
                return new string('x', 2);
            }))];
        }
    }

    [TestMethod]
    public void AnUndoneChange_IsAChange()
    {
        using Presentation deck = CreateDeck();
        int reads = 0;
        object key = new();
        Read();
        ((AutoShape)deck.Slides[0].Shapes.Shapes[0]).TextBody!.SetText("other");
        Read();
        _ = deck.History!.Undo();
        Read();
        Read();
        Assert.AreEqual(3, reads);

        void Read()
        {
            _ = PageMemo.For(deck).Get(deck.Slides[0], key, _ =>
            {
                reads++;
                return new object();
            });
        }
    }

    // After each change every check says what it says when nothing is remembered, which a change of something shared makes sure of.
    [TestMethod]
    public void ChecksOfTheDeck_SeeEveryChange()
    {
        using Presentation deck = CreateDeck();
        Slide first = deck.Slides[0];
        Slide second = deck.Slides[1];
        var box = (AutoShape)first.Shapes.Shapes[0];
        (string Name, Action Change)[] changes =
        [
            ("nothing", static () => { }),
            ("text", () => box.TextBody!.SetText("Write to someone@example.com or call +1 202 555 0143")),
            ("font", () => box.TextBody!.Paragraphs[0].Runs.First().Properties.Latin = new TextFont("Georgia")),
            ("language", () => box.TextBody!.Paragraphs[0].Runs.First().Properties.Language = "de-DE"),
            ("link", () => box.TextBody!.Paragraphs[0].Runs.First().Properties.ClickHyperlink = Hyperlink.ToUrl("http://192.0.2.7/a?mail=other@example.com")),
            ("link to a slide", () => ((AutoShape)second.Shapes.Shapes[0]).TextBody!.Paragraphs[0].Runs.First().Properties.ClickHyperlink = Hyperlink.ToSlide(first)),
            ("name", () => box.AltText = "a picture of someone@example.org"),
            ("picture", () => _ = second.Shapes.Shapes.AddPicture(deck.Images.Add(s_png).Reference, s_box)),
            ("group", () => _ = second.Shapes.Group([.. second.Shapes.Shapes])),
            ("notes", () => first.EnsureNotes().Text = "ask third@example.com"),
            ("text of the notes", () => first.EnsureNotes().Text = "ask fourth@example.com"),
            ("comment", () => _ = first.Comments.Add(deck.CommentAuthors.Add("Ada", "A"), "mail fifth@example.com")),
            ("layout", () => _ = first.Layout!.Shapes.Shapes.AddTextBox(s_box, "sixth@example.com")),
            ("master", () => _ = deck.Masters[0].Shapes.Shapes.AddTextBox(s_box, "seventh@example.com")),
            ("shape gone", () => first.Shapes.Shapes.Remove(box)),
            ("undo", UndoTwice),
            ("slide moved", () => deck.Slides.Move(second, 0)),
            ("slide gone", () => deck.Slides.Remove(first)),
            ("undo of that", UndoTwice),
            ("text after it", () => ((AutoShape)deck.Slides[1].Shapes.Shapes[0]).TextBody!.SetText("eighth@example.com")),
        ];
        string before = string.Empty;
        foreach ((string name, Action change) in changes)
        {
            change();
            string known = Describe(deck);
            deck.Masters[0].Name = deck.Masters[0].Name == "A" ? "B" : "A";
            Assert.AreEqual(Describe(deck), known, "After: " + name);
            if (name is "text" or "font" or "link" or "picture" or "notes" or "comment" or "layout" or "master" or "slide gone")
            {
                Assert.AreNotEqual(before, known, "No check sees: " + name);
            }

            before = known;
        }

        // The new name of the master after a change is a step of its own.
        void UndoTwice()
        {
            Assert.IsNotNull(deck.History!.Undo());
            Assert.IsNotNull(deck.History!.Undo());
        }
    }

    private static Presentation CreateDeck()
    {
        var deck = Presentation.Create(new CreateOptions { EnableHistory = true });
        for (int i = 0; i < 2; i++)
        {
            Slide slide = deck.Slides.Add(deck.Masters[0].Layouts[^1]);
            while (slide.Shapes.Shapes.Count > 0)
            {
                slide.Shapes.Shapes.RemoveAt(0);
            }

            _ = slide.Shapes.Shapes.AddTextBox(s_box, "Some text");
        }

        return deck;
    }

    private static string Describe(Presentation deck)
    {
        return string.Join('\n', new DeckLinter().Lint(deck).Findings.Select(static finding => $"lint {finding.RuleId} {finding.Message} {finding.Ref}")
            .Concat(Redactor.FindInModel(deck, default).Findings.Select(static finding => $"personal {finding}"))
            .Concat(deck.GetExternalResources().Select(static resource => $"resource {resource}"))
            .Concat(HyperlinkQuery.ReadPresentation(deck).Select(static use => $"link {use}"))
            .Concat(deck.Fonts.GetUsedFonts().Select(static font => $"font {font.Typeface} {font.Slot} {font.CharacterCount} {string.Join(',', font.Refs)}")));
    }
}
