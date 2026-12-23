# The text model

This guide says how text is held in a presentation and how to edit it. The reference is [chapter 11](../../spec/11-text-model.md); the code blocks are one program, which `TextGuideTests` compiles and runs.

A shape with text has a `TextBody`. A body holds paragraphs, a paragraph holds items (runs, line breaks, fields and equations), and a run holds text with one set of formatting. A body always has at least one paragraph.

## A first body

```csharp
using var presentation = Presentation.Create();
Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
AutoShape box = slide.Shapes.Shapes.AddTextBox(new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(8), Length.FromInches(4)), "Plan");
TextBody body = box.EnsureTextBody();
body.SetText("Revenue plan\nCosts and risks");
```

`SetText` makes one paragraph for each line. It keeps the formatting of what it replaces; `TextSetMode` chooses otherwise.

## Paragraphs and runs

```csharp
Paragraph first = body.Paragraphs[0];
Run year = first.AppendRun(" 2026");
year.Properties.Bold = true;
year.Properties.Size = Length.FromPoints(28);
_ = first.AppendLineBreak();
_ = first.AppendRun("Draft");
Paragraph added = body.AddParagraph("Next steps");
added.IncreaseLevel();
```

A property that is `null` is not declared: the value then comes from the levels above, as [inheritance](inheritance.md) says. Set a property back to `null` to remove it.

## Splitting and merging

```csharp
Paragraph second = added.SplitAt(4);
added.MergeWithNext();
body.MoveParagraph(body.Paragraphs.Count - 1, 0);
```

## Cleaning up

After many edits a paragraph can hold many runs with the same formatting, and values that repeat what is inherited. Both can be removed without changing how the slide looks.

```csharp
_ = body.NormalizeRuns();
int removed = first.RemoveRedundantFormatting();
```

## Markdown

```csharp
body.SetMarkdown("**Bold** and *italic*\n\n- one\n- two");
string markdown = body.ToMarkdown();
```
