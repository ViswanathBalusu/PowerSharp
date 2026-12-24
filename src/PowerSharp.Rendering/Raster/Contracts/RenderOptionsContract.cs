// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.Raster.Contracts;

/// <summary>
/// The part of <see cref="RenderOptions"/> that has a JSON form (FR-RAS-400): what the pages show, their colors and ink. Fonts, resolvers, sinks, overlays, clocks,
/// caches and contributors are objects of the calling program and have none.
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class RenderOptionsContract
{
    private static readonly RenderOptions s_defaults = new();

    public PageLayoutContract? PageLayout { get; set; }

    public bool? IncludeHiddenSlides { get; set; }

    public OutputColorMode? ColorMode { get; set; }

    public InkOptionsContract? Ink { get; set; }

    /// <summary>Makes the contract of options, or <see langword="null"/> when all that it can say is the default.</summary>
    internal static RenderOptionsContract? From(RenderOptions options)
    {
        var contract = new RenderOptionsContract
        {
            PageLayout = options.PageLayout == s_defaults.PageLayout ? null : PageLayoutContract.From(options.PageLayout),
            IncludeHiddenSlides = ContractValues.Set(options.IncludeHiddenSlides, s_defaults.IncludeHiddenSlides),
            ColorMode = ContractValues.Set(options.ColorMode, s_defaults.ColorMode),
            Ink = options.Ink == s_defaults.Ink ? null : InkOptionsContract.From(options.Ink),
        };
        return contract is { PageLayout: null, IncludeHiddenSlides: null, ColorMode: null, Ink: null } ? null : contract;
    }

    internal RenderOptions ToOptions()
    {
        return new RenderOptions
        {
            PageLayout = PageLayout?.ToOptions() ?? s_defaults.PageLayout,
            IncludeHiddenSlides = IncludeHiddenSlides ?? s_defaults.IncludeHiddenSlides,
            ColorMode = ColorMode ?? s_defaults.ColorMode,
            Ink = Ink?.ToOptions() ?? s_defaults.Ink,
        };
    }
}

/// <summary>The JSON form of <see cref="InkRenderOptions"/>.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class InkOptionsContract
{
    public bool? HideInk { get; set; }

    public bool? InterpretMaskAsOpacity { get; set; }

    internal static InkOptionsContract From(InkRenderOptions options)
    {
        return new InkOptionsContract { HideInk = ContractValues.Set(options.HideInk, false), InterpretMaskAsOpacity = ContractValues.Set(options.InterpretMaskAsOpacity, false) };
    }

    internal InkRenderOptions ToOptions()
    {
        return new InkRenderOptions(HideInk ?? false, InterpretMaskAsOpacity ?? false);
    }
}

/// <summary>The JSON form of <see cref="PageLayoutOptions"/>: an object whose <c>type</c> names the layout.</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(SlideLayoutContract), "slide")]
[JsonDerivedType(typeof(NotesLayoutContract), "notes")]
[JsonDerivedType(typeof(HandoutLayoutContract), "handout")]
internal abstract class PageLayoutContract
{
    internal abstract PageLayoutOptions ToOptions();

