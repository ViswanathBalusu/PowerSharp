// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Slides;

/// <summary>Tests of the index of dependent slides (T07.10.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-048")]
public sealed class DependentsIndexTests
{
    [TestMethod]
    public void AfterRandomOperations_TheIndexEqualsAFullScan()
    {
        Presentation presentation = SlideEditDeck.New();
        var master = new SlideMaster(presentation);
        _ = presentation.PageIds.AssignNewId(master);
        presentation.Masters.AttachLast(master);
        SlideLayout[] layouts = [SlideEditDeck.AddLayout(presentation, "title"), SlideEditDeck.AddLayout(presentation, "title"), SlideEditDeck.AddLayout(presentation, "title")];
        var other = new SlideLayout(presentation);
        _ = presentation.PageIds.AssignNewId(other);
        master.Layouts.AttachLast(other);
        SlideLayout[] all = [.. layouts, other];

        var random = new Random(48);
        DeckTransaction? transaction = null;
        for (int step = 0; step < 5000; step++)
        {
            SlideCollection slides = presentation.Slides;
            int choice = random.Next(12);
            if (choice < 3 || slides.Count == 0)
            {
                _ = slides.Insert(random.Next(slides.Count + 1), all[random.Next(all.Length)]);
            }
            else if (choice < 5)
            {
                slides.RemoveAt(random.Next(slides.Count));
            }
            else if (choice < 8)
            {
                slides[random.Next(slides.Count)].Layout = all[random.Next(all.Length)];
            }
            else if (choice == 8)
            {
                slides.Move(slides[random.Next(slides.Count)], random.Next(slides.Count));
            }
            else if (choice == 9 && transaction is null)
            {
                transaction = DeckTransaction.Begin(presentation);
            }
            else if (choice >= 10 && transaction is not null)
            {
                if (choice == 10)
                {
                    transaction.Rollback();
                }
                else
                {
                    transaction.Commit();
                }

                transaction.Dispose();
                transaction = null;
            }

            if (step % 50 == 0 || choice >= 10)
            {
                AssertEqualsScan(presentation, all);
            }
        }

        transaction?.Dispose();
        AssertEqualsScan(presentation, all);
        Assert.IsTrue(presentation.Slides.Count > 0);
    }

    [TestMethod]
    public void RemovedAndReboundSlides_LeaveTheList()
    {
        Presentation presentation = SlideEditDeck.New();
        SlideLayout first = SlideEditDeck.AddLayout(presentation, "title");
        SlideLayout second = SlideEditDeck.AddLayout(presentation, "title");
        Slide a = presentation.Slides.Add(first);
        Slide b = presentation.Slides.Add(first);

        b.Layout = second;
        CollectionAssert.AreEqual(new List<Slide> { a }, first.DependentSlides.ToList());
        CollectionAssert.AreEqual(new List<Slide> { b }, second.DependentSlides.ToList());
        CollectionAssert.AreEqual(new List<Slide> { a, b }, presentation.Masters[0].DependentSlides.ToList());

        presentation.Slides.Remove(a);
        Assert.AreEqual(0, first.DependentSlides.Count);
    }

    private static void AssertEqualsScan(Presentation presentation, SlideLayout[] layouts)
    {
        foreach (SlideLayout layout in layouts)
        {
            string scan = Ids(presentation.Slides.Where(slide => ReferenceEquals(slide.Layout, layout)));
            Assert.AreEqual(scan, Ids(layout.DependentSlides, sorted: true));
        }

        foreach (SlideMaster master in presentation.Masters)
        {
            Assert.AreEqual(Ids(presentation.Slides.Where(slide => ReferenceEquals(slide.Layout?.Master, master))), Ids(master.DependentSlides, sorted: true));
        }
    }

    // The scan is sorted here; the index is compared in the order it returns.
    private static string Ids(IEnumerable<Slide> slides, bool sorted = false)
    {
        return string.Join(' ', sorted ? slides.Select(static slide => slide.Id) : slides.Select(static slide => slide.Id).Order());
    }
}
