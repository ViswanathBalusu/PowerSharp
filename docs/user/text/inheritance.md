# Inheritance and effective values

Most text declares little. A title is large because its layout or master says so. This guide says how to read the value that PowerPoint shows, and where it comes from. The chain is in [chapter 11, section 6](../../spec/11-text-model.md). The code blocks are one program, which `TextGuideTests` compiles and runs.

## Declared and effective

```csharp
using var presentation = Presentation.Create();
Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
AutoShape box = slide.Shapes.Shapes.AddTextBox(new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(8), Length.FromInches(2)), "Total");
TextBody body = box.EnsureTextBody();
var run = (Run)body.Paragraphs[0].Items[0];
Length? declared = run.Properties.Size;
Length effective = run.GetEffective().Size;
```

`declared` is `null` here, because the run says nothing about its size. `effective` is the size that is drawn.

## Where a value comes from

```csharp
EffectiveExplanation explanation = run.GetEffective().Explain(RunProperty.Size);
SourceLevel before = explanation.Source;
run.Properties.Size = Length.FromPoints(30);
SourceLevel after = run.GetEffective().Explain(RunProperty.Size).Source;
```

`after` is `SourceLevel.Declared`: the run now decides. `before` names the level that decided until then. The levels, from the strongest, are:

| Level | What declares the value |
|---|---|
| `Declared` | the run or paragraph itself |
| `ListStyle` | the list style of the text body |
| `Placeholder`, `Layout`, `Master` | the placeholders that the shape inherits from |
| `ShapeStyle` | the style reference of the shape |
| `MasterTextStyle` | the title, body or other style of the master |
| `PresentationDefault` | the default text style of the presentation |
| `Theme`, `BuiltInDefault` | the theme, then the value of the standard |

A title or body placeholder does not fall back to the default text style of the presentation.

Paragraph and body properties are read the same way, with `Paragraph.GetEffective()` and `TextBody.GetEffective()`.

```csharp
SourceLevel alignment = body.Paragraphs[0].GetEffective().Explain(ParagraphProperty.Alignment).Source;
EffectiveBullet bullet = body.Paragraphs[0].GetEffectiveBullet();
```
