# Presentations and slides

A `Presentation` holds masters, layouts and slides. Every slide is made from a layout, and its placeholders take position and format from the layout until you change them.

<!-- snippet-context
using PowerSharp;
static Presentation presentation = null!;
static Presentation other = null!;
-->

## Add and arrange slides

```csharp
SlideLayout layout = presentation.Masters[0].Layouts.FindByName("Title and Content")!;
Slide slide = presentation.Slides.Add(layout);
_ = presentation.Slides.AddClone(slide);
presentation.Slides.Move(slide, 0);
slide.Hidden = true;
```

## Sections and import from another deck

```csharp
ImportResult result = presentation.Importer.ImportSlides(other, [.. other.Slides], presentation.Slides.Count);
_ = presentation.Sections.Add("Appendix", result.Slides[0]);
```

## Comments, notes and properties

```csharp
Slide first = presentation.Slides[0];
CommentAuthor reviewer = presentation.CommentAuthors.Add("Reviewer", "R");
Comment comment = first.Comments.Add(reviewer, "Is this figure final?");
comment.Status = CommentStatus.Resolved;
_ = first.EnsureNotes();
presentation.Properties.Core.Title = "Annual review";
```

See the samples [MergeDecks](../../samples/DocumentModel/MergeDecks/Program.cs), [BuildFromTemplate](../../samples/DocumentModel/BuildFromTemplate/Program.cs) and [ReviewComments](../../samples/DocumentModel/ReviewComments/Program.cs).
