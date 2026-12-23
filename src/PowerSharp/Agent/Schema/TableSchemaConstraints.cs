// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.Operations.Tables;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>The bounds, descriptions and examples that the schemas of the table operations have beyond what their types say.</summary>
internal static class TableSchemaConstraints
{
    internal static SchemaConstraints AddTo(SchemaConstraints core)
    {
        SharedSchemaDefinition[] definitions =
        [
            new(
                "cellValue",
                typeof(CellValueJson),
                """
                {
                  "description": "The value of a cell: a string, or an object with text or paragraphs, format or both.",
                  "anyOf": [
                    { "type": "string" },
                    {
                      "type": "object",
                      "additionalProperties": false,
                      "properties": { "text": { "type": "string" }, "paragraphs": { "$ref": "#/$defs/textContent" }, "format": { "type": "object", "description": "The CellFormatSpec of setCellFormat: fill, borders, margins, anchor, anchorCenter, vertical, horizontalOverflow." } }
                    }
                  ]
                }
                """),
            new(
                "indexSelection",
                typeof(IndexSelectionJson),
                """
                {
                  "description": "An index from 0, a range with both ends included, or all.",
                  "anyOf": [
                    { "type": "integer", "minimum": 0 },
                    { "const": "all" },
                    {
                      "type": "object",
                      "additionalProperties": false,
                      "required": [ "from", "to" ],
                      "properties": { "from": { "type": "integer", "minimum": 0 }, "to": { "type": "integer", "minimum": 0 } }
                    }
                  ]
                }
                """),
        ];

        SchemaConstraint[] constraints =
        [
            Example(typeof(AddTableOperation), """{ "op": "addTable", "parent": "slide:256", "bounds": { "x": "1in", "y": "1.5in", "width": "8in" }, "headers": [ "Region", "Sales" ], "data": [ [ "North", "120" ], [ "South", "95" ] ], "style": "Medium Style 2 - Accent 1" }"""),
            new(typeof(AddTableOperation), "rows", """{ "minimum": 1, "description": "With columns, for an empty table; otherwise give headers and data." }"""),
            new(typeof(AddTableOperation), "columns", """{ "minimum": 1 }"""),
            new(typeof(AddTableOperation), "style", """{ "description": "The name of a built-in style of PowerPoint, a style ID in braces, or none; the default style when left out." }"""),
            Example(typeof(SetCellsOperation), """{ "op": "setCells", "target": "slide:256/shape:4", "start": { "row": 1, "column": 0 }, "values": [ [ "North", "120" ], [ null, { "text": "95", "format": { "fill": "accent2" } } ] ] }"""),
            Example(typeof(SetTableStyleOperation), """{ "op": "setTableStyle", "target": "slide:256/shape:4", "style": "Light Style 1 - Accent 2", "options": { "firstRow": true, "bandedRows": false } }"""),
            new(typeof(SetTableStyleOperation), "style", """{ "description": "The name of a built-in style of PowerPoint, a style ID in braces, or none." }"""),
            Example(typeof(SetCellFormatOperation), """{ "op": "setCellFormat", "target": "slide:256/shape:4", "range": { "row": 0, "column": 0, "columnSpan": 3 }, "format": { "fill": "accent1", "anchor": "middle", "borders": { "outer": { "color": "tx1", "width": "1pt" } } } }"""),
            Example(typeof(InsertRowsOperation), """{ "op": "insertRows", "target": "slide:256/shape:4", "index": 1, "count": 2, "values": [ [ "Q3", "120" ] ] }"""),
            new(typeof(InsertRowsOperation), "count", """{ "minimum": 1, "maximum": 1000 }"""),
            Example(typeof(InsertColumnsOperation), """{ "op": "insertColumns", "target": "slide:256/shape:4", "index": 2, "width": "1in", "keepTableWidth": false }"""),
            new(typeof(InsertColumnsOperation), "count", """{ "minimum": 1, "maximum": 1000 }"""),
            new(typeof(InsertColumnsOperation), "values", """{ "description": "One list per new column, from the top cell down." }"""),
            Example(typeof(DeleteRowsOperation), """{ "op": "deleteRows", "target": "slide:256/shape:4", "index": 2 }"""),
            new(typeof(DeleteRowsOperation), "count", """{ "minimum": 1 }"""),
            Example(typeof(DeleteColumnsOperation), """{ "op": "deleteColumns", "target": "slide:256/shape:4", "index": 0, "count": 2 }"""),
            new(typeof(DeleteColumnsOperation), "count", """{ "minimum": 1 }"""),
            Example(typeof(MergeCellsOperation), """{ "op": "mergeCells", "target": "slide:256/shape:4", "range": { "row": 0, "column": 0, "columnSpan": 3 } }"""),
            Example(typeof(SplitCellOperation), """{ "op": "splitCell", "target": "slide:256/shape:4/cell:r0c0", "columns": 2 }"""),
            Example(typeof(SetColumnWidthOperation), """{ "op": "setColumnWidth", "target": "slide:256/shape:4", "columns": 0, "width": "2in" }"""),
            Example(typeof(SetRowHeightOperation), """{ "op": "setRowHeight", "target": "slide:256/shape:4", "rows": "all", "equal": true }"""),
            Example(typeof(AutoFitTableOperation), """{ "op": "autoFitTable", "target": "slide:256/shape:4", "mode": "both" }"""),
        ];

        return SchemaConstraints.Create([.. core.Definitions, .. definitions], [.. core.Constraints, .. constraints]);
    }

    private static SchemaConstraint Example(System.Type type, string example)
    {
        return new(type, null, "{ \"examples\": [ " + example + " ] }");
    }
}