    internal static PageLayoutContract From(PageLayoutOptions options)
    {
        return options switch
        {
            SlidePageLayout slide => new SlideLayoutContract
            {
                Comments = ContractValues.Set(slide.Comments, CommentsPlacement.None),
                CommentsArea = CommentsAreaContract.From(slide.CommentsArea),
            },
            NotesPageLayout notes => NotesLayoutContract.From(notes),
            HandoutPageLayout handout => HandoutLayoutContract.From(handout),
            _ => throw new ArgumentException("The page layout is not known.", nameof(options)),
        };
    }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class SlideLayoutContract : PageLayoutContract
{
    public CommentsPlacement? Comments { get; set; }

    public CommentsAreaContract? CommentsArea { get; set; }

    internal override PageLayoutOptions ToOptions()
    {
        return new SlidePageLayout { Comments = Comments ?? CommentsPlacement.None, CommentsArea = CommentsArea?.ToOptions() ?? new CommentsAreaOptions() };
    }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class NotesLayoutContract : PageLayoutContract
{
    private static readonly NotesPageLayout s_defaults = new();

    public NotesPageSource? Source { get; set; }

    public NotesPlacement? Notes { get; set; }

    public bool? ContinueLongNotes { get; set; }

    public CommentsPlacement? Comments { get; set; }

    public CommentsAreaContract? CommentsArea { get; set; }

    internal static NotesLayoutContract From(NotesPageLayout options)
    {
        return new NotesLayoutContract
        {
            Source = ContractValues.Set(options.Source, s_defaults.Source),
            Notes = ContractValues.Set(options.Notes, s_defaults.Notes),
            ContinueLongNotes = ContractValues.Set(options.ContinueLongNotes, s_defaults.ContinueLongNotes),
            Comments = ContractValues.Set(options.Comments, s_defaults.Comments),
            CommentsArea = CommentsAreaContract.From(options.CommentsArea),
        };
    }

    internal override PageLayoutOptions ToOptions()
    {
        return new NotesPageLayout
        {
            Source = Source ?? s_defaults.Source,
            Notes = Notes ?? s_defaults.Notes,
            ContinueLongNotes = ContinueLongNotes ?? s_defaults.ContinueLongNotes,
            Comments = Comments ?? s_defaults.Comments,
            CommentsArea = CommentsArea?.ToOptions() ?? new CommentsAreaOptions(),
        };
    }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class HandoutLayoutContract : PageLayoutContract
{
    private static readonly HandoutPageLayout s_defaults = new();

    public HandoutKind? Kind { get; set; }

    public bool? FrameSlides { get; set; }

    public bool? PrintSlideNumbers { get; set; }

    public bool? IncludeCommentPages { get; set; }

    public PageSizeContract? PageSize { get; set; }

    internal static HandoutLayoutContract From(HandoutPageLayout options)
    {
        return new HandoutLayoutContract
        {
            Kind = ContractValues.Set(options.Kind, s_defaults.Kind),
            FrameSlides = ContractValues.Set(options.FrameSlides, s_defaults.FrameSlides),
            PrintSlideNumbers = ContractValues.Set(options.PrintSlideNumbers, s_defaults.PrintSlideNumbers),
            IncludeCommentPages = ContractValues.Set(options.IncludeCommentPages, s_defaults.IncludeCommentPages),
            PageSize = options.PageSize is { } size ? new PageSizeContract { Width = LengthJson.FromEmu(size.Width.Emu), Height = LengthJson.FromEmu(size.Height.Emu) } : null,
        };
    }

    internal override PageLayoutOptions ToOptions()
    {
        return new HandoutPageLayout
        {
            Kind = Kind ?? s_defaults.Kind,
            FrameSlides = FrameSlides ?? s_defaults.FrameSlides,
            PrintSlideNumbers = PrintSlideNumbers ?? s_defaults.PrintSlideNumbers,
            IncludeCommentPages = IncludeCommentPages ?? s_defaults.IncludeCommentPages,
            PageSize = PageSize is { } size ? new Size2D(ContractLengths.Read(size.Width), ContractLengths.Read(size.Height)) : null,
        };
    }
}

/// <summary>The size of a page.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class PageSizeContract
{
    [JsonRequired]
    public LengthJson Width { get; set; } = null!;

    [JsonRequired]
    public LengthJson Height { get; set; } = null!;
}

/// <summary>The JSON form of <see cref="CommentsAreaOptions"/>.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class CommentsAreaContract
{
    private static readonly CommentsAreaOptions s_defaults = new();

    public LengthJson? Width { get; set; }

    public ColorValueJson? Background { get; set; }

    public bool? ShowCommentsWithoutAuthor { get; set; }

    public bool? IncludeReplies { get; set; }

    public bool? MarkersOnSlide { get; set; }

    internal static CommentsAreaContract? From(CommentsAreaOptions options)
    {
        return options == s_defaults ? null : new CommentsAreaContract
        {
            Width = options.Width is { } width ? LengthJson.FromEmu(width.Emu) : null,
            Background = options.Background is { } color ? ColorValueJson.FromColor(color) : null,
            ShowCommentsWithoutAuthor = ContractValues.Set(options.ShowCommentsWithoutAuthor, s_defaults.ShowCommentsWithoutAuthor),
            IncludeReplies = ContractValues.Set(options.IncludeReplies, s_defaults.IncludeReplies),
            MarkersOnSlide = ContractValues.Set(options.MarkersOnSlide, s_defaults.MarkersOnSlide),
        };
    }

    internal CommentsAreaOptions ToOptions()
    {
        return new CommentsAreaOptions(
            Width is { } width ? ContractLengths.Read(width) : null,
            Background?.Color,
            ShowCommentsWithoutAuthor ?? s_defaults.ShowCommentsWithoutAuthor,
            IncludeReplies ?? s_defaults.IncludeReplies,
            MarkersOnSlide ?? s_defaults.MarkersOnSlide);
    }
}

internal static class ContractLengths
{
    /// <summary>Reads a length; there is nothing here that a percent could be a part of.</summary>
    internal static Length Read(LengthJson value)
    {
        return value?.AbsoluteLength is { Emu: > 0 } length ? length : throw new JsonException("The length must be positive and must not be a percent.");
    }
}
