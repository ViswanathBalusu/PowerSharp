// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.Primitives;

namespace PowerSharp.AgentInterface.Operations.Deck;

/// <summary>What happens to the content when the slide size changes, as the token of <see cref="SlideSizeScaling"/>.</summary>
[JsonConverter(typeof(SlideScalingConverter))]
public enum SlideScaling
{
    /// <summary>Shapes keep their position and size.</summary>
    None,

    /// <summary>Everything is scaled so that it stays on the slide.</summary>
    EnsureFit,

    /// <summary>Everything is scaled so that it fills the slide; parts may leave it.</summary>
    Maximize,
}

/// <summary>Writes <see cref="SlideScaling"/> as its camel-case name.</summary>
internal sealed class SlideScalingConverter() : JsonStringEnumConverter<SlideScaling>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

/// <summary>Writes <see cref="SlideSizePreset"/> as the token of a DeckView.</summary>
internal sealed class SlideSizePresetConverter() : JsonStringEnumConverter<SlideSizePreset>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

/// <summary>Writes <see cref="SlideOrientation"/> as its camel-case name.</summary>
internal sealed class SlideOrientationConverter() : JsonStringEnumConverter<SlideOrientation>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

/// <summary>Sets the slide size (<c>setSlideSize</c>, FR-DOM-402); the same as <see cref="Presentation.SetSlideSize"/>. Exactly one of preset, and width with height, is given.</summary>
public sealed record SetSlideSizeOperation() : DeckOperation("setSlideSize")
{
    /// <summary>Gets the preset size.</summary>
    [JsonConverter(typeof(SlideSizePresetConverter))]
    public SlideSizePreset? Preset { get; init; }

    /// <summary>Gets the width, 1 to 56 inches.</summary>
    public LengthJson? Width { get; init; }

    /// <summary>Gets the height, 1 to 56 inches.</summary>
    public LengthJson? Height { get; init; }

    /// <summary>Gets the orientation; width and height change places when they do not have it. Landscape is the default of a preset.</summary>
    [JsonConverter(typeof(SlideOrientationConverter))]
    public SlideOrientation? Orientation { get; init; }

    /// <summary>Gets what happens to the content; <see cref="SlideScaling.None"/> by default.</summary>
    public SlideScaling? Scaling { get; init; }
}

/// <summary>Sets the number of the first slide (<c>setFirstSlideNumber</c>, FR-DOM-402); the same as <see cref="Presentation.FirstSlideNumber"/>.</summary>
public sealed record SetFirstSlideNumberOperation() : DeckOperation("setFirstSlideNumber")
{
    /// <summary>Gets the number, 0 to 9999.</summary>
    public required int Value { get; init; }
}

/// <summary>Changes settings that are saved with the presentation (<c>setPresentationSettings</c>, FR-DOM-402); the same as the properties of <see cref="PresentationSettings"/>. Members that are left out stay.</summary>
public sealed record SetPresentationSettingsOperation() : DeckOperation("setPresentationSettings")
{
    /// <summary>Gets a value indicating whether the presentation reads from right to left.</summary>
    public bool? Rtl { get; init; }

    /// <summary>Gets a value indicating whether personal information is removed on save.</summary>
    public bool? RemovePersonalInfoOnSave { get; init; }

    /// <summary>Gets a value indicating whether TrueType fonts are embedded on save.</summary>
    public bool? EmbedTrueTypeFonts { get; init; }

    /// <summary>Gets a value indicating whether embedded fonts hold only the characters in use.</summary>
    public bool? SaveSubsetFonts { get; init; }

    /// <summary>Gets a value indicating whether pictures are compressed on save.</summary>
    public bool? AutoCompressPictures { get; init; }

    /// <summary>Gets a value indicating whether title slides show the footer, date and slide number.</summary>
    public bool? ShowSpecialPlaceholdersOnTitleSlide { get; init; }
}

/// <summary>Validates and applies the operations on the size, numbering and settings of the deck.</summary>
internal static class DeckOperations
{
    private const string SlideSizeSpecInvalid = "PSA0704";

    private static readonly Length s_minSize = new(914_400);
    private static readonly Length s_maxSize = new(51_206_400);

