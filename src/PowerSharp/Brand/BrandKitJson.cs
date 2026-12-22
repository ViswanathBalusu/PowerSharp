// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.Json;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp;

/// <summary>
/// The JSON form of a <see cref="BrandKit"/> (spec 40 FR-ENH-104): colors as the color strings of the operations (hex or theme slot
/// names), lengths in points. Every member is optional; an unknown member is an error.
/// </summary>
internal static class BrandKitJson
{
    private const double EmuPerPoint = 12700;

    // Reads a kit; false with the JSON Pointer, relative to the kit, and the text of the first error.
    internal static bool TryRead(JsonElement element, [NotNullWhen(true)] out BrandKit? kit, out string pointer, out string message)
    {
        var reader = new Reader();
        kit = reader.Kit(element);
        (pointer, message) = (reader.Pointer, reader.Message ?? string.Empty);
        return kit is not null && reader.Message is null;
    }

    // Writes a kit; null when a palette color has no string form.
    internal static JsonElement? Write(BrandKit kit)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteStartArray("allowedFonts");
            foreach (string font in kit.AllowedFonts)
            {
                writer.WriteStringValue(font);
            }

            writer.WriteEndArray();
            writer.WriteStartArray("palette");
            foreach (ColorSpec color in kit.Palette)
            {
                if (!ColorLiteral.TryFormatString(color, out string? text))
                {
                    return null;
                }

                writer.WriteStringValue(text);
            }

