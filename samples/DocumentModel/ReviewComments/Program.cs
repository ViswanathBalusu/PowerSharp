// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using PowerSharp;

// Sample for FR-DOM-001 (T07.27.02): a reviewer comments on a deck, the author answers and resolves, and the threads are listed after a reload.
var time = new DateTimeOffset(2026, 1, 15, 9, 0, 0, TimeSpan.Zero);
using var deck = Presentation.Create();
SlideLayout layout = deck.Masters[0].Layouts.FindByName("Blank")!;
Slide first = deck.Slides.Add(layout);
Slide second = deck.Slides.Add(layout);

CommentAuthor reviewer = deck.CommentAuthors.Add("Reviewer", "R");
CommentAuthor author = deck.CommentAuthors.Add("Author", "A");
Comment question = first.Comments.Add(reviewer, "Is this figure final?", new CommentOptions { Created = time });
_ = question.AddReply(author, "Yes, as of January.", time.AddHours(1));
question.Status = CommentStatus.Resolved;
_ = second.Comments.Add(reviewer, "Add a source.", new CommentOptions { Created = time.AddHours(2) });

using var output = new MemoryStream();
deck.Save(output, DocumentFormat.Pptx);
output.Position = 0;
using var reloaded = Presentation.Load(output);
foreach (Slide slide in reloaded.Slides)
{
    foreach (Comment comment in slide.Comments)
    {
        Console.WriteLine($"slide {slide.Number}: {comment.Author.Name}: {comment.Text} ({comment.Status}, {comment.Replies.Count} replies)");
    }
}

Console.WriteLine($"repairs {reloaded.LoadReport.Repairs.Count}");
