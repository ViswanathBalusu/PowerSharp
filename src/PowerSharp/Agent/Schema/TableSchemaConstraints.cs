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
                  "description": "The text of a cell: a string, or an object with exactly one of text and paragraphs.",
                  "anyOf": [
                    { "type": "string" },
                    {
                      "type": "object",
                      "additionalProperties": false,
                      "properties": { "text": { "type": "string" }, "paragraphs": { "$ref": "#/$defs/textContent" } }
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
            Example(typeof(InsertRowsOperation), """{ "op": "insertRows", "target": "slide:256/shape:4", "index": 1, "count": 2, "values": [ [ "Q3", "120" ] ] }"""),
            new(typeof(InsertRowsOperation), "count", """{ "minimum": 1, "maximum": 1000 }"""),
            Example(typeof(InsertColumnsOperation), """{ "op": "insertColumns", "target": "slide:256/shape:4", "index": 2, "width": "1in", "keepTableWidth": true }"""),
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