    /// <summary>Checks <c>setSlideSize</c>.</summary>
    /// <param name="operation">The operation.</param>
    /// <param name="context">The context.</param>
    public static void ValidateSize(SetSlideSizeOperation operation, ValidationContext context)
    {
        bool isPreset = operation.Preset is not null;
        bool isCustom = operation.Width is not null && operation.Height is not null;
        if (operation.Preset == SlideSizePreset.Custom || isPreset == isCustom || (isPreset && (operation.Width ?? operation.Height) is not null))
        {
            context.Report(
                SlideSizeSpecInvalid,
                isPreset ? "/preset" : string.Empty,
                PsaCodes.Format(SlideSizeSpecInvalid, null),
                ElementRef.Deck.ToString(),
                ["preset", "width and height"],
                null,
                "Give preset, such as widescreen, or both width and height, such as 13.333in and 7.5in.");
            return;
        }

        CheckSide(operation.Width, context, "/width");
        CheckSide(operation.Height, context, "/height");
    }

    /// <summary>Applies <c>setSlideSize</c>.</summary>
    /// <param name="operation">The operation.</param>
    /// <param name="context">The context.</param>
    public static void ApplySize(SetSlideSizeOperation operation, ApplyContext context)
    {
        SlideSize size;
        if (operation.Preset is { } preset)
        {
            size = SlideSize.FromPreset(preset, operation.Orientation ?? SlideOrientation.Landscape);
        }
        else
        {
            size = new SlideSize(operation.Width!.Resolve(default), operation.Height!.Resolve(default));
            if (operation.Orientation is { } orientation && size.Width != size.Height && size.Orientation != orientation)
            {
                size = new SlideSize(size.Height, size.Width);
            }
        }

        context.ReportChanging(ElementRef.Deck);
        context.Presentation.SetSlideSize(size, operation.Scaling switch
        {
            SlideScaling.EnsureFit => SlideSizeScaling.EnsureFit,
            SlideScaling.Maximize => SlideSizeScaling.Maximize,
            _ => SlideSizeScaling.DoNotScale,
        });
        context.ReportChanged(ElementRef.Deck);
    }

    /// <summary>Checks <c>setFirstSlideNumber</c>.</summary>
    /// <param name="operation">The operation.</param>
    /// <param name="context">The context.</param>
    public static void ValidateNumber(SetFirstSlideNumberOperation operation, ValidationContext context)
    {
        _ = context.CheckRange<int>(operation.Value, 0, 9999, "/value");
    }

    /// <summary>Applies <c>setFirstSlideNumber</c>.</summary>
    /// <param name="operation">The operation.</param>
    /// <param name="context">The context.</param>
    public static void ApplyNumber(SetFirstSlideNumberOperation operation, ApplyContext context)
    {
        context.ReportChanging(ElementRef.Deck);
        context.Presentation.FirstSlideNumber = operation.Value;
        context.ReportChanged(ElementRef.Deck);
    }

    /// <summary>Accepts every <c>setPresentationSettings</c>; its schema says all there is to check.</summary>
    /// <param name="operation">The operation.</param>
    /// <param name="context">The context.</param>
    public static void ValidateSettings(SetPresentationSettingsOperation operation, ValidationContext context)
    {
    }

    /// <summary>Applies <c>setPresentationSettings</c>.</summary>
    /// <param name="operation">The operation.</param>
    /// <param name="context">The context.</param>
    public static void ApplySettings(SetPresentationSettingsOperation operation, ApplyContext context)
    {
        context.ReportChanging(ElementRef.Deck);
        PresentationSettings settings = context.Presentation.Settings;
        settings.RightToLeft = operation.Rtl ?? settings.RightToLeft;
        settings.RemovePersonalInfoOnSave = operation.RemovePersonalInfoOnSave ?? settings.RemovePersonalInfoOnSave;
        settings.EmbedTrueTypeFonts = operation.EmbedTrueTypeFonts ?? settings.EmbedTrueTypeFonts;
        settings.SaveSubsetFonts = operation.SaveSubsetFonts ?? settings.SaveSubsetFonts;
        settings.AutoCompressPictures = operation.AutoCompressPictures ?? settings.AutoCompressPictures;
        settings.ShowSpecialPlaceholdersOnTitleSlide = operation.ShowSpecialPlaceholdersOnTitleSlide ?? settings.ShowSpecialPlaceholdersOnTitleSlide;
        context.ReportChanged(ElementRef.Deck);
    }

    /// <summary>Checks one side of a slide size, which may be missing.</summary>
    /// <param name="side">The side.</param>
    /// <param name="context">The context.</param>
    /// <param name="pointer">The relative pointer of the side.</param>
    internal static void CheckSide(LengthJson? side, ValidationContext context, string pointer)
    {
        if (side is not null && side.TryResolve(context, pointer, null, out Length length))
        {
            _ = context.CheckRange(length, s_minSize, s_maxSize, pointer);
        }
    }
}
