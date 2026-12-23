// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using static PowerSharp.Tests.Agent.Lint.DocumentLintDecks;

namespace PowerSharp.Tests.Concurrency;

/// <summary>Threads that only read an unmodified deck get the same answers (NFR-DOM-006, FR-ARC-070).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("NFR-DOM-006")]
public sealed class DocumentModelConcurrencyTests
{
    private const int Threads = 8;
    private const int Rounds = 50;

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void EightReaders_SeeTheSameSlidesChainsCommentsAndProperties()
    {
        using Presentation presentation = Deck(slides: 20, layout: 1);
        for (int i = 0; i < presentation.Slides.Count; i++)
        {
            Slide slide = presentation.Slides[i];
            Title(slide, "Slide " + i.ToString(CultureInfo.InvariantCulture));
            _ = slide.Comments.Add(presentation.CommentAuthors.Add("Reader", "R"), "Note " + i.ToString(CultureInfo.InvariantCulture));
        }

        presentation.Properties.Core.Title = "Read me";

        // Nothing is read before the threads start, so that they also race for whatever is built on first use.
        string[] results = new string[Threads];
        using var start = new Barrier(Threads);
        Thread[] threads =
        [
            .. Enumerable.Range(0, Threads).Select(n => new Thread(() =>
            {
                start.SignalAndWait();
                string first = Read(presentation);
                for (int round = 1; round < Rounds; round++)
                {
                    if (Read(presentation) != first)
                    {
                        return;
                    }
                }

                results[n] = first;
            })),
        ];
        Array.ForEach(threads, static thread => thread.Start());
        Array.ForEach(threads, static thread => thread.Join());

        Assert.IsTrue(results.All(result => result == results[0] && result is not null));
        Assert.AreEqual(Read(presentation), results[0]);
    }

    private static string Read(Presentation presentation)
    {
        var builder = new StringBuilder(presentation.Properties.Core.Title);
        foreach (Slide slide in presentation.Slides)
        {
            builder.Append('|').Append(slide.Id).Append(' ').Append(slide.Layout!.Name);
            foreach (Shape shape in slide.Shapes.Descendants())
            {
                builder.Append(' ').Append(shape.Name).Append(':').Append(shape.GetPlaceholderChain().Count);
                builder.Append(shape is AutoShape { TextBody: { } text } ? text.GetPlainText() : string.Empty);
            }

            foreach (Comment comment in slide.Comments)
            {
                builder.Append(' ').Append(comment.Author.Name).Append(':').Append(comment.Text);
            }
        }

        return builder.ToString();
    }
}
