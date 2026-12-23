# Agent text and offsets

Agents and programs address text by offsets into the *agent text* of a paragraph or a body. This guide says what that text is. The reference is [chapter 11, section 7](../../spec/11-text-model.md). The code blocks are one program, which `TextGuideTests` compiles and runs.

## The text

Paragraphs are separated by `\n`. A line break inside a paragraph is `\n` too, so the paragraphs of the model, not the characters of the text, say which is which. A field stands as its cached text. (Input differs: `SetText` and the operations make a line break from `\u000b`, and a new paragraph from `\n`.)

```csharp
using var presentation = Presentation.Create();
Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
AutoShape box = slide.Shapes.Shapes.AddTextBox(new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(8), Length.FromInches(2)), "x");
TextBody body = box.EnsureTextBody();
body.SetText("Revenue\nCosts");
_ = body.Paragraphs[0].AppendLineBreak();
_ = body.Paragraphs[0].AppendRun("by region");
string text = AgentText.GetText(body);
int length = AgentText.GetLength(body);
```

## Offsets

An offset counts UTF-16 code units. `ToBodyOffset` turns a place in a paragraph into a place in the body, and `TryGetParagraphOffset` does the reverse.

```csharp
int bodyOffset = AgentText.ToBodyOffset(body, 1, 2);
bool found = AgentText.TryGetParagraphOffset(body, bodyOffset, out int paragraph, out int offset);
```

An offset inside a surrogate pair or inside a field is not a boundary, and an edit there is refused.

```csharp
bool boundary = AgentText.IsBoundary(body, bodyOffset);
TextRange range = body.GetRange(0, 7);
```

## What an agent sees

The DeckView holds the text of each shape. An operation that edits text takes the reference of the shape and offsets into this text. See [the agent catalogue](../../agents/codes/PSA11xx.md) for the errors of those operations.
