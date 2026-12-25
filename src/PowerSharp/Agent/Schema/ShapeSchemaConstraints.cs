// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.AgentInterface.Operations.Shapes;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>
/// The bounds, descriptions and examples that the schemas of the shape operations have beyond what their types say, and the shared
/// definitions of the apply result. The schema export adds them to <see cref="SchemaConstraints.Core"/>.
/// </summary>
internal static class ShapeSchemaConstraints
{
    internal static SchemaConstraints AddTo(SchemaConstraints core)
    {
        SharedSchemaDefinition[] definitions =
        [
            new(
                "bulletColor",
                typeof(PowerSharp.AgentInterface.Operations.Text.BulletColorJson),
                """{ "description": "A color, or followText for the color of the text.", "anyOf": [ { "const": "followText" }, { "$ref": "#/$defs/colorValue" } ] }"""),
            new(
                "bulletSize",
                typeof(PowerSharp.AgentInterface.Operations.Text.BulletSizeJson),
                """
                {
                  "description": "followText, or one of percent (of the text size) and points.",
                  "anyOf": [
                    { "const": "followText" },
                    { "type": "object", "additionalProperties": false, "required": [ "percent" ], "properties": { "percent": { "type": "number", "minimum": 25, "maximum": 400 } } },
                    { "type": "object", "additionalProperties": false, "required": [ "points" ], "properties": { "points": { "type": "number", "minimum": 1, "maximum": 4000 } } }
                  ]
                }
                """),
            new(
                "bullet",
                typeof(PowerSharp.AgentInterface.Operations.Text.BulletJson),
                """
                {
                  "type": "object",
                  "description": "char goes with the kind character, scheme and startAt with number, image with picture; font, color and size with every kind but none.",
                  "additionalProperties": false,
                  "required": [ "kind" ],
                  "properties": {
                    "kind": { "enum": [ "none", "character", "number", "picture" ] },
                    "char": { "type": "string", "minLength": 1, "maxLength": 8 },
                    "scheme": { "type": "string", "description": "An ST_TextAutonumberScheme token; arabicPeriod by default." },
                    "startAt": { "type": "integer", "minimum": 1, "maximum": 32767 },
                    "font": { "type": "string", "description": "A typeface, or followText." },
                    "color": { "$ref": "#/$defs/bulletColor" },
                    "size": { "$ref": "#/$defs/bulletSize" },
                    "image": {
                      "type": "object",
                      "description": "Exactly one of image (the ref of an image of the deck), dataUri, path and svg.",
                      "additionalProperties": false,
                      "properties": {
                        "image": { "type": [ "string", "null" ] },
                        "dataUri": { "type": [ "string", "null" ] },
                        "path": { "type": [ "string", "null" ] },
                        "svg": { "type": [ "string", "null" ] }
                      }
                    }
                  }
                }
                """),
            new(
                "textRun",
                typeof(PowerSharp.AgentInterface.Operations.Text.TextRunJson),
                """
                {
                  "type": "object",
                  "additionalProperties": false,
                  "required": [ "text" ],
                  "properties": {
                    "text": { "type": "string" },
                    "bold": { "type": "boolean" },
                    "italic": { "type": "boolean" },
                    "underline": { "type": "boolean" },
                    "strike": { "type": "boolean" },
                    "size": { "type": "number", "minimum": 1, "maximum": 4000 },
                    "color": { "$ref": "#/$defs/colorValue" },
                    "font": { "type": "string" },
                    "link": {
                      "type": "object",
                      "description": "Exactly one of url, slide and action.",
                      "additionalProperties": false,
                      "properties": {
                        "url": { "type": "string" },
                        "slide": { "type": "string" },
                        "action": { "enum": [ "nextSlide", "previousSlide", "firstSlide", "lastSlide", "lastViewed", "endShow" ] },
                        "tooltip": { "type": "string" }
                      }
                    }
                  }
                }
                """),
            new(
                "textParagraph",
                typeof(PowerSharp.AgentInterface.Operations.Text.TextParagraphJson),
                """
                {
                  "type": "object",
                  "description": "Exactly one of text and runs.",
                  "additionalProperties": false,
                  "properties": {
                    "text": { "type": "string" },
                    "runs": { "type": "array", "items": { "$ref": "#/$defs/textRun" } },
                    "level": { "type": "integer", "minimum": 0, "maximum": 8 },
                    "bullet": { "$ref": "#/$defs/bullet" },
                    "alignment": { "enum": [ "left", "center", "right", "justify", "justifyLow", "distributed", "thaiDistributed" ] }
                  }
                }
                """),
            new(
                "textContent",
                typeof(PowerSharp.AgentInterface.Operations.Text.TextContentJson),
                """
                {
                  "description": "A string (\\n starts a paragraph, \\u000b breaks a line) or a list of 1 to 10000 paragraphs.",
                  "anyOf": [
                    { "type": "string" },
                    { "type": "array", "minItems": 1, "maxItems": 10000, "items": { "$ref": "#/$defs/textParagraph" } }
                  ]
                }
                """),
            new(
                "elementRefList",
                typeof(IReadOnlyList<ElementRef>),
                """{ "type": "array", "items": { "$ref": "#/$defs/elementRef" } }"""),
            new(
                "lintValues",
                typeof(Lint.LintValueMap),
                """
                {
                  "type": "object",
                  "description": "Measured values of a lint finding or thresholds of its rule, by name.",
                  "additionalProperties": { "type": [ "number", "string" ] }
                }
                """),
            new(
                "suggestedOperation",
                typeof(DeckOperation),
                """
                {
                  "type": "object",
                  "description": "An operation that can be sent in the next batch; the document deck-operation describes each op.",
                  "required": [ "op" ],
                  "properties": { "op": { "type": "string" } }
                }
                """),
        ];

        SchemaConstraint[] constraints =
        [
            Example(typeof(AddShapeOperation), """{ "op": "addShape", "parent": "slide:256", "kind": "autoShape", "preset": "roundRect", "bounds": { "x": "1in", "y": "1in", "width": "3in", "height": "1in" }, "text": "Revenue" }"""),
            new(typeof(AddShapeOperation), "preset", """{ "description": "An ST_ShapeType token; rect by default. For connectors: straightConnector1, bentConnector2 to 5 or curvedConnector2 to 5." }"""),
            new(typeof(AddShapeOperation), "rotation", """{ "minimum": -3600, "maximum": 3600, "description": "Clockwise degrees." }"""),
            new(typeof(AddShapeOperation), "zIndex", """{ "minimum": 0, "description": "The position among the shapes of the parent; 0 is the back and the default is the front." }"""),
            new(typeof(ConnectorTargetJson), "site", """{ "type": [ "integer", "string", "null" ], "pattern": "^auto$", "minimum": 0, "description": "A connection site index, or auto." }"""),
            Example(typeof(DuplicateShapeOperation), """{ "op": "duplicateShape", "target": "slide:256/shape:2", "offset": { "dx": "1in", "dy": 0 } }"""),
            new(typeof(DuplicateShapeOperation), "zIndex", """{ "minimum": 0, "description": "The position among the shapes of the parent; 0 is the back and the default is the front." }"""),
            Example(typeof(SetZOrderOperation), """{ "op": "setZOrder", "targets": [ "slide:256/shape:2" ], "action": "bringToFront" }"""),
            Targets(typeof(SetZOrderOperation)),
            new(typeof(SetZOrderOperation), "index", """{ "minimum": 0, "description": "For moveTo: the position of the backmost target; 0 is the back." }"""),
            Example(typeof(SetRotationOperation), """{ "op": "setRotation", "target": "slide:256/shape:2", "degrees": 45 }"""),
            new(typeof(SetRotationOperation), "degrees", """{ "minimum": -3600, "maximum": 3600, "description": "Clockwise degrees; the result is normalized to 0 up to 360." }"""),
            Example(typeof(SetFlipOperation), """{ "op": "setFlip", "target": "slide:256/shape:2", "horizontal": true, "toggle": true }"""),
            Example(typeof(AlignShapesOperation), """{ "op": "alignShapes", "targets": [ "slide:256/shape:2", "slide:256/shape:3" ], "alignment": "left" }"""),
            Targets(typeof(AlignShapesOperation)),
            Example(typeof(DistributeShapesOperation), """{ "op": "distributeShapes", "targets": [ "slide:256/shape:2", "slide:256/shape:3", "slide:256/shape:4" ], "direction": "horizontal", "relativeTo": "slide" }"""),
            Targets(typeof(DistributeShapesOperation)),
            new(typeof(DistributeShapesOperation), "relativeTo", """{ "enum": [ "selection", "slide" ], "description": "What the shapes are distributed against." }"""),
            Example(typeof(GroupOperation), """{ "op": "group", "targets": [ "slide:256/shape:2", "slide:256/shape:3" ], "name": "Legend" }"""),
            new(typeof(GroupOperation), "targets", """{ "minItems": 2, "description": "Refs of shapes that have the same parent." }"""),
            Example(typeof(UngroupOperation), """{ "op": "ungroup", "target": "slide:256/shape:4" }"""),
            Example(typeof(DeleteElementOperation), """{ "op": "deleteElement", "targets": [ "slide:256/shape:2" ] }"""),
            new(typeof(DeleteElementOperation), "targets", """{ "minItems": 1, "description": "Refs of shapes." }"""),
            Example(typeof(SetBoundsOperation), """{ "op": "setBounds", "target": "slide:256/shape:2", "x": "1in", "width": "50%", "keepAspect": true }"""),
            Example(typeof(SetGeometryOperation), """{ "op": "setGeometry", "target": "slide:256/shape:2", "preset": "roundRect", "adjustments": { "adj": 25000 } }"""),
            Example(typeof(SetCustomGeometryOperation), """{ "op": "setCustomGeometry", "target": "slide:256/shape:2", "paths": [ { "width": 100, "height": 100, "commands": [ [ "M", 0, 0 ], [ "L", 100, 0 ], [ "L", 50, 100 ], [ "Z" ] ] } ] }"""),
            new(typeof(SetCustomGeometryOperation), "viewBox", """{ "minItems": 4, "maxItems": 4, "description": "minX, minY, width and height of svgPath." }"""),
            new(typeof(CustomPathJson), "commands", """{ "minItems": 1, "description": "Arrays: [M, x, y], [L, x, y], [A, wR, hR, startDeg, swingDeg], [Q, x1, y1, x, y], [C, x1, y1, x2, y2, x, y] or [Z]." }"""),
            new(typeof(CustomPathJson), "fill", """{ "enum": [ "norm", "none", "lighten", "lightenLess", "darken", "darkenLess", null ] }"""),
            Example(typeof(ConnectShapesOperation), """{ "op": "connectShapes", "start": { "shape": "slide:256/shape:2", "site": "auto" }, "end": { "shape": "slide:256/shape:3", "site": 1 }, "routing": "elbow" }"""),
            new(typeof(ConnectorEndJson), "site", """{ "type": [ "integer", "string", "null" ], "pattern": "^auto$", "minimum": 0, "description": "A connection site index, or auto." }"""),
            Example(typeof(RerouteConnectorOperation), """{ "op": "rerouteConnector", "targets": [ "slide:256/shape:4" ] }"""),
            new(typeof(RerouteConnectorOperation), "targets", """{ "minItems": 1, "description": "Refs of connectors." }"""),
            Example(typeof(SetAltTextOperation), """{ "op": "setAltText", "target": "slide:256/shape:2", "altText": "Line chart: revenue grew from 2 to 5 million euros in 2026." }"""),
            new(typeof(SetAltTextOperation), "altText", """{ "maxLength": 4000, "description": "What the shape shows, for people who cannot see it; null removes the text." }"""),
            new(typeof(SetAltTextOperation), "title", """{ "maxLength": 255, "description": "A title of the text; an empty one removes it." }"""),
            Example(typeof(SetDecorativeOperation), """{ "op": "setDecorative", "target": "slide:256/shape:2", "decorative": true }"""),
            new(typeof(SetDecorativeOperation), "clearAltText", """{ "description": "Whether decorative true removes the alternative text; true by default." }"""),
            Example(typeof(SetShapeNameOperation), """{ "op": "setShapeName", "target": "slide:256/shape:2", "name": "Revenue chart" }"""),
            new(typeof(SetShapeNameOperation), "name", """{ "minLength": 1, "maxLength": 255 }"""),
            Example(typeof(SetHiddenOperation), """{ "op": "setHidden", "targets": [ "slide:256/shape:2" ], "hidden": true }"""),
            new(typeof(SetHiddenOperation), "targets", """{ "minItems": 1, "description": "Refs of shapes." }"""),
            Example(typeof(SetLocksOperation), """{ "op": "setLocks", "target": "slide:256/shape:2", "locks": { "move": true, "resize": true } }"""),
            new(typeof(SetLocksOperation), "locks", """{ "minProperties": 1, "description": "grouping, ungrouping, select, rotate, aspectRatio, move, resize, editPoints, adjustHandles, changeArrowheads, changeShapeType, editText, drilldown or crop: true locks, false unlocks." }"""),
            Example(typeof(SetHyperlinkOperation), """{ "op": "setHyperlink", "target": "slide:256/shape:2", "event": "click", "link": { "url": "https://example.com" } }"""),
        ];

        return SchemaConstraints.Create([.. core.Definitions, .. definitions], [.. core.Constraints, .. constraints]);
    }

    private static SchemaConstraint Example(Type type, string example)
    {
        return new SchemaConstraint(type, null, "{ \"examples\": [ " + example + " ] }");
    }

    private static SchemaConstraint Targets(Type type)
    {
        return new SchemaConstraint(type, "targets", """{ "minItems": 1, "description": "Refs of shapes that have the same parent." }""");
    }
}
