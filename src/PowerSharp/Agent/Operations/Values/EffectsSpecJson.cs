// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>
/// Effects in an operation (spec 10 section 12.3, <c>EffectsSpec</c>): <c>"none"</c>, <c>"inherit"</c>, a quick preset name, or an object with any of <c>outerShadow</c>, <c>innerShadow</c>, <c>presetShadow</c>,
/// <c>glow</c>, <c>softEdge</c>, <c>reflection</c>, <c>blur</c> and <c>fillOverlay</c>, each an object, a quick preset name, or <see langword="null"/> to remove it.
/// </summary>
/// <param name="Value">The JSON value.</param>
[JsonConverter(typeof(EffectsSpecJsonConverter))]
public sealed record EffectsSpecJson(JsonElement Value);

internal sealed class EffectsSpecJsonConverter : JsonConverter<EffectsSpecJson>
{
    public override EffectsSpecJson Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return new EffectsSpecJson(JsonElement.ParseValue(ref reader));
    }

    public override void Write(Utf8JsonWriter writer, EffectsSpecJson value, JsonSerializerOptions options)
    {
        value.Value.WriteTo(writer);
    }
}

/// <summary>The effect kinds of an effect list, by their JSON member names.</summary>
internal enum EffectKind
{
    OuterShadow,
    InnerShadow,
    PresetShadow,
    Glow,
    SoftEdge,
    Reflection,
    Blur,
    FillOverlay,
}

/// <summary>A parsed <see cref="EffectsSpecJson"/>.</summary>
internal sealed record EffectsRequest(bool Inherit, bool None, IReadOnlyList<(EffectKind Kind, Func<EffectList, object?>? Make)> Changes)
{
    private const long Far = 27_273_042_316_900;

    internal static readonly FrozenDictionary<string, EffectKind> Members = new Dictionary<string, EffectKind>
    {
        ["outerShadow"] = EffectKind.OuterShadow,
        ["innerShadow"] = EffectKind.InnerShadow,
        ["presetShadow"] = EffectKind.PresetShadow,
        ["glow"] = EffectKind.Glow,
        ["softEdge"] = EffectKind.SoftEdge,
        ["reflection"] = EffectKind.Reflection,
        ["blur"] = EffectKind.Blur,
        ["fillOverlay"] = EffectKind.FillOverlay,
    }.ToFrozenDictionary(StringComparer.Ordinal);

    private static readonly FrozenDictionary<string, BlendMode> s_blends = new Dictionary<string, BlendMode>
    {
        ["over"] = BlendMode.Over,
        ["mult"] = BlendMode.Multiply,
        ["screen"] = BlendMode.Screen,
        ["darken"] = BlendMode.Darken,
        ["lighten"] = BlendMode.Lighten,
    }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>Gets whether an effect of the kind is in a list.</summary>
    internal static bool Has(EffectList list, EffectKind kind)
    {
        return Get(list, kind) is not null;
    }

    private static object? Get(EffectList list, EffectKind kind)
    {
        return kind switch
        {
            EffectKind.OuterShadow => list.OuterShadow,
            EffectKind.InnerShadow => list.InnerShadow,
            EffectKind.PresetShadow => list.PresetShadow,
            EffectKind.Glow => list.Glow,
            EffectKind.SoftEdge => list.SoftEdge,
            EffectKind.Reflection => list.Reflection,
            EffectKind.Blur => list.Blur,
            _ => list.FillOverlay,
        };
    }

    private static EffectList Set(EffectList list, EffectKind kind, object? effect)
    {
        return kind switch
        {
            EffectKind.OuterShadow => list with { OuterShadow = (OuterShadow?)effect },
            EffectKind.InnerShadow => list with { InnerShadow = (InnerShadow?)effect },
            EffectKind.PresetShadow => list with { PresetShadow = (PresetShadow?)effect },
            EffectKind.Glow => list with { Glow = (Glow?)effect },
            EffectKind.SoftEdge => list with { SoftEdge = (SoftEdge?)effect },
            EffectKind.Reflection => list with { Reflection = (Reflection?)effect },
            EffectKind.Blur => list with { Blur = (Blur?)effect },
            _ => list with { FillOverlay = (FillOverlay?)effect },
        };
    }

