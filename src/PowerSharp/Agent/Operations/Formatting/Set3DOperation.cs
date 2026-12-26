// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Operations.Formatting;

/// <summary>A 3D scene or shape 3D of an operation: an object with the members to change, or <see langword="null"/> to remove the declared one.</summary>
/// <param name="Value">The JSON value.</param>
[JsonConverter(typeof(ThreeDSpecJsonConverter))]
public sealed record ThreeDSpecJson(JsonElement Value);

internal sealed class ThreeDSpecJsonConverter : JsonConverter<ThreeDSpecJson>
{
    public override bool HandleNull => true;

    public override ThreeDSpecJson Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return new ThreeDSpecJson(JsonElement.ParseValue(ref reader));
    }

    public override void Write(Utf8JsonWriter writer, ThreeDSpecJson value, JsonSerializerOptions options)
    {
        if (value is null)
        {
            writer.WriteNullValue();
        }
        else
        {
            value.Value.WriteTo(writer);
        }
    }
}

/// <summary>Sets or removes the 3D scene and the shape 3D of shapes (spec 10 section 12.4, FR-FMT-413).</summary>
public sealed record Set3DOperation() : DeckOperation("set3D")
{
    /// <summary>Gets the refs of the shapes.</summary>
    public required IReadOnlyList<string> Targets { get; init; }

    /// <summary>Gets the name of a quick 3D preset (<see cref="QuickThreeDPresets"/>), which sets the scene and the shape 3D that it has before <see cref="Scene"/> and <see cref="Shape"/> change them.</summary>
    public string? Preset { get; init; }

    /// <summary>Gets the change of the camera and the light rig; <c>null</c> removes the scene, and a member left out keeps it.</summary>
    public ThreeDSpecJson? Scene { get; init; }

    /// <summary>Gets the change of the bevels, extrusion, contour and material; <c>null</c> removes them, and a member left out keeps them.</summary>
    public ThreeDSpecJson? Shape { get; init; }
}

internal static class Set3DOperations
{
    private const long Far = 27_273_042_316_900;

    private static readonly ConditionalWeakTable<Set3DOperation, Request> s_parsed = [];

    private static readonly FrozenDictionary<string, PresetCamera> s_cameras = Tokens<PresetCamera>(static value => PresetCameraTokens.GetToken(value));
    private static readonly FrozenDictionary<string, LightRigType> s_rigs = Tokens<LightRigType>(static value => LightRigTypeTokens.GetToken(value));
    private static readonly FrozenDictionary<string, LightRigDirection> s_directions = Tokens<LightRigDirection>(static value => LightRigDirectionTokens.GetToken(value));
    private static readonly FrozenDictionary<string, PresetMaterial> s_materials = Tokens<PresetMaterial>(static value => PresetMaterialTokens.GetToken(value));
    private static readonly FrozenDictionary<string, BevelPreset> s_bevels = Tokens<BevelPreset>(static value => BevelPresetTokens.GetToken(value));

    private sealed record Request(Func<Scene3D?, Scene3D?>? Scene, Func<Shape3D?, Shape3D?>? Shape);

