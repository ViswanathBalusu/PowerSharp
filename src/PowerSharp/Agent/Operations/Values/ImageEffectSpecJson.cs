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
/// The image effects of spec 10 section 12.3 (<c>ImageEffectSpec</c>) as the operations take them: <c>"none"</c>, one effect object
/// (<c>type</c> plus the parameters of that effect) or an array of effect objects in chain order.
/// </summary>
/// <param name="Value">The JSON value.</param>
[JsonConverter(typeof(ImageEffectSpecJsonConverter))]
public sealed record ImageEffectSpecJson(JsonElement Value);

internal sealed class ImageEffectSpecJsonConverter : JsonConverter<ImageEffectSpecJson>
{
    public override ImageEffectSpecJson Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return new ImageEffectSpecJson(JsonElement.ParseValue(ref reader));
    }

    public override void Write(Utf8JsonWriter writer, ImageEffectSpecJson value, JsonSerializerOptions options)
    {
        value.Value.WriteTo(writer);
    }
}

/// <summary>Reads an <see cref="ImageEffectSpecJson"/> into the effect records of the model.</summary>
internal static class ImageEffectRequest
{
    /// <summary>The most effects of one chain that an operation takes.</summary>
    internal const int MaxEffects = 100;

    private const long FarRadius = 27_273_042_316_900;
    private const double MaxAlphaAmount = 100;

    /// <summary>The parameters of each editable effect type, by its JSON name.</summary>
    internal static readonly FrozenDictionary<string, string[]> Types = new Dictionary<string, string[]>
    {
        ["alphaBiLevel"] = ["threshold"],
        ["alphaCeiling"] = [],
        ["alphaFloor"] = [],
        ["alphaInverse"] = ["color"],
        ["alphaModulateFixed"] = ["amount"],
        ["alphaReplace"] = ["alpha"],
        ["biLevel"] = ["threshold"],
        ["blur"] = ["radius", "grow"],
        ["colorChange"] = ["from", "to", "useAlpha"],
        ["colorReplace"] = ["color"],
        ["duotone"] = ["color1", "color2"],
        ["fillOverlay"] = ["fill", "blend"],
        ["grayscale"] = [],
        ["hsl"] = ["hue", "saturation", "luminance"],
        ["luminance"] = ["brightness", "contrast"],
        ["tint"] = ["hue", "amount"],
    }.ToFrozenDictionary(StringComparer.Ordinal);

    // The names of the artistic effects and corrections of a14:imgProps: the pixels are baked, so an edit would have to render them again.
    private static readonly FrozenSet<string> s_baked = Enum.GetNames<ArtisticEffectKind>()
        .Select(static name => "artistic" + name)
        .Concat(["backgroundRemoval", "brightnessContrast", "colorTemperature", "saturation", "sharpenSoften"])
        .ToFrozenSet(StringComparer.Ordinal);