    /// <summary>
    /// The declared effects after the change. With <paramref name="merge"/>, effects that are not named keep their declared values; a shape that declares none starts from what it shows when an effect of those
    /// is removed, and from no effect otherwise.
    /// </summary>
    internal EffectProperties? Apply(EffectProperties? declared, Func<EffectList> effective, bool merge)
    {
        if (Inherit)
        {
            return null;
        }

        if (None)
        {
            return EffectList.Empty;
        }

        EffectList list = EffectList.Empty;
        if (merge && declared is EffectList own)
        {
            list = own;
        }
        else if (merge && declared is null)
        {
            if (Changes.Any(change => change.Make is null && Has(effective(), change.Kind)))
            {
                list = effective();
            }
            else if (Changes.All(static change => change.Make is null))
            {
                return null;
            }
        }

        foreach ((EffectKind kind, Func<EffectList, object?>? make) in Changes)
        {
            list = Set(list, kind, make?.Invoke(list));
        }

        return list;
    }

    public static EffectsRequest? Parse(SpecReader reader, JsonElement value, string pointer)
    {
        if (value.ValueKind == JsonValueKind.String)
        {
            string name = value.GetString()!;
            if (name is "none" or "inherit")
            {
                return new EffectsRequest(name == "inherit", name == "none", []);
            }

            return Preset(reader, name, pointer, null) is { } preset ? new EffectsRequest(false, false, [preset]) : null;
        }

        int errors = reader.Context.Errors.Count;
        if (!reader.Object(value, pointer, [.. Members.Keys.Order(StringComparer.Ordinal)]))
        {
            return null;
        }

        var changes = new List<(EffectKind, Func<EffectList, object?>?)>();
        foreach (JsonProperty member in value.EnumerateObject())
        {
            EffectKind kind = Members[member.Name];
            string at = pointer + "/" + member.Name;
            if (member.Value.ValueKind == JsonValueKind.Null)
            {
                changes.Add((kind, null));
            }
            else if (member.Value.ValueKind == JsonValueKind.String)
            {
                if (Preset(reader, member.Value.GetString()!, at, kind) is { } preset)
                {
                    changes.Add(preset);
                }
            }
            else if (ObjectEffect(reader, kind, member.Value, at) is { } make)
            {
                changes.Add((kind, make));
            }
        }

        if (value.GetPropertyCount() == 0)
        {
            reader.Violation(pointer, "The effects object has no member.", ["outerShadow", "glow", "reflection", "softEdge"], "an empty object", "Give an effect, or \"none\".");
        }

        return reader.Context.Errors.Count == errors ? new EffectsRequest(false, false, changes) : null;
    }

    private static (EffectKind Kind, Func<EffectList, object?> Make)? Preset(SpecReader reader, string name, string pointer, EffectKind? kind)
    {
        if (QuickEffectPresets.TryGet(name, out EffectList? preset))
        {
            EffectKind found = preset.OuterShadow is not null ? EffectKind.OuterShadow : preset.Glow is not null ? EffectKind.Glow : EffectKind.Reflection;
            if (kind is null || kind == found)
            {
                object? effect = Get(preset, found);
                return (found, _ => effect);
            }
        }

        string[] names = [.. QuickEffectPresets.Names.Where(candidate => kind is null || (QuickEffectPresets.TryGet(candidate, out EffectList? list) && Has(list, kind.Value)))];
        reader.Violation(
            pointer, "There is no quick preset of that name here.", names.Length == 0 ? ["an effect object", "null"] : names, name,
            names.Length == 0 ? "Give an object with the parameters of the effect." : "Use a preset that expected lists, or an object with the parameters.");
        return null;
    }

