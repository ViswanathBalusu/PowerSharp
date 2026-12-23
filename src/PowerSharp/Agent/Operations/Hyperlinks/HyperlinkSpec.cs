// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.RichText;

namespace PowerSharp.AgentInterface.Operations.Hyperlinks;

/// <summary>What a hyperlink does (spec 07 section 12.3).</summary>
[JsonConverter(typeof(HyperlinkKindConverter))]
public enum HyperlinkKind
{
    /// <summary>Opens a URL.</summary>
    Url,

    /// <summary>Jumps to a slide.</summary>
    Slide,

    /// <summary>Jumps to the first slide.</summary>
    FirstSlide,

    /// <summary>Jumps to the last slide.</summary>
    LastSlide,

    /// <summary>Jumps to the next slide.</summary>
    NextSlide,

    /// <summary>Jumps to the previous slide.</summary>
    PreviousSlide,

    /// <summary>Jumps to the slide shown last.</summary>
    LastViewedSlide,

    /// <summary>The same as <see cref="LastViewedSlide"/>, as the operations on shapes name it.</summary>
    LastViewed,

    /// <summary>Ends the show.</summary>
    EndShow,

    /// <summary>Runs a custom show.</summary>
    CustomShow,

    /// <summary>Opens a file.</summary>
    File,

    /// <summary>Opens another presentation.</summary>
    Presentation,

    /// <summary>Runs a macro.</summary>
    Macro,

    /// <summary>Runs a program.</summary>
    Program,

    /// <summary>Runs a verb of an embedded object.</summary>
    OleVerb,

    /// <summary>Starts or stops media.</summary>
    Media,

    /// <summary>Does nothing; a sound may still play.</summary>
    None,
}

internal sealed class HyperlinkKindConverter() : JsonStringEnumConverter<HyperlinkKind>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

/// <summary>Which color a hyperlink text takes.</summary>
[JsonConverter(typeof(HyperlinkColorConverter))]
public enum HyperlinkColor
{
    /// <summary>The hyperlink color of the theme.</summary>
    Theme,

    /// <summary>The color of the text.</summary>
    Text,
}

internal sealed class HyperlinkColorConverter() : JsonStringEnumConverter<HyperlinkColor>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

/// <summary>Where a link leads (spec 07 section 12.3). <c>action</c> may be left out when only <c>url</c> or only <c>slide</c> is given.</summary>
public sealed record HyperlinkSpec
{
    /// <summary>Gets the action.</summary>
    public HyperlinkKind? Action { get; init; }

    /// <summary>Gets the URL.</summary>
    public string? Url { get; init; }

    /// <summary>Gets the ref of the slide.</summary>
    public string? Slide { get; init; }

    /// <summary>Gets the ID of the custom show.</summary>
    public uint? CustomShow { get; init; }

    /// <summary>Gets whether the show returns after the custom show.</summary>
    public bool? ReturnAfter { get; init; }

    /// <summary>Gets the path of a file, presentation or program.</summary>
    public string? Path { get; init; }

    /// <summary>Gets the slide index in the other presentation.</summary>
    public int? SlideIndex { get; init; }

    /// <summary>Gets the name of the macro.</summary>
    public string? Macro { get; init; }

    /// <summary>Gets the number of the OLE verb.</summary>
    public int? Verb { get; init; }

    /// <summary>Gets the tooltip.</summary>
    public string? Tooltip { get; init; }

    /// <summary>Gets the target frame.</summary>
    public string? TargetFrame { get; init; }

    /// <summary>Gets whether the link is added to the history.</summary>
    public bool? History { get; init; }

    /// <summary>Gets whether the object is highlighted when the link is followed.</summary>
    public bool? HighlightClick { get; init; }

    /// <summary>Gets whether sounds stop.</summary>
    public bool? EndSounds { get; init; }

    /// <summary>Gets the blob ref of a WAV sound.</summary>
    public string? Sound { get; init; }

    /// <summary>Gets the color of hyperlink text.</summary>
    public HyperlinkColor? ColorSource { get; init; }

    /// <summary>Gets whether <c>javascript</c>, <c>vbscript</c> and <c>data</c> URLs are accepted.</summary>
    public bool? AllowUnsafeScheme { get; init; }

    /// <summary>Gets the action, given or implied by the one of url and slide that is set.</summary>
    internal HyperlinkKind? Effective => Action ?? (Url is not null && Slide is null ? HyperlinkKind.Url : Slide is not null && Url is null ? HyperlinkKind.Slide : null);

    // The members that do not belong to the action, or the one it needs.
    internal string? Mismatch(HyperlinkKind kind)
    {
        (string Name, bool Given, bool Fits, bool Required)[] members =
        [
            ("url", Url is not null, kind == HyperlinkKind.Url, kind == HyperlinkKind.Url),
            ("slide", Slide is not null, kind == HyperlinkKind.Slide, kind == HyperlinkKind.Slide),
            ("customShow", CustomShow is not null, kind == HyperlinkKind.CustomShow, kind == HyperlinkKind.CustomShow),
            ("returnAfter", ReturnAfter is not null, kind == HyperlinkKind.CustomShow, false),
            ("path", Path is not null, kind is HyperlinkKind.File or HyperlinkKind.Presentation or HyperlinkKind.Program, kind is HyperlinkKind.File or HyperlinkKind.Presentation or HyperlinkKind.Program),
            ("slideIndex", SlideIndex is not null, kind == HyperlinkKind.Presentation, false),
            ("macro", Macro is not null, kind == HyperlinkKind.Macro, kind == HyperlinkKind.Macro),
            ("verb", Verb is not null, kind == HyperlinkKind.OleVerb, kind == HyperlinkKind.OleVerb),
            ("allowUnsafeScheme", AllowUnsafeScheme is not null, kind == HyperlinkKind.Url, false),
        ];
        foreach ((string name, bool given, bool fits, bool required) in members)
        {
            if (given && !fits)
            {
                return name + " does not belong to this action.";
            }

            if (required && !given)
            {
                return "This action needs " + name + ".";
            }
        }

        return Url is { Length: 0 } || Path is { Length: 0 } || Macro is { Length: 0 } ? "The text is empty." : SlideIndex < 1 || Verb < 0 ? "slideIndex starts at 1 and verb at 0." : null;
    }
}
