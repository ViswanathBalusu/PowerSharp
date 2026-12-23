// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.AgentInterface.Operations.Formatting;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>
/// The schemas of the formatting values (spec 10 section 12.3) and the examples of the formatting operations. The schemas say which forms and members exist and leave ranges and names to the validators, so that
/// those report the codes of spec 10 section 12.5.
/// </summary>
internal static class FormattingSchemaConstraints
{
    internal static SchemaConstraints AddTo(SchemaConstraints core)
    {
        SharedSchemaDefinition[] definitions =
        [
            new("fillSpec", typeof(FillSpecJson), Fill),
            new("lineSpec", typeof(LineSpecJson), Line),
            new("effectsSpec", typeof(EffectsSpecJson), Effects),
            new("threeDSpec", typeof(ThreeDSpecJson), ThreeD),
        ];

        SchemaConstraint[] constraints =
        [
            Example(typeof(SetFillOperation), """{ "op": "setFill", "targets": [ "slide:256/shape:2" ], "fill": { "type": "gradient", "angle": 90, "stops": [ { "position": 0, "color": "accent1" }, { "position": 1, "color": "#FFFFFF" } ] } }"""),
            Targets(typeof(SetFillOperation), "Refs of auto shapes, connectors, pictures or groups."),
            Example(typeof(SetLineOperation), """{ "op": "setLine", "targets": [ "slide:256/shape:2" ], "line": { "width": "2pt", "color": "accent2", "dash": "dash" } }"""),
            Targets(typeof(SetLineOperation), "Refs of auto shapes, connectors or pictures."),
            Example(typeof(SetEffectsOperation), """{ "op": "setEffects", "targets": [ "slide:256/shape:2" ], "effects": { "outerShadow": "mediumShadow", "glow": null } }"""),
            Targets(typeof(SetEffectsOperation), "Refs of auto shapes, connectors, pictures or groups."),
            new(typeof(SetEffectsOperation), "merge", """{ "description": "Whether effects that are not named keep their declared values; true by default." }"""),
            Example(typeof(Set3DOperation), """{ "op": "set3D", "targets": [ "slide:256/shape:2" ], "scene": { "camera": { "preset": "perspectiveFront" } }, "shape": { "bevelTop": { "preset": "circle", "width": "6pt", "height": "6pt" } } }"""),
            Targets(typeof(Set3DOperation), "Refs of auto shapes, connectors, pictures or groups; a group takes only scene."),
            Example(typeof(SetBackgroundOperation), """{ "op": "setBackground", "target": "slide:256", "fill": "bg2" }"""),
            new(typeof(SetBackgroundOperation), "target", """{ "description": "A slide, layout, master, notes slide, notes master or handout master." }"""),
            Example(typeof(CopyFormatOperation), """{ "op": "copyFormat", "source": "slide:256/shape:2", "targets": [ "slide:256/shape:3" ], "parts": [ "fill", "line" ] }"""),
            Targets(typeof(CopyFormatOperation), "Refs of the shapes that receive the formatting."),
            new(typeof(CopyFormatOperation), "includeParagraph", """{ "description": "With a text source, also copy the paragraph properties." }"""),
            new(typeof(CopyFormatOperation), "overrideLocks", """{ "description": "With a text source, format locked text too." }"""),
            new(typeof(CopyFormatOperation), "parts", """{ "description": "Any of fill, line, effects, threeD and style; all that apply by default." }"""),
        ];

        return SchemaConstraints.Create([.. core.Definitions, .. definitions], [.. core.Constraints, .. constraints]);
    }

    private const string Fill = """
        {
          "description": "none, inherit (remove the declared fill), group (the fill of the group), background (the slide background), a color for a solid fill, or an object with type solid, gradient, pattern or picture.",
          "anyOf": [
            { "type": "string", "description": "none, inherit, group, background, or a color: #RRGGBB, a theme slot such as accent1, a preset name." },
            { "type": "object", "description": "A color object, or a fill object.", "properties": {
              "type": { "type": "string", "description": "solid, gradient, pattern or picture." },
              "color": { "description": "solid: the color." },
              "kind": { "type": "string", "description": "gradient: linear (default), radial, rectangle or path." },
              "angle": { "type": "number", "description": "gradient linear: degrees clockwise; 90 runs from top to bottom." },
              "scaled": { "type": "boolean" },
              "stops": { "type": "array", "description": "gradient: 2 to 1024 stops { position 0 to 1, color }.", "items": { "type": "object" } },
              "focus": { "description": "gradient: center, topLeft, topRight, bottomLeft, bottomRight or { l, t, r, b }. picture: { x, y } from 0 to 1." },
              "tileRect": { "type": "object" },
              "flip": { "type": "string", "description": "none, x, y or xy." },
              "preset": { "type": "string", "description": "pattern: a preset such as pct20, cross or dkDnDiag." },
              "foreground": { "description": "pattern: a color." },
              "background": { "description": "pattern: a color." },
              "image": { "type": "string", "description": "picture: an image: ref, a data URI or a path." },
              "mode": { "type": "string", "description": "picture: stretch (default), tile, cover or contain." },
              "crop": { "type": "object", "description": "picture: { l, t, r, b } as fractions." },
              "tile": { "type": "object", "description": "picture: { offsetX, offsetY, scaleX, scaleY, flip, alignment }." },
              "transparency": { "type": "number", "description": "picture: 0 to 1." },
              "rotateWithShape": { "type": "boolean" }
            } }
          ]
        }
        """;

