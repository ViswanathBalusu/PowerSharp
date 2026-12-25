// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.RichText;
using PowerSharp.Tables.Effective;

namespace PowerSharp.Tables;

public sealed partial class TableCell : ITableTextLevelProvider
{
    // The level of the run chain of chapter 11 (spec 13 section 6.5); null without a contribution. Reads the model only.
    TableTextLevel? ITableTextLevelProvider.GetTableTextLevel()
    {
        if (Row?.Table is not { } table || TableStyleResolver.Resolve(table) is not { } style)
        {
            return null;
        }

        EffectiveTableTextStyle text = TableTextStyleProvider.Resolve(style, RegionClassifier.Classify(table, RowIndex, ColumnIndex));
        return text.Bold.Value is null && text.Italic.Value is null && text.Latin.Value is null && text.EastAsian.Value is null
            && text.ComplexScript.Value is null && text.Color.Value is null
            ? null
            : new TableTextLevel(text.Bold.Value, text.Italic.Value, text.Latin.Value, text.EastAsian.Value, text.ComplexScript.Value, text.Color.Value, style);
    }
}
