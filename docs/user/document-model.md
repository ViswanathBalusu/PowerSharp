# The document model

Status: draft · Task: [T07.27.01](../backlog/E07-document-model.md) · Spec: [chapter 07](../spec/07-document-model.md)

This guide says how a presentation is put together: its pages, placeholders, headers and footers, sections, comments, properties and hyperlinks, and how slides are taken from another deck. The code blocks are one program; `DocumentModelGuideTests` in `tests/PowerSharp.Tests` compiles and runs it. Runnable samples are in [samples/DocumentModel](../../samples/DocumentModel): `BuildFromTemplate`, `MergeDecks` and `ReviewComments`.

## Pages

A `Presentation` holds slide masters, each with its layouts, and slides, each bound to one layout. Notes pages, the notes master and the handout master are pages too. Every page has a shape tree, a name and a theme that it inherits or overrides. A save needs at least one master and every master at least one layout.

```csharp
using var deck = Presentation.Create();
SlideMaster master = deck.Masters[0];
SlideLayout content = master.Layouts.FindByName("Title and Content")!;
Slide slide = deck.Slides.Add(content);
NotesSlide notes = slide.EnsureNotes();
notes.Text = "Open with the number.";
```

`Slides.Add`, `Insert`, `Move` and `RemoveAt` change the order. `Layouts.RemoveUnused()` and `Masters.RemoveUnused()` remove what no slide uses; `Remove` takes a layout or master to move dependent slides to.

```csharp
int removed = master.Layouts.RemoveUnused();
```

## Placeholders and the chain

A placeholder shape on a slide takes what it does not set itself from the matching placeholder of its layout, and that one from the master. `GetPlaceholderChain()` lists the parents of a shape, nearest first; `GetPlaceholderParent()` gives the first of them. The match is by index and type (chapter 07, section 6).

```csharp
var title = (AutoShape)slide.Shapes.Shapes.First(shape => shape.Placeholder?.Type == PlaceholderType.Title);
title.TextBody!.SetText("Quarterly results");
IReadOnlyList<Shape> chain = title.GetPlaceholderChain();
```

## Headers and footers

A slide shows a slide number, footer or date when it has the placeholder for it. `Slide.HeaderFooter` turns them on and off and sets their text; `Presentation.HeaderFooter` does it for the whole deck.

```csharp
slide.HeaderFooter.SetSlideNumberVisible(true);
slide.HeaderFooter.FooterText = "Internal";
slide.HeaderFooter.SetFooterVisible(true);
```

## Sections

Sections split the slide list into named, contiguous groups. Every slide belongs to at most one section, and moving a section moves its slides.

```csharp
Section results = deck.Sections.Add("Results", slide);
```

## Comments

Comments hang on a slide, have an author of the presentation and can have replies. A modern comment has a status.

```csharp
CommentAuthor reviewer = deck.CommentAuthors.Add("Reviewer", "R");
Comment comment = slide.Comments.Add(reviewer, "Check the figure.");
_ = comment.AddReply(reviewer, "Checked.");
comment.Status = CommentStatus.Resolved;
```

## Properties

`Presentation.Properties` holds the core, extended and custom document properties.

```csharp
deck.Properties.Core.Title = "Quarterly results";
deck.Properties.Custom.Set("Cost centre", PropertyValue.From("A-12"));
```

## Hyperlinks

A click on a shape or a run of text can open a URL, go to a slide or start an action. `Classify()` says how risky a link is; `ToUrl` refuses unsafe schemes unless told otherwise.

```csharp
title.ClickAction = Hyperlink.ToUrl("https://example.com/results");
HyperlinkRisk risk = title.ClickAction.Classify();
```

## Importing slides

`Importer.ImportSlides` copies slides of another presentation with their layouts and masters, and says what it reused and what it copied.

```csharp
using var source = Presentation.Create();
Slide appendix = source.Slides.Add(source.Masters[0].Layouts.FindByName("Title Only")!);
ImportResult imported = deck.Importer.ImportSlides(source, [appendix], deck.Slides.Count);
```

## Agents

The same work is available as operations of the agent interface; see [chapter 38](../spec/38-ai-agent-interface.md). An agent can name a layout by what the slide is for, `{"layout": {"hint": "bullets"}}`, without knowing the layout names.
