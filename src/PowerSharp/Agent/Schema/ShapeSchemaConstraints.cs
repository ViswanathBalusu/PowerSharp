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