            writer.WriteEndArray();
            writer.WriteNumber("colorTolerance", kit.ColorTolerance);
            WriteLength(writer, "minFontSize", kit.MinFontSize);
            WriteLength(writer, "gridSpacing", kit.GridSpacing);
            WriteLength(writer, "snapTolerance", kit.SnapTolerance);
            writer.WriteStartArray("logos");
            foreach (LogoRule logo in kit.Logos)
            {
                writer.WriteStartObject();
                writer.WriteString("imageSha256", logo.ImageSha256);
                writer.WriteBoolean("required", logo.IsRequired);
                writer.WriteStartArray("placements");
                foreach (LogoPlacement placement in logo.Placements)
                {
                    writer.WriteStartObject();
                    if (placement.LayoutName is { } layout)
                    {
                        writer.WriteString("layout", layout);
                    }

                    WriteRect(writer, "area", placement.Area);
                    WriteSize(writer, "minSize", placement.MinSize);
                    WriteSize(writer, "maxSize", placement.MaxSize);
                    writer.WriteEndObject();
                }

                writer.WriteEndArray();
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteStartArray("titles");
            foreach (TitleRule title in kit.Titles)
            {
                writer.WriteStartObject();
                writer.WriteString("layout", title.LayoutName);
                WriteRect(writer, "bounds", title.Bounds);
                WriteLength(writer, "tolerance", title.Tolerance);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return JsonElement.Parse(buffer.WrittenSpan);
    }

    private static void WriteLength(Utf8JsonWriter writer, string name, Length length)
    {
        writer.WriteNumber(name, length.Emu / EmuPerPoint);
    }

    private static void WriteSize(Utf8JsonWriter writer, string name, Size2D size)
    {
        writer.WriteStartObject(name);
        WriteLength(writer, "width", size.Width);
        WriteLength(writer, "height", size.Height);
        writer.WriteEndObject();
    }

    private static void WriteRect(Utf8JsonWriter writer, string name, Rect2D rect)
    {
        writer.WriteStartObject(name);
        WriteLength(writer, "x", rect.X);
        WriteLength(writer, "y", rect.Y);
        WriteLength(writer, "width", rect.Width);
        WriteLength(writer, "height", rect.Height);
        writer.WriteEndObject();
    }

    // Keeps the first error; after it every method returns a default and the kit is not used.
    private sealed class Reader
    {
        public string Pointer { get; private set; } = string.Empty;

        public string? Message { get; private set; }

        public BrandKit? Kit(JsonElement element)
        {
            if (!Members(element, string.Empty, "allowedFonts", "palette", "colorTolerance", "minFontSize", "gridSpacing", "snapTolerance", "logos", "titles"))
            {
                return null;
            }

            var fonts = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach ((JsonElement item, string at) in Items(element, string.Empty, "allowedFonts"))
            {
                string font = Text(item, at);
                if (Message is null && (string.IsNullOrWhiteSpace(font) || !seen.Add(font)))
                {
                    Fail(at, "A font family is not blank and is listed once.");
                }

                fonts.Add(font);
            }

            var palette = new List<ColorSpec>();
            foreach ((JsonElement item, string at) in Items(element, string.Empty, "palette"))
            {
                string text = Text(item, at);
                if (Message is not null)
                {
                    continue;
                }

                if (!ColorLiteral.TryParseString(text, out ColorSpec? color, out _)
                    || (color.Kind == ColorKind.Scheme && color.Scheme == SchemeColor.PlaceholderColor))
                {
                    Fail(at, "'" + MessageText.Sanitize(text) + "' is not a color; write #RRGGBB or a theme color such as accent1.");
                    continue;
                }

                palette.Add(color);
            }

            double tolerance = Number(element, string.Empty, "colorTolerance", BrandKit.DefaultColorTolerance, 100);
            Length minFontSize = Points(element, string.Empty, "minFontSize", default);
            Length spacing = Points(element, string.Empty, "gridSpacing", default);
            Length snap = Points(element, string.Empty, "snapTolerance", new Length(BrandKit.DefaultToleranceEmu));

            var logos = new List<LogoRule>();
            var hashes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach ((JsonElement item, string at) in Items(element, string.Empty, "logos"))
            {
                if (Logo(item, at) is { } logo)
                {
                    if (!hashes.Add(logo.ImageSha256))
                    {
                        Fail(at + "/imageSha256", "The image has a logo rule already.");
                    }

                    logos.Add(logo);
                }
            }

            var titles = new List<TitleRule>();
            var layouts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach ((JsonElement item, string at) in Items(element, string.Empty, "titles"))
            {
                if (Title(item, at) is { } title)
                {
                    if (!layouts.Add(title.LayoutName))
                    {
                        Fail(at + "/layout", "The layout has a title rule already.");
                    }

                    titles.Add(title);
                }
            }

            return Message is null
                ? new BrandKit(fonts, palette, minFontSize, spacing, logos, titles) { ColorTolerance = tolerance, SnapTolerance = snap }
                : null;
        }

        private LogoRule? Logo(JsonElement element, string at)
        {
            if (!Members(element, at, "imageSha256", "required", "placements"))
            {
                return null;
            }

            string hash = Required(element, at, "imageSha256") is { } value ? Text(value, at + "/imageSha256") : string.Empty;
            bool isHash = hash.Length == 64;
            foreach (char c in hash)
            {
                isHash &= char.IsAsciiHexDigit(c);
            }

            if (!isHash)
            {
                Fail(at + "/imageSha256", "A SHA-256 hash is 64 hexadecimal digits.");
            }

            bool required = true;
            if (element.TryGetProperty("required", out JsonElement flag))
            {
                if (flag.ValueKind is JsonValueKind.True or JsonValueKind.False)
                {
                    required = flag.GetBoolean();
                }
                else
                {
                    Fail(at + "/required", "Write true or false.");
                }
            }

            var placements = new List<LogoPlacement>();
            var layouts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach ((JsonElement item, string place) in Items(element, at, "placements"))
            {
                if (!Members(item, place, "layout", "area", "minSize", "maxSize"))
                {
                    continue;
                }

                string? layout = item.TryGetProperty("layout", out JsonElement name) ? Name(name, place + "/layout") : null;
                Rect2D area = Rect(item, place, "area");
                Size2D min = Size(item, place, "minSize");
                Size2D max = Size(item, place, "maxSize");
                if (max.Width.Emu < min.Width.Emu || max.Height.Emu < min.Height.Emu)
                {
                    Fail(place + "/maxSize", "The largest size is at least the smallest size.");
                }

                if (!layouts.Add(layout ?? string.Empty))
                {
                    Fail(place + "/layout", "The layout has a placement already.");
                }

                if (Message is null)
                {
                    placements.Add(new LogoPlacement(layout, area, min, max));
                }
            }

            return Message is null ? new LogoRule(hash, placements) { IsRequired = required } : null;
        }

        private TitleRule? Title(JsonElement element, string at)
        {
            if (!Members(element, at, "layout", "bounds", "tolerance"))
            {
                return null;
            }

            string layout = Required(element, at, "layout") is { } value ? Name(value, at + "/layout") : string.Empty;
            Rect2D bounds = Rect(element, at, "bounds");
            Length tolerance = Points(element, at, "tolerance", new Length(BrandKit.DefaultToleranceEmu));
            if (bounds.IsEmpty)
            {
                Fail(at + "/bounds", "The bounds have a positive width and height.");
            }

            return Message is null ? new TitleRule(layout, bounds) { Tolerance = tolerance } : null;
        }

        private Rect2D Rect(JsonElement owner, string at, string name)
        {
            string pointer = at + "/" + name;
            if (Required(owner, at, name) is not { } element || !Members(element, pointer, "x", "y", "width", "height"))
            {
                return default;
            }

            return new Rect2D(
                Points(element, pointer, "x", default, negative: true),
                Points(element, pointer, "y", default, negative: true),
                Points(element, pointer, "width", default),
                Points(element, pointer, "height", default));
        }

        private Size2D Size(JsonElement owner, string at, string name)
        {
            string pointer = at + "/" + name;
            if (Required(owner, at, name) is not { } element || !Members(element, pointer, "width", "height"))
            {
                return default;
            }

            return new Size2D(Points(element, pointer, "width", default), Points(element, pointer, "height", default));
        }

        private Length Points(JsonElement owner, string at, string name, Length fallback, bool negative = false)
        {
            if (!owner.TryGetProperty(name, out JsonElement element))
            {
                return fallback;
            }

            double limit = Length.MaxCoordinate.Emu / EmuPerPoint;
            double points = element.ValueKind == JsonValueKind.Number && element.TryGetDouble(out double number) ? number : double.NaN;
            if (!(points <= limit && points >= (negative ? -limit : 0)))
            {
                Fail(at + "/" + name, "Write a length in points from " + (negative ? (-limit).ToString(CultureInfo.InvariantCulture) : "0") + " to " + limit.ToString(CultureInfo.InvariantCulture) + ".");
                return fallback;
            }

            return new Length((long)Math.Round(points * EmuPerPoint, MidpointRounding.AwayFromZero));
        }

        private double Number(JsonElement owner, string at, string name, double fallback, double maximum)
        {
            if (!owner.TryGetProperty(name, out JsonElement element))
            {
                return fallback;
            }

            if (element.ValueKind == JsonValueKind.Number && element.TryGetDouble(out double number) && number >= 0 && number <= maximum)
            {
                return number;
            }

            Fail(at + "/" + name, "Write a number from 0 to " + maximum.ToString(CultureInfo.InvariantCulture) + ".");
            return fallback;
        }

        private string Name(JsonElement element, string at)
        {
            string name = Text(element, at);
            if (string.IsNullOrWhiteSpace(name))
            {
                Fail(at, "A layout name is not blank.");
            }

            return name;
        }

        private string Text(JsonElement element, string at)
        {
            if (element.ValueKind == JsonValueKind.String)
            {
                return element.GetString()!;
            }

            Fail(at, "Write a string.");
            return string.Empty;
        }

        private JsonElement? Required(JsonElement owner, string at, string name)
        {
            if (owner.TryGetProperty(name, out JsonElement element))
            {
                return element;
            }

            Fail(at, "The member '" + name + "' is required.");
            return null;
        }

        private List<(JsonElement Item, string Pointer)> Items(JsonElement owner, string at, string name)
        {
            var items = new List<(JsonElement, string)>();
            if (!owner.TryGetProperty(name, out JsonElement element))
            {
                return items;
            }

            if (element.ValueKind != JsonValueKind.Array)
            {
                Fail(at + "/" + name, "Write an array.");
                return items;
            }

            foreach (JsonElement item in element.EnumerateArray())
            {
                items.Add((item, at + "/" + name + "/" + items.Count.ToString(CultureInfo.InvariantCulture)));
            }

            return items;
        }

        private bool Members(JsonElement element, string at, params ReadOnlySpan<string> names)
        {
            if (element.ValueKind != JsonValueKind.Object)
            {
                Fail(at, "Write an object.");
                return false;
            }

            foreach (JsonProperty member in element.EnumerateObject())
            {
                if (!names.Contains(member.Name))
                {
                    Fail(at + "/" + member.Name.Replace("~", "~0", StringComparison.Ordinal).Replace("/", "~1", StringComparison.Ordinal), "The member is unknown.");
                    return false;
                }
            }

            return true;
        }

        private void Fail(string at, string message)
        {
            if (Message is null)
            {
                (Pointer, Message) = (at, message);
            }
        }
    }
}