    private static readonly FrozenDictionary<string, BlendMode> s_blends = new Dictionary<string, BlendMode>
    {
        ["over"] = BlendMode.Over,
        ["mult"] = BlendMode.Multiply,
        ["screen"] = BlendMode.Screen,
        ["darken"] = BlendMode.Darken,
        ["lighten"] = BlendMode.Lighten,
    }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>Reads the chain; <see langword="null"/> when a problem was reported.</summary>
    public static IReadOnlyList<ImageEffect>? Parse(SpecReader reader, JsonElement value, string pointer)
    {
        if (value.ValueKind == JsonValueKind.String && value.GetString() == "none")
        {
            return [];
        }

        int errors = reader.Context.Errors.Count;
        var effects = new List<ImageEffect>();
        if (value.ValueKind == JsonValueKind.Object)
        {
            Add(value, pointer);
        }
        else if (value.ValueKind == JsonValueKind.Array && value.GetArrayLength() is > 0 and <= MaxEffects)
        {
            int index = 0;
            foreach (JsonElement item in value.EnumerateArray())
            {
                Add(item, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{pointer}/{index++}"));
            }
        }
        else
        {
            reader.Violation(pointer, "The value is not a list of image effects.", ["an array of 1 to 100 effect objects", "none"], value.ValueKind.ToString(), "Give effect objects, or \"none\" to remove the effects.");
        }

        return reader.Context.Errors.Count == errors ? effects : null;

        void Add(JsonElement item, string at)
        {
            if (One(reader, item, at) is { } effect)
            {
                effects.Add(effect);
            }
        }
    }

    private static ImageEffect? One(SpecReader reader, JsonElement value, string at)
    {
        if (value.ValueKind != JsonValueKind.Object || !value.TryGetProperty("type", out JsonElement typeValue) || typeValue.ValueKind != JsonValueKind.String)
        {
            reader.Violation(at, "An image effect is an object with a type.", [.. Types.Keys.Order(StringComparer.Ordinal)], value.ValueKind.ToString(), "Give the type and the parameters of the effect.");
            return null;
        }

        string type = typeValue.GetString()!;
        if (type == "alphaModulate")
        {
            reader.Error(
                "PSA1009", at + "/type", "Alpha modulation by an effect container cannot be edited.", ["alphaModulateFixed"], type,
                "Use alphaModulateFixed; a container that the file holds stays as it is until the chain is replaced.");
            return null;
        }

        if (s_baked.Contains(type))
        {
            reader.Error(
                "PSA1009", at + "/type", "Artistic effects and picture corrections are baked into the pixels and cannot be edited.", [.. Types.Keys.Order(StringComparer.Ordinal)], type,
                "Use an image effect of the list, such as luminance for brightness and contrast.");
            return null;
        }

        if (!Types.TryGetValue(type, out string[]? parameters))
        {
            reader.Error("PSA1014", at + "/type", "The image effect is not known.", [.. Types.Keys.Order(StringComparer.Ordinal)], type, "Use a type that expected lists.");
            return null;
        }

        bool known = true;
        foreach (JsonProperty member in value.EnumerateObject())
        {
            if (member.Name != "type" && !parameters.Contains(member.Name, StringComparer.Ordinal))
            {
                reader.Error("PSA1014", at + "/type", "The image effect " + type + " has no parameter of that name.", parameters, member.Name, "Use the parameters that expected lists.");
                known = false;
            }
        }

        if (!known)
        {
            return null;
        }

        int errors = reader.Context.Errors.Count;
        ImageEffect? effect = type switch
        {
            "alphaBiLevel" => Required(reader, value, "threshold", at) && reader.Fraction(value, "threshold", at, 0, 1, "PSA1007") is { } threshold ? new AlphaBiLevelEffect(threshold) : null,
            "alphaCeiling" => new AlphaCeilingEffect(),
            "alphaFloor" => new AlphaFloorEffect(),
            "alphaInverse" => new AlphaInverseEffect(reader.Color(value, "color", at)),
            "alphaModulateFixed" => new AlphaModulateFixedEffect(reader.Fraction(value, "amount", at, 0, MaxAlphaAmount, "PSA1007") ?? Ratio.One),
            "alphaReplace" => Required(reader, value, "alpha", at) && reader.Fraction(value, "alpha", at, 0, 1, "PSA1007") is { } alpha ? new AlphaReplaceEffect(alpha) : null,
            "biLevel" => Required(reader, value, "threshold", at) && reader.Fraction(value, "threshold", at, 0, 1, "PSA1007") is { } level ? new BiLevelEffect(level) : null,
            "blur" => new BlurImageEffect(reader.Length(value, "radius", at, 0, FarRadius, "PSA1007") ?? default, reader.Flag(value, "grow", at) ?? true),
            "colorChange" => Change(reader, value, at),
            "colorReplace" => Required(reader, value, "color", at) && reader.Color(value, "color", at) is { } color ? new ColorReplaceEffect(color) : null,
            "duotone" => Duotone(reader, value, at),
            "fillOverlay" => Overlay(reader, value, at),
            "grayscale" => new GrayscaleEffect(),
            "hsl" => new HslEffect(reader.Degrees(value, "hue", at) ?? default, Signed(reader, value, "saturation", at), Signed(reader, value, "luminance", at)),
            "luminance" => new LuminanceEffect(Signed(reader, value, "brightness", at), Signed(reader, value, "contrast", at)),
            _ => new TintEffect(reader.Degrees(value, "hue", at) ?? default, Signed(reader, value, "amount", at)),
        };
        return reader.Context.Errors.Count == errors ? effect : null;
    }

    private static Ratio Signed(SpecReader reader, JsonElement value, string name, string at)
    {
        return reader.Fraction(value, name, at, -1, 1, "PSA1007") ?? default;
    }

    private static bool Required(SpecReader reader, JsonElement value, string name, string at)
    {
        if (value.TryGetProperty(name, out _))
        {
            return true;
        }

        reader.Violation(at, "The parameter " + name + " is required.", [name], null, "Give " + name + ".");
        return false;
    }

    private static ColorChangeEffect? Change(SpecReader reader, JsonElement value, string at)
    {
        bool from = Required(reader, value, "from", at);
        bool to = Required(reader, value, "to", at);
        if (!from || !to)
        {
            return null;
        }

        ColorSpec? first = reader.Color(value, "from", at);
        ColorSpec? second = reader.Color(value, "to", at);
        bool useAlpha = reader.Flag(value, "useAlpha", at) ?? true;
        return first is null || second is null ? null : new ColorChangeEffect(first, second, useAlpha);
    }

    private static DuotoneEffect? Duotone(SpecReader reader, JsonElement value, string at)
    {
        bool one = Required(reader, value, "color1", at);
        bool two = Required(reader, value, "color2", at);
        if (!one || !two)
        {
            return null;
        }

        ColorSpec? first = reader.Color(value, "color1", at);
        ColorSpec? second = reader.Color(value, "color2", at);
        return first is null || second is null ? null : new DuotoneEffect(first, second);
    }

    private static FillOverlayImageEffect? Overlay(SpecReader reader, JsonElement value, string at)
    {
        bool fill = Required(reader, value, "fill", at);
        bool blend = Required(reader, value, "blend", at);
        if (!fill || !blend)
        {
            return null;
        }

        BlendMode? mode = reader.Token(value, "blend", at, s_blends, "PSA1007");
        JsonElement spec = value.GetProperty("fill");
        var request = FillRequest.Parse(reader, spec, at + "/fill", FillUse.Shape);
        if (request is not null && request.Fill is not (SolidFill or GradientFill or PatternFill))
        {
            reader.Violation(at + "/fill", "An overlay fill is a color, a gradient or a pattern.", ["a color", "gradient", "pattern"], spec.ValueKind.ToString(), "Give a solid, gradient or pattern fill.");
            return null;
        }

        return request?.Fill is { } paint && mode is { } known ? new FillOverlayImageEffect(paint, known) : null;
    }
}
