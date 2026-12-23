// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.AgentInterface.Operations.Text;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>The bounds, descriptions and examples that the schemas of the text operations have beyond what their types say.</summary>
internal static class TextSchemaConstraints
{
    internal static SchemaConstraints AddTo(SchemaConstraints core)
    {
        SharedSchemaDefinition[] definitions =
        [
            new(
                "paragraphSource",
                typeof(ParagraphSourceJson),
                """{ "description": "The paragraph whose formatting is taken: previous, next, none, or an index from 0.", "anyOf": [ { "enum": [ "previous", "next", "none" ] }, { "type": "integer", "minimum": 0 } ] }"""),
            new(
                "textStyleLevel",
                typeof(TextStyleLevelJson),
                """{ "description": "A level, or default for the defaults of all levels. Level 1 is that of paragraphs with level 0.", "anyOf": [ { "type": "integer", "minimum": 1, "maximum": 9 }, { "const": "default" } ] }"""),
            new("textWarp", typeof(TextWarpJson), TextWarp()),
        ];

        const string Points = """{ "minimum": 0, "maximum": 1584 }""";
        SchemaConstraint[] constraints =
        [
            Example(typeof(SetTextOperation), """{ "op": "setText", "target": "slide:256/shape:2", "text": "Revenue grew 12%\nCosts fell 3%" }"""),
            new(typeof(SetTextOperation), "text", """{ "description": "Plain text: \\n starts a paragraph, \\u000b breaks a line. Give exactly one of text, paragraphs and markdown." }"""),
            new(typeof(SetTextOperation), "paragraphs", """{ "minItems": 1, "maxItems": 10000 }"""),
            new(typeof(SetTextOperation), "markdown", """{ "description": "Paragraphs, lists, bold, italic, strikethrough, code spans and links." }"""),
            new(typeof(SetTextOperation), "keepFormatting", """{ "description": "Whether paragraphs keep the formatting of the old ones at their place; true by default." }"""),
            Example(typeof(InsertTextOperation), """{ "op": "insertText", "target": "slide:256/shape:2/text/para:0@7..7", "text": " (audited)", "format": { "italic": true } }"""),
            new(typeof(InsertTextOperation), "text", """{ "minLength": 1, "description": "\\n starts a paragraph, \\u000b breaks a line." }"""),
            Example(typeof(DeleteTextOperation), """{ "op": "deleteText", "target": "slide:256/shape:2/text/para:0@7..17", "expectText": " (audited)" }"""),
            Example(typeof(InsertParagraphOperation), """{ "op": "insertParagraph", "target": "slide:256/shape:2/text", "index": 1, "text": "Costs fell 3%", "level": 1 }"""),
            new(typeof(InsertParagraphOperation), "index", """{ "minimum": 0, "description": "The place among the paragraphs; the end by default." }"""),
            new(typeof(InsertParagraphOperation), "level", """{ "minimum": 0, "maximum": 8 }"""),
            Example(typeof(DeleteParagraphOperation), """{ "op": "deleteParagraph", "targets": [ "slide:256/shape:2/text/para:1", "slide:256/shape:2/text/para:2" ] }"""),
            Targets(typeof(DeleteParagraphOperation), "Refs of paragraphs, with the indexes before the operation."),
            Example(typeof(MoveParagraphOperation), """{ "op": "moveParagraph", "target": "slide:256/shape:2/text/para:2", "toIndex": 0 }"""),
            new(typeof(MoveParagraphOperation), "toIndex", """{ "minimum": 0, "description": "The index of the paragraph after the move." }"""),
            Example(typeof(SplitParagraphOperation), """{ "op": "splitParagraph", "target": "slide:256/shape:2/text/para:0@16..16" }"""),
            Example(typeof(MergeParagraphsOperation), """{ "op": "mergeParagraphs", "target": "slide:256/shape:2/text/para:0" }"""),
            Example(typeof(InsertFieldOperation), """{ "op": "insertField", "target": "slide:256/shape:5/text/para:0@5..5", "type": "slideNumber" }"""),
            new(typeof(InsertFieldOperation), "type", """{ "description": "slideNumber, dateTime, header, footer, or an ECMA-376 token such as datetime4." }"""),
            new(typeof(InsertFieldOperation), "format", """{ "minimum": 1, "maximum": 13, "description": "The format of the type dateTime." }"""),
            Example(typeof(SetParagraphFormatOperation), """{ "op": "setParagraphFormat", "target": "slide:256/shape:2/text", "format": { "alignment": "center", "lineSpacing": { "percent": 90 }, "spaceAfter": { "points": 6 } } }"""),
            Targets(typeof(SetParagraphFormatOperation), "Refs of paragraphs, texts, shapes or cells."),
            Example(typeof(SetBulletsOperation), """{ "op": "setBullets", "target": "slide:256/shape:2/text", "bullet": { "kind": "number", "scheme": "arabicPeriod", "color": "accent1" } }"""),
            Targets(typeof(SetBulletsOperation), "Refs of paragraphs, texts, shapes or cells."),
            Example(typeof(SetTextBodyFormatOperation), """{ "op": "setTextBodyFormat", "target": "slide:256/shape:2", "insets": { "left": "0.2in", "right": "0.2in" }, "anchor": "center", "columns": 2, "columnSpacing": "0.3in" }"""),
            new(typeof(SetTextBodyFormatOperation), "columns", """{ "minimum": 1, "maximum": 16 }"""),
            new(typeof(SetTextBodyFormatOperation), "rotation", """{ "minimum": -3600, "maximum": 3600, "description": "Clockwise degrees." }"""),
            Example(typeof(SetAutofitOperation), """{ "op": "setAutofit", "target": "slide:256/shape:2", "mode": "normal" }"""),
            new(typeof(SetAutofitOperation), "fontScale", """{ "minimum": 1, "maximum": 100, "description": "Percent, with the mode normal." }"""),
            new(typeof(SetAutofitOperation), "lineSpacingReduction", """{ "minimum": 0, "maximum": 100, "description": "Percent, with the mode normal." }"""),
            new(typeof(SetAutofitOperation), "recompute", """{ "description": "Whether the scale is computed from the layout, which replaces the given values; true by default." }"""),
            Example(typeof(SetLanguageOperation), """{ "op": "setLanguage", "target": "slide:256", "language": "de-DE" }"""),
            Targets(typeof(SetLanguageOperation), "Refs of ranges, paragraphs, texts, shapes or slides, or deck."),
            Example(typeof(SetTextStyleOperation), """{ "op": "setTextStyle", "target": "master:2147483648", "style": "body", "level": 1, "paragraph": { "spaceBefore": { "points": 6 } }, "run": { "size": 24, "color": "tx2" } }"""),
            new(typeof(SetTextStyleOperation), "style", """{ "enum": [ "title", "body", "other", "notes", "default", null ], "description": "title, body or other of a master; notes of notesMaster; default of deck; left out for a shape." }"""),
            Example(typeof(FormatTextOperation), """{ "op": "formatText", "target": "slide:256/shape:2/text/para:0@0..7", "format": { "bold": true, "color": "accent1" } }"""),
            Targets(typeof(FormatTextOperation), "Refs of texts, paragraphs, runs or ranges."),
            new(typeof(FormatTextOperation), "normalize", """{ "description": "Whether runs of equal formatting are joined afterwards; true by default." }"""),
            Example(typeof(ReplaceTextOperation), """{ "op": "replaceText", "find": "FY24", "replace": "FY25", "wholeWords": true }"""),
            Targets(typeof(ReplaceTextOperation), "Scope refs; the whole deck when both are left out."),
            new(typeof(ReplaceTextOperation), "find", """{ "minLength": 1, "maxLength": 10000 }"""),
            new(typeof(ReplaceTextOperation), "replace", """{ "maxLength": 100000, "description": "\\n starts a paragraph, \\u000b breaks a line; with regex, $1, ${name}, $0 and $$." }"""),
            new(typeof(ReplaceTextOperation), "scopes", """{ "description": "slides (the default), notes, layouts, masters, notesMaster, handoutMaster." }"""),
            new(typeof(ReplaceTextOperation), "maxReplacements", """{ "minimum": 1, "maximum": 100000, "description": "10000 by default." }"""),
            Example(typeof(HighlightTextOperation), """{ "op": "highlightText", "find": "risk", "color": "#FFFF00" }"""),
            Targets(typeof(HighlightTextOperation), "Scope refs; the whole deck when both are left out."),
            new(typeof(HighlightTextOperation), "find", """{ "minLength": 1, "maxLength": 10000 }"""),
            new(typeof(HighlightTextOperation), "color", """{ "description": "Null or left out removes the highlight." }"""),
            Example(typeof(NormalizeRunsOperation), """{ "op": "normalizeRuns", "target": "slide:256" }"""),
            Targets(typeof(NormalizeRunsOperation), "Scope refs; the slides and notes when both are left out."),
            Example(typeof(MaterializeFormattingOperation), """{ "op": "materializeFormatting", "target": "slide:256/shape:2" }"""),
            Targets(typeof(MaterializeFormattingOperation), "Scope refs."),
            Example(typeof(RemoveRedundantFormattingOperation), """{ "op": "removeRedundantFormatting", "target": "slide:256" }"""),
            Targets(typeof(RemoveRedundantFormattingOperation), "Scope refs; the slides and notes when both are left out."),
            new(typeof(RunFormatJson), "size", """{ "minimum": 1, "maximum": 4000, "description": "Points." }"""),
            new(typeof(RunFormatJson), "spacing", """{ "minimum": -4000, "maximum": 4000, "description": "Points between characters." }"""),
            new(typeof(RunFormatJson), "kerning", """{ "minimum": 0, "maximum": 4000, "description": "The smallest kerned font size in points; 0 is off." }"""),
            new(typeof(RunFormatJson), "baseline", """{ "minimum": -100, "maximum": 100, "description": "Percent of the font size; positive is superscript." }"""),
            new(typeof(RunFormatJson), "clear", """{ "description": "Names of members whose declared value is removed, and outline, effects or link." }"""),
            new(typeof(ParagraphFormatJson), "level", """{ "minimum": 0, "maximum": 8 }"""),
            new(typeof(ParagraphFormatJson), "tabStops", """{ "description": "At most 32 tab stops; they replace the declared ones." }"""),
            new(typeof(ParagraphFormatJson), "clear", """{ "description": "Names of members whose declared value is removed, and bullet, bulletColor, bulletSize or bulletFont." }"""),
            new(typeof(TextSpacingJson), null, """{ "description": "Exactly one of percent (of the line height) and points." }"""),
            new(typeof(TextSpacingJson), "percent", """{ "minimum": 0, "maximum": 13200 }"""),
            new(typeof(TextSpacingJson), "points", Points),
        ];

        return SchemaConstraints.Create([.. core.Definitions, .. definitions], [.. core.Constraints, .. constraints]);
    }