    private static Func<EffectList, object?>? ObjectEffect(SpecReader reader, EffectKind kind, JsonElement value, string at)
    {
        ColorSpec? color = null;
        Length? L(string name)
        {
            return reader.Length(value, name, at, 0, Far, "PSA1007");
        }

        Ratio? F(string name, double minimum = 0, double maximum = 1)
        {
            return reader.Fraction(value, name, at, minimum, maximum, "PSA1007");
        }

        Angle? D(string name)
        {
            return reader.Degrees(value, name, at);
        }

        Angle? Skew(string name)
        {
            return reader.Number(value, name, at, -90, 90, "PSA1007") is { } degrees ? Angle.FromDegrees(degrees) : null;
        }

        switch (kind)
        {
            case EffectKind.OuterShadow:
                {
                    if (!reader.Object(value, at, "color", "blur", "distance", "direction", "scaleX", "scaleY", "skewX", "skewY", "alignment", "rotateWithShape"))
                    {
                        return null;
                    }

                    color = reader.Color(value, "color", at);
                    Length? blur = L("blur"), distance = L("distance");
                    Angle? direction = D("direction"), skewX = Skew("skewX"), skewY = Skew("skewY");
                    Ratio? scaleX = F("scaleX", -10, 10), scaleY = F("scaleY", -10, 10);
                    RectAlignment? alignment = reader.Token(value, "alignment", at, FillRequest.Alignments, PsaCodes.SchemaViolation);
                    bool? rotate = reader.Flag(value, "rotateWithShape", at);
                    return list =>
                    {
                        OuterShadow start = list.OuterShadow ?? QuickEffectPresetShadow();
                        return start with
                        {
                            Color = color ?? start.Color,
                            BlurRadius = blur ?? start.BlurRadius,
                            Distance = distance ?? start.Distance,
                            Direction = direction ?? start.Direction,
                            ScaleX = scaleX ?? start.ScaleX,
                            ScaleY = scaleY ?? start.ScaleY,
                            SkewX = skewX ?? start.SkewX,
                            SkewY = skewY ?? start.SkewY,
                            Alignment = alignment ?? start.Alignment,
                            RotateWithShape = rotate ?? start.RotateWithShape,
                        };
                    };
                }

            case EffectKind.InnerShadow:
                {
                    if (!reader.Object(value, at, "color", "blur", "distance", "direction"))
                    {
                        return null;
                    }

                    color = reader.Color(value, "color", at);
                    Length? blur = L("blur"), distance = L("distance");
                    Angle? direction = D("direction");
                    return list =>
                    {
                        InnerShadow start = list.InnerShadow ?? new InnerShadow(DefaultShadowColor(), Length.FromPoints(5), Length.FromPoints(4), Angle.Quarter);
                        return start with { Color = color ?? start.Color, BlurRadius = blur ?? start.BlurRadius, Distance = distance ?? start.Distance, Direction = direction ?? start.Direction };
                    };
                }

            case EffectKind.PresetShadow:
                {
                    if (!reader.Object(value, at, "preset", "color", "distance", "direction"))
                    {
                        return null;
                    }

                    PresetShadowKind? preset = null;
                    if (reader.Text(value, "preset", at) is { } token)
                    {
                        PresetShadowKind found = PresetShadowKindTokens.GetKind(token);
                        if (found == PresetShadowKind.Unknown)
                        {
                            reader.Error("PSA1007", at + "/preset", "The preset shadow is not known.", ["shdw1 to shdw20"], token, "Use shdw1 to shdw20.");
                        }
                        else
                        {
                            preset = found;
                        }
                    }

                    color = reader.Color(value, "color", at);
                    Length? distance = L("distance");
                    Angle? direction = D("direction");
                    return list =>
                    {
                        PresetShadow start = list.PresetShadow ?? new PresetShadow(PresetShadowKind.Shadow1, DefaultShadowColor(), Length.FromPoints(4), Angle.FromDegrees(45));
                        return start with { Preset = preset ?? start.Preset, Color = color ?? start.Color, Distance = distance ?? start.Distance, Direction = direction ?? start.Direction };
                    };
                }

            case EffectKind.Glow:
                {
                    if (!reader.Object(value, at, "color", "radius"))
                    {
                        return null;
                    }

                    color = reader.Color(value, "color", at);
                    Length? radius = L("radius");
                    return list =>
                    {
                        Glow start = list.Glow ?? new Glow(ColorSpec.FromScheme(SchemeColor.Accent1).WithAlpha(Ratio.FromPercent(40)), Length.FromPoints(8));
                        return start with { Color = color ?? start.Color, Radius = radius ?? start.Radius };
                    };
                }

            case EffectKind.SoftEdge:
                {
                    if (!reader.Object(value, at, "radius"))
                    {
                        return null;
                    }

                    Length? radius = L("radius");
                    return list => new SoftEdge(radius ?? list.SoftEdge?.Radius ?? Length.FromPoints(5));
                }

            case EffectKind.Reflection:
                {
                    if (!reader.Object(value, at, "blur", "startOpacity", "startPosition", "endOpacity", "endPosition", "distance", "direction", "fadeDirection", "scaleX", "scaleY", "skewX", "skewY", "alignment", "rotateWithShape"))
                    {
                        return null;
                    }

                    Length? blur = L("blur"), distance = L("distance");
                    Ratio? startOpacity = F("startOpacity"), startPosition = F("startPosition"), endOpacity = F("endOpacity"), endPosition = F("endPosition");
                    Angle? direction = D("direction"), fade = D("fadeDirection"), skewX = Skew("skewX"), skewY = Skew("skewY");
                    Ratio? scaleX = F("scaleX", -10, 10), scaleY = F("scaleY", -10, 10);
                    RectAlignment? alignment = reader.Token(value, "alignment", at, FillRequest.Alignments, PsaCodes.SchemaViolation);
                    bool? rotate = reader.Flag(value, "rotateWithShape", at);
                    return list =>
                    {
                        _ = QuickEffectPresets.TryGet("halfReflection", out EffectList? half);
                        Reflection start = list.Reflection ?? half!.Reflection!;
                        return start with
                        {
                            BlurRadius = blur ?? start.BlurRadius,
                            StartOpacity = startOpacity ?? start.StartOpacity,
                            StartPosition = startPosition ?? start.StartPosition,
                            EndOpacity = endOpacity ?? start.EndOpacity,
                            EndPosition = endPosition ?? start.EndPosition,
                            Distance = distance ?? start.Distance,
                            Direction = direction ?? start.Direction,
                            FadeDirection = fade ?? start.FadeDirection,
                            ScaleX = scaleX ?? start.ScaleX,
                            ScaleY = scaleY ?? start.ScaleY,
                            SkewX = skewX ?? start.SkewX,
                            SkewY = skewY ?? start.SkewY,
                            Alignment = alignment ?? start.Alignment,
                            RotateWithShape = rotate ?? start.RotateWithShape,
                        };
                    };
                }

            case EffectKind.Blur:
                {
                    if (!reader.Object(value, at, "radius", "grow"))
                    {
                        return null;
                    }

                    Length? radius = L("radius");
                    bool? grow = reader.Flag(value, "grow", at);
                    return list => new Blur(radius ?? list.Blur?.Radius ?? Length.FromPoints(5), grow ?? list.Blur?.Grow ?? true);
                }

            default:
                {
                    if (!reader.Object(value, at, "fill", "blend"))
                    {
                        return null;
                    }

                    Fill? fill = null;
                    if (value.TryGetProperty("fill", out JsonElement spec))
                    {
                        fill = FillRequest.Parse(reader, spec, at + "/fill", FillUse.Overlay)?.Fill;
                    }
                    else
                    {
                        reader.Violation(at + "/fill", "A fill overlay needs a fill.", ["a color", "a fill object"], null, "Add fill.");
                    }

                    BlendMode? blend = reader.Token(value, "blend", at, s_blends, PsaCodes.SchemaViolation);
                    return list => fill is null ? null : new FillOverlay(fill, blend ?? list.FillOverlay?.Blend ?? BlendMode.Over);
                }
        }
    }

    private static ColorSpec DefaultShadowColor()
    {
        return ColorSpec.FromSrgb(0, 0, 0).WithAlpha(Ratio.FromPercent(40));
    }

    private static OuterShadow QuickEffectPresetShadow()
    {
        _ = QuickEffectPresets.TryGet("mediumShadow", out EffectList? medium);
        return medium!.OuterShadow!;
    }
}