    public static void Validate(Set3DOperation operation, ValidationContext context)
    {
        var reader = new SpecReader(context);
        int errors = context.Errors.Count;
        if (operation.Scene is null && operation.Shape is null && operation.Preset is null)
        {
            context.Report(PsaCodes.SchemaViolation, "", "set3D changes nothing without scene, shape or preset.", null, ["scene", "shape", "preset"], null, "Give scene, shape or both, or a preset; null removes a scene or a shape.");
        }

        Scene3D? presetScene = null;
        Shape3D? presetShape = null;
        if (operation.Preset is { } name && !QuickThreeDPresets.TryGet(name, out presetScene, out presetShape))
        {
            reader.Error("PSA1010", "/preset", "The quick 3D preset is not known.", QuickThreeDPresets.Names, name, "Use a preset that expected lists, or give scene and shape.");
        }

        Func<Scene3D?, Scene3D?>? scene = operation.Scene is { } sceneSpec ? Scene(reader, sceneSpec.Value) : null;
        Func<Shape3D?, Shape3D?>? solid = operation.Shape is { } shapeSpec ? Solid(reader, shapeSpec.Value) : null;
        scene = After(presetScene, scene);
        solid = After(presetShape, solid);
        var targets = new List<(Shape Shape, string Pointer, string Ref)>();
        _ = FormattingOperationErrors.TryTargets(context, operation.Targets, targets);
        foreach ((Shape shape, string pointer, string target) in targets)
        {
            if (!FormattingOperationErrors.IsFormattable(shape))
            {
                FormattingOperationErrors.UnsupportedKind(context, pointer, target, shape, "3D", "3D goes with auto shapes, connectors, pictures and groups.");
            }
            else if (shape is GroupShape && presetShape is not null)
            {
                FormattingOperationErrors.UnsupportedKind(context, pointer, target, shape, "a preset with shape 3D", "A group has a scene only: use a preset that turns a shape, such as isometricLeft, or give the preset to the shapes inside it.");
            }
            else if (shape is GroupShape && operation.Shape is not null)
            {
                FormattingOperationErrors.UnsupportedKind(context, pointer, target, shape, "shape 3D", "A group has a scene only; give the shapes inside it.");
            }
        }

        if (context.Errors.Count == errors)
        {
            s_parsed.AddOrUpdate(operation, new Request(scene, solid));
        }
    }

    public static void Apply(Set3DOperation operation, ApplyContext context)
    {
        Request request = s_parsed.TryGetValue(operation, out Request? parsed) ? parsed : throw new InvalidOperationException("The 3D values were not parsed.");
        foreach (string target in operation.Targets)
        {
            Shape shape = context.ResolveTarget<Shape>(target);
            var reference = ElementRef.Of(shape);
            context.ReportChanging(reference);
            if (shape is GroupShape group)
            {
                if (request.Scene is { } groupScene)
                {
                    group.Format.Scene3D = groupScene(group.Format.Scene3D);
                }
            }
            else
            {
                ShapeFormat format = FormattingOperationErrors.FormatOf(shape)!;
                if (request.Scene is { } scene)
                {
                    format.Scene3D = scene(format.Scene3D);
                }

                if (request.Shape is { } solid)
                {
                    format.Shape3D = solid(format.Shape3D);
                }
            }

            context.ReportChanged(reference);
        }
    }

    // What a preset has takes the place of what is declared, and the members of the request then change it.
    private static Func<T?, T?>? After<T>(T? preset, Func<T?, T?>? change)
        where T : class
    {
        return preset is null ? change : change is null ? _ => preset : _ => change(preset);
    }

    private static FrozenDictionary<string, T> Tokens<T>(Func<T, string> token)
        where T : struct, Enum
    {
        return Enum.GetValues<T>().Where(static value => !string.Equals(value.ToString(), "Unknown", StringComparison.Ordinal))
            .ToFrozenDictionary(token, static value => value, StringComparer.Ordinal);
    }

    private static Rotation3D? Rotation(SpecReader reader, JsonElement owner, string pointer)
    {
        string at = pointer + "/rotation";
        return owner.TryGetProperty("rotation", out JsonElement value) && reader.Object(value, at, "lat", "lon", "rev")
            ? new Rotation3D(
                reader.Degrees(value, "lat", at) ?? Angle.Zero,
                reader.Degrees(value, "lon", at) ?? Angle.Zero,
                reader.Degrees(value, "rev", at) ?? Angle.Zero)
            : null;
    }

    private static Func<Scene3D?, Scene3D?>? Scene(SpecReader reader, JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Null)
        {
            return static _ => null;
        }

        if (!reader.Object(value, "/scene", "camera", "lightRig"))
        {
            return null;
        }

        PresetCamera? preset = null;
        Angle? field = null;
        Ratio? zoom = null;
        Rotation3D? turn = null;
        if (value.TryGetProperty("camera", out JsonElement camera) && reader.Object(camera, "/scene/camera", "preset", "fieldOfView", "zoom", "rotation"))
        {
            preset = reader.Token(camera, "preset", "/scene/camera", s_cameras, "PSA1010");
            field = reader.Number(camera, "fieldOfView", "/scene/camera", 0, 180, "PSA1007") is { } degrees ? Angle.FromDegrees(degrees) : null;
            zoom = reader.Fraction(camera, "zoom", "/scene/camera", 0.01, 100, "PSA1007");
            turn = Rotation(reader, camera, "/scene/camera");
        }

