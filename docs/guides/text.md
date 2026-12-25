# Text

The text of a shape is a `TextBody` of paragraphs, and a paragraph holds runs and other items. A run changes only what you set on it.

<!-- snippet-context
using PowerSharp;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Shapes;
static Presentation presentation = null!;
static AutoShape shape = null!;
-->

## Write and format

```csharp
TextBody body = shape.EnsureTextBody();
body.SetText("Markets\nEurope\nAsia");
Run run = body.Paragraphs[0].AppendRun(" 2026");
run.Properties.Bold = true;
run.Properties.Size = Length.FromPoints(28);
body.Paragraphs[1].Properties.Bullet = new Bullet.Character("\u2022");
body.Paragraphs[1].ApplyDefaultIndents();
body.Paragraphs[2].IncreaseLevel();
Console.WriteLine(body.GetPlainText());
```

## Replace

A replacement across runs keeps the format of every run.

```csharp
TextReplaceResult result = presentation.ReplaceText("revenue", "income", replaceOptions: new ReplaceOptions { PreserveCase = true });
Console.WriteLine(result.Replaced);
```

See the samples [BulletsAndNumbering](../../samples/Text/BulletsAndNumbering/Program.cs), [FieldsAndFooters](../../samples/Text/FieldsAndFooters/Program.cs) and [FormattingPreservingReplace](../../samples/Text/FormattingPreservingReplace/Program.cs).
