# Tables

A table is a shape: `slide.Shapes.Shapes.AddTable` creates it, and its rows, columns and cells are read and changed through it. Indexes count from 0. The code below is compiled and run by `TablesGuideSnippets`; `TableLayoutEngine` and `TableAutoFit` are in the package `PowerSharp.Rendering`.

<!-- snippet-context
using PowerSharp;
using PowerSharp.Primitives;
using PowerSharp.Rendering.Tables;
using PowerSharp.Tables;
static Presentation presentation = null!;
static Table table = null!;
-->

## Creation

```csharp
// Creation: rows, columns and a built-in style.
Table table = presentation.Slides[0].Shapes.Shapes.AddTable(3, 3, BuiltInTableStyle.MediumStyle2Accent1);
table.SetText(0, 0, "Region");
table.SetText(1, 0, "North");
```

## Styles and regions

A table style describes regions: the whole table, bands of rows and columns, the first and last row and column, and the corners. `Options` switches them. Where regions meet, rows win over columns and both over bands. `GetEffectiveCellFormat` answers with the format that a cell shows, its own or that of the style.

```csharp
// Styles and regions: the options say which parts of the style show.
table.Options = table.Options with { FirstRow = true, BandedRows = true, LastColumn = true };
EffectiveCellFormat header = table.GetEffectiveCellFormat(0, 0);
```

## Merges

A merged area is a rectangle of cells. `MergeCells` creates it and `UnmergeCells` takes it apart; `GetMergeArea` finds the area of a position.

```csharp
// Merges: the origin keeps the text, the covered cells stay in the grid.
_ = table.MergeCells(new TableRange(2, 0, 1, 3));
TableRange? area = table.GetMergeArea(2, 1);
_ = table.UnmergeCells(2, 0);
```

## Row growth

The height of a row is the least height that it is drawn with. Text that needs more makes the row grow, as in PowerPoint; the file keeps the value that you set.

```csharp
// Row growth: a row height is a minimum, and the layout gives what is drawn.
table.Rows[1].Height = Length.FromPoints(20);
table.SetText(1, 1, "a long text that does not fit on one line of its column");
TableLayout layout = TableLayoutEngine.Layout(table);
Length drawn = layout.EffectiveRowHeights[1];
```

## Auto-fit

```csharp
// Auto-fit: columns to their content, then the text to a height.
ColumnFitResult columns = TableAutoFit.AutoFitColumns(table);
TextShrinkResult shrunk = TableAutoFit.ShrinkTextToFit(table, Length.FromPoints(200));
```

See also the sample [DataTableSample](../../samples/Tables/DataTableSample/Program.cs) and, for agents, [the table operations](../agents/operations/tables.md).