    private const string Line = """
        {
          "description": "none, inherit (remove the declared line), or an object with the members to change; the others keep their declared values.",
          "anyOf": [
            { "type": "string" },
            { "type": "object", "properties": {
              "width": { "description": "A length from 0 to 1584 pt, such as 2pt." },
              "color": { "description": "The color of a solid line." },
              "fill": { "description": "A solid, gradient or pattern fill, instead of color." },
              "dash": { "description": "solid, dot, dash, lgDash, dashDot, lgDashDot, lgDashDotDot, sysDash, sysDot, sysDashDot, sysDashDotDot, or [dash, space, ...] in multiples of the width." },
              "cap": { "type": "string", "description": "flat, round or square." },
              "join": { "type": "string", "description": "round, bevel or miter." },
              "miterLimit": { "type": "number", "description": "At least 1." },
              "compound": { "type": "string", "description": "single, double, thickThin, thinThick or triple." },
              "alignment": { "type": "string", "description": "center or inset." },
              "head": { "type": "object", "description": "{ type: none, triangle, stealth, diamond, oval or arrow; width and length: small, medium or large }." },
              "tail": { "type": "object", "description": "As head, at the end of the line." },
              "sketch": { "type": "string", "description": "none, curved, freehand or scribble." }
            } }
          ]
        }
        """;

    private const string Effects = """
        {
          "description": "none, inherit (remove the declared effects), a quick preset (subtleShadow, mediumShadow, strongShadow, tightReflection, halfReflection, fullReflection, accent1SmallGlow to accent6LargeGlow), or an object. Each member is an object of parameters, a preset name, or null to remove the effect. Lengths as 4pt, angles in degrees, ratios from 0 to 1.",
          "anyOf": [
            { "type": "string" },
            { "type": "object", "properties": {
              "outerShadow": { "description": "{ color, blur, distance, direction, scaleX, scaleY, skewX, skewY, alignment, rotateWithShape }" },
              "innerShadow": { "description": "{ color, blur, distance, direction }" },
              "presetShadow": { "description": "{ preset: shdw1 to shdw20, color, distance, direction }" },
              "glow": { "description": "{ color, radius }" },
              "softEdge": { "description": "{ radius }" },
              "reflection": { "description": "{ blur, startOpacity, startPosition, endOpacity, endPosition, distance, direction, fadeDirection, scaleX, scaleY, skewX, skewY, alignment, rotateWithShape }" },
              "blur": { "description": "{ radius, grow }" },
              "fillOverlay": { "description": "{ fill, blend: over, mult, screen, darken or lighten }" }
            } }
          ]
        }
        """;

    private const string ThreeD = """
        {
          "description": "null removes the declared value; an object changes the members it names.",
          "type": [ "object", "null" ],
          "properties": {
            "camera": { "type": "object", "description": "scene: { preset such as orthographicFront or perspectiveFront, fieldOfView, zoom (1 is 100%), rotation { lat, lon, rev } }." },
            "lightRig": { "type": "object", "description": "scene: { rig such as threePt or balanced, direction tl, t, tr, l, r, bl, b or br, rotation }." },
            "z": { "description": "shape: a length." },
            "extrusionHeight": { "description": "shape: a length." },
            "extrusionColor": { "description": "shape: a color." },
            "contourWidth": { "description": "shape: a length." },
            "contourColor": { "description": "shape: a color." },
            "material": { "type": "string", "description": "shape: such as matte, plastic, metal or softEdge." },
            "bevelTop": { "description": "shape: { preset such as circle, slope or angle, width, height } or null." },
            "bevelBottom": { "description": "shape: as bevelTop." }
          }
        }
        """;

    private static SchemaConstraint Example(Type type, string example)
    {
        return new SchemaConstraint(type, null, "{ \"examples\": [ " + example + " ] }");
    }

    private static SchemaConstraint Targets(Type type, string description)
    {
        return new SchemaConstraint(type, "targets", "{ \"minItems\": 1, \"maxItems\": 1000, \"description\": \"" + description + "\" }");
    }
}