        LightRigType? rig = null;
        LightRigDirection? direction = null;
        Rotation3D? lightTurn = null;
        if (value.TryGetProperty("lightRig", out JsonElement light) && reader.Object(light, "/scene/lightRig", "rig", "direction", "rotation"))
        {
            rig = reader.Token(light, "rig", "/scene/lightRig", s_rigs, "PSA1010");
            direction = reader.Token(light, "direction", "/scene/lightRig", s_directions, "PSA1010");
            lightTurn = Rotation(reader, light, "/scene/lightRig");
        }

        return declared =>
        {
            Scene3D start = declared ?? new Scene3D(
                new Camera3D(PresetCamera.OrthographicFront, null, null, null), new LightRig3D(LightRigType.ThreePoint, LightRigDirection.Top, null), null);
            return new Scene3D(
                new Camera3D(
                    preset ?? start.Camera.Preset,
                    field ?? start.Camera.FieldOfView,
                    zoom ?? start.Camera.Zoom,
                    turn ?? start.Camera.Rotation,
                    preset is null ? start.Camera.RawPresetToken : null),
                new LightRig3D(
                    rig ?? start.LightRig.Rig,
                    direction ?? start.LightRig.Direction,
                    lightTurn ?? start.LightRig.Rotation,
                    rig is null ? start.LightRig.RawRigToken : null,
                    direction is null ? start.LightRig.RawDirectionToken : null),
                start.Backdrop);
        };
    }

    private static Func<Shape3D?, Shape3D?>? Solid(SpecReader reader, JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Null)
        {
            return static _ => null;
        }

        if (!reader.Object(value, "/shape", "z", "extrusionHeight", "extrusionColor", "contourWidth", "contourColor", "material", "bevelTop", "bevelBottom"))
        {
            return null;
        }

        Length? z = reader.Length(value, "z", "/shape", -Far, Far, "PSA1007");
        Length? height = reader.Length(value, "extrusionHeight", "/shape", 0, Far, "PSA1007");
        Length? contour = reader.Length(value, "contourWidth", "/shape", 0, Far, "PSA1007");
        ColorSpec? extrusionColor = reader.Color(value, "extrusionColor", "/shape");
        ColorSpec? contourColor = reader.Color(value, "contourColor", "/shape");
        PresetMaterial? material = reader.Token(value, "material", "/shape", s_materials, "PSA1010");
        Func<Bevel3D?, Bevel3D?> top = Bevel(reader, value, "bevelTop");
        Func<Bevel3D?, Bevel3D?> bottom = Bevel(reader, value, "bevelBottom");
        return declared =>
        {
            Shape3D start = declared ?? new Shape3D(null, null, null, null, null, null, null, null);
            return start with
            {
                Z = z ?? start.Z,
                ExtrusionHeight = height ?? start.ExtrusionHeight,
                ContourWidth = contour ?? start.ContourWidth,
                ExtrusionColor = extrusionColor ?? start.ExtrusionColor,
                ContourColor = contourColor ?? start.ContourColor,
                Material = material ?? start.Material,
                RawMaterialToken = material is null ? start.RawMaterialToken : null,
                Top = top(start.Top),
                Bottom = bottom(start.Bottom),
            };
        };
    }

    private static Func<Bevel3D?, Bevel3D?> Bevel(SpecReader reader, JsonElement owner, string name)
    {
        if (!owner.TryGetProperty(name, out JsonElement value))
        {
            return static declared => declared;
        }

        string at = "/shape/" + name;
        if (value.ValueKind == JsonValueKind.Null || !reader.Object(value, at, "preset", "width", "height"))
        {
            return static _ => null;
        }

        BevelPreset? preset = reader.Token(value, "preset", at, s_bevels, "PSA1010");
        Length? width = reader.Length(value, "width", at, 0, Far, "PSA1007");
        Length? height = reader.Length(value, "height", at, 0, Far, "PSA1007");
        return declared => new Bevel3D(
            width ?? declared?.Width, height ?? declared?.Height, preset ?? declared?.Preset, preset is null ? declared?.RawPresetToken : null);
    }
}
