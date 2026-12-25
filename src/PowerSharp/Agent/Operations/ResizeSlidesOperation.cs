// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Formats;
using PowerSharp.Primitives;

namespace PowerSharp.AgentInterface.Operations.Deck;

/// <summary>
/// Changes the slide size and brings the content of the slides, layouts and masters to it (<c>resizeSlides</c>, spec 40 section 12, FR-ENH-120); the same as
/// <see cref="Presentation.ResizeSlides"/>, and with the mode <c>reflow</c> the same as <c>ReflowSlides</c> of <c>PowerSharp.Rendering</c> (FR-ENH-121).
/// </summary>
public sealed record ResizeSlidesOperation() : DeckOperation("resizeSlides")
{
    /// <summary>Gets the new size.</summary>
    public required SlideSizeJson Size { get; init; }

    /// <summary>
    /// Gets how the content follows. <see cref="SlideResizeMode.Reflow"/> needs the layout services of <c>PowerSharp.Rendering</c>, and gives a warning <c>PSA4007</c> for each shape that then lies outside the slide or
    /// over a placeholder.
    /// </summary>
    [JsonConverter(typeof(SlideResizeModeConverter))]
    public required SlideResizeMode Mode { get; init; }
}

/// <summary>Writes <see cref="SlideResizeMode"/> as its camel-case name.</summary>
internal sealed class SlideResizeModeConverter() : JsonStringEnumConverter<SlideResizeMode>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

/// <summary>A slide size in an operation. In JSON it is the name of a preset, such as <c>widescreen</c>, or an object with <c>width</c> and <c>height</c>.</summary>
[JsonConverter(typeof(SlideSizeJsonConverter))]
public sealed record SlideSizeJson
{
    private SlideSizeJson()
    {
    }

    /// <summary>Gets the preset, or <see langword="null"/> when the size is given by its sides.</summary>
    public SlideSizePreset? Preset { get; private init; }

    /// <summary>Gets the width, or <see langword="null"/> when the size is a preset.</summary>
    public LengthJson? Width { get; private init; }

    /// <summary>Gets the height, or <see langword="null"/> when the size is a preset.</summary>
    public LengthJson? Height { get; private init; }

    /// <summary>Takes the size of a preset, in landscape orientation.</summary>
    /// <param name="preset">The preset; <see cref="SlideSizePreset.Custom"/> has no size and is refused by the operation.</param>
    /// <returns>The size.</returns>
    public static SlideSizeJson FromPreset(SlideSizePreset preset)
    {
        return new SlideSizeJson { Preset = preset };
    }

    /// <summary>Takes a size by its sides.</summary>
    /// <param name="width">The width, 1 to 56 inches.</param>
    /// <param name="height">The height, 1 to 56 inches.</param>
    /// <returns>The size.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="width"/> or <paramref name="height"/> is <see langword="null"/>.</exception>
    public static SlideSizeJson FromSides(LengthJson width, LengthJson height)
    {
        ArgumentNullException.ThrowIfNull(width);
        ArgumentNullException.ThrowIfNull(height);
        return new SlideSizeJson { Width = width, Height = height };
    }

    // The size of a checked operation.
    internal SlideSize Resolve()
    {
        return Preset is { } preset ? SlideSize.FromPreset(preset) : new SlideSize(Width!.Resolve(default), Height!.Resolve(default));
    }
}

/// <summary>Reads and writes <see cref="SlideSizeJson"/>.</summary>
internal sealed class SlideSizeJsonConverter : JsonConverter<SlideSizeJson>
{
    private const string Expected = "A slide size is the name of a preset, or an object with width and height.";