    private static SchemaConstraint Example(Type type, string example)
    {
        return new SchemaConstraint(type, null, "{ \"examples\": [ " + example + " ] }");
    }

    private static SchemaConstraint Targets(Type type, string description)
    {
        return new SchemaConstraint(type, "targets", "{ \"minItems\": 1, \"maxItems\": 1000, \"description\": \"" + description + "\" }");
    }

    private static string TextWarp()
    {
        return "{ \"description\": \"A WordArt warp; null removes it.\", \"type\": [ \"object\", \"null\" ], \"additionalProperties\": false, \"required\": [ \"preset\" ], \"properties\": { "
            + "\"preset\": { \"enum\": [ \"noShape\", \"plain\", \"stop\", \"triangle\", \"triangleInverted\", \"chevron\", \"chevronInverted\", \"ringInside\", \"ringOutside\", \"archUp\", \"archDown\", \"circle\", \"button\", \"archUpPour\", \"archDownPour\", \"circlePour\", \"buttonPour\", \"curveUp\", \"curveDown\", \"canUp\", \"canDown\", \"wave1\", \"wave2\", \"doubleWave1\", \"wave4\", \"inflate\", \"deflate\", \"inflateBottom\", \"deflateBottom\", \"inflateTop\", \"deflateTop\", \"deflateInflate\", \"deflateInflateDeflate\", \"fadeRight\", \"fadeLeft\", \"fadeUp\", \"fadeDown\", \"slantUp\", \"slantDown\", \"cascadeUp\", \"cascadeDown\" ] }, "
            + "\"adjustments\": { \"type\": \"object\", \"description\": \"Adjust values by name: adj, or adj1 and adj2.\", \"additionalProperties\": { \"type\": \"integer\" } } } }";
    }
}
