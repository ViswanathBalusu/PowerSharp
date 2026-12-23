# Search and replace

This guide says how to find and replace text while keeping its formatting. The reference is [chapter 11, section 9](../../spec/11-text-model.md). The code blocks are one program, which `TextGuideTests` compiles and runs.

## Finding

```csharp
using var presentation = Presentation.Create();
Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
AutoShape box = slide.Shapes.Shapes.AddTextBox(new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(8), Length.FromInches(2)), "Revenue 2025 and revenue 2026");
IReadOnlyList<TextMatch> matches = presentation.FindText("revenue");
IReadOnlyList<TextMatch> exact = presentation.FindText("revenue", new TextSearchOptions { MatchCase = true, WholeWords = true });
string context = matches[0].Context;
```

The search covers the slides, and `TextSearchOptions.Scopes` adds notes and other parts. A match can lie across several runs.

## Replacing

The replacement takes the formatting of the first character that it replaces, and the runs around it keep theirs.

```csharp
TextReplaceResult result = presentation.ReplaceText("revenue", "income", replaceOptions: new ReplaceOptions { PreserveCase = true });
int count = result.Replaced;
```

With `PreserveCase`, `Revenue` becomes `Income` and `revenue` becomes `income`.

## Regular expressions

```csharp
var regex = new TextSearchOptions { UseRegex = true, RegexTimeout = TimeSpan.FromSeconds(1) };
_ = presentation.ReplaceText(@"20(\d\d)", "FY$1", regex);
```

A pattern that takes too long ends with an error, and nothing is replaced.

## Highlighting

```csharp
int highlighted = box.EnsureTextBody().HighlightText("income", ColorSpec.FromSrgb(255, 255, 0));
```