    /// <inheritdoc/>
    public override SlideSizeJson Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String)
        {
            string name = reader.GetString()!;
            foreach (SlideSizePreset preset in Enum.GetValues<SlideSizePreset>())
            {
                if (string.Equals(OutlineContributor.PresetToken(preset), name, StringComparison.Ordinal))
                {
                    return SlideSizeJson.FromPreset(preset);
                }
            }

            throw new JsonException(Expected);
        }

        if (reader.TokenType != JsonTokenType.StartObject)
        {
            throw new JsonException(Expected);
        }

        LengthJson? width = null;
        LengthJson? height = null;
        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            bool isWidth = reader.ValueTextEquals("width"u8);
            if ((!isWidth && !reader.ValueTextEquals("height"u8)) || !reader.Read())
            {
                throw new JsonException(Expected);
            }

            LengthJson? side = JsonSerializer.Deserialize(ref reader, DeckOperationJsonContext.Default.LengthJson);
            (width, height) = isWidth ? (side, height) : (width, side);
        }

        return width is not null && height is not null ? SlideSizeJson.FromSides(width, height) : throw new JsonException(Expected);
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, SlideSizeJson value, JsonSerializerOptions options)
    {
        if (value.Preset is { } preset)
        {
            writer.WriteStringValue(OutlineContributor.PresetToken(preset));
            return;
        }

        writer.WriteStartObject();
        writer.WritePropertyName("width");
        JsonSerializer.Serialize(writer, value.Width!, DeckOperationJsonContext.Default.LengthJson);
        writer.WritePropertyName("height");
        JsonSerializer.Serialize(writer, value.Height!, DeckOperationJsonContext.Default.LengthJson);
        writer.WriteEndObject();
    }
}

/// <summary>Validates and applies <c>resizeSlides</c>.</summary>
internal static class ResizeSlidesOperations
{
    private static readonly string[] s_modes = ["scale", "fit", "stretch"];

    public static void Validate(ResizeSlidesOperation operation, ValidationContext context)
    {
        DeckOperations.CheckSide(operation.Size.Width, context, "/size/width");
        DeckOperations.CheckSide(operation.Size.Height, context, "/size/height");
        if (operation.Mode == SlideResizeMode.Reflow && context.Layout.TextFit is not IDeckReflower)
        {
            context.Report(
                PsaCodes.ValueOutOfRange,
                "/mode",
                "The mode reflow lays text out, which needs the layout services of the package PowerSharp.Rendering.",
                ElementRef.Deck.ToString(),
                s_modes,
                "reflow",
                "Reference PowerSharp.Rendering and set ApplyOptions.Layout to RenderingLayoutServices.Default, or use fit to keep everything on the slide.");
        }
    }

    public static void Apply(ResizeSlidesOperation operation, ApplyContext context)
    {
        Presentation presentation = context.Presentation;
        SlideSize old = presentation.SlideSize;
        SlideSize size = operation.Size.Resolve();
        context.ReportChanging(ElementRef.Deck);

        // The same width and height leave the content alone, as in Presentation.ResizeSlides.
        bool pagesChange = old.Width != size.Width || old.Height != size.Height;
        if (pagesChange)
        {
            ForEachPage(presentation, context.ReportChanging);
        }

        if (operation.Mode == SlideResizeMode.Reflow && pagesChange)
        {
            foreach (ReflowProblem problem in ((IDeckReflower)context.Layout.TextFit!).Reflow(presentation, size, context.Scope.Cancellation))
            {
                context.ReportWarning("PSA4007", string.Empty, problem.Message, problem.Shape.ToString());
            }
        }
        else
        {
            // Without another width or height there is nothing to lay out, only the name of the size can change.
            presentation.ResizeSlides(size, operation.Mode == SlideResizeMode.Reflow ? SlideResizeMode.Fit : operation.Mode);
        }

        context.ReportChanged(ElementRef.Deck);
        if (pagesChange)
        {
            ForEachPage(presentation, context.ReportChanged);
        }
    }

    // Masters with their layouts, then slides: what a new size changes. Notes pages and handouts stay.
    private static void ForEachPage(Presentation presentation, Action<ElementRef> report)
    {
        foreach (SlideMaster master in presentation.Masters)
        {
            report(ElementRef.Of(master));
            foreach (SlideLayout layout in master.Layouts)
            {
                report(ElementRef.Of(layout));
            }
        }

        foreach (Slide slide in presentation.Slides)
        {
            report(ElementRef.Of(slide));
        }
    }
}
