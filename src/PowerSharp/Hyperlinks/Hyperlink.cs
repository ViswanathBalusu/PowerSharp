// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp;

/// <summary>
/// One hyperlink or action of a shape or a text run: what happens when it is clicked or hovered (spec 07 section 4.12,
/// FR-DOM-220..222, <c>CT_Hyperlink</c> of ECMA-376 Part 1 section 20.1.2.2.23). It is an immutable value: shapes and text runs
/// hold one in their <c>HyperlinkClick</c> and <c>HyperlinkHover</c> properties, and changing a link means assigning another
/// value, for example <c>link with { Tooltip = "…" }</c>.
/// </summary>
/// <remarks>
/// <para>
/// The static members create every action of spec 07 section 6.11. <see cref="ActionType"/> says which of the properties
/// <see cref="Url"/>, <see cref="TargetSlide"/>, <see cref="ReturnAfterCustomShow"/>, <see cref="Path"/>,
/// <see cref="SlideIndexInTarget"/>, <see cref="MacroName"/>, <see cref="OleVerb"/>, <see cref="RawAction"/> and
/// <see cref="RawTarget"/> carries a value; the others are <see langword="null"/> or <see langword="false"/>. A link that
/// the file stores with an action this version does not know is <see cref="HyperlinkActionType.Unknown"/> and keeps the raw
/// action and target so that saving writes them back unchanged (AP2).
/// </para>
/// <para>
/// A hyperlink is data: PowerSharp never opens a URL or a file, runs a program or a macro, or invokes an OLE verb (spec 07
/// section 8.3). <see cref="ToUrl"/> rejects the schemes <c>javascript</c>, <c>vbscript</c> and <c>data</c> unless the caller
/// allows them (FR-DOM-228).
/// </para>
/// <para>
/// A slide target must belong to the presentation of the shape that holds the link; the shape checks that when the link is
/// assigned (FR-DOM-225, T07.07.04), because a link value does not know its presentation. Records compare by value, a slide
/// target by reference and a sound by content.
/// </para>
/// <para>
/// <see cref="IsValidUri"/> and <see cref="Classify"/> (FR-DOM-223, FR-DOM-229) use <c>HyperlinkUrl</c>; the parser and
/// formatter of the <c>action</c> attribute is <c>PpActionUri</c> (T07.07.02).
/// </para>
/// <para>
/// Not yet here, with their owners: the PPTX mapping (T07.07.05). The agent operation is T07.20.06 and the lint rule PSL0710
/// is T07.21.03.
/// </para>
/// </remarks>
public sealed record Hyperlink
{
    private static readonly Hyperlink s_none = new(HyperlinkActionType.NoAction);
    private static readonly Hyperlink s_nextSlide = new(HyperlinkActionType.NextSlide);
    private static readonly Hyperlink s_previousSlide = new(HyperlinkActionType.PreviousSlide);
    private static readonly Hyperlink s_firstSlide = new(HyperlinkActionType.FirstSlide);
    private static readonly Hyperlink s_lastSlide = new(HyperlinkActionType.LastSlide);
    private static readonly Hyperlink s_lastViewedSlide = new(HyperlinkActionType.LastViewedSlide);
    private static readonly Hyperlink s_endShow = new(HyperlinkActionType.EndShow);
    private static readonly Hyperlink s_startStopMedia = new(HyperlinkActionType.StartStopMedia);

    private Hyperlink(HyperlinkActionType actionType)
    {
        ActionType = actionType;
    }

    /// <summary>Makes a link of the same kind with other texts. A text that the link does not have stays <see langword="null"/>.</summary>
    /// <param name="address">Rewrites the URL, the path, and the raw action and target of an unknown link.</param>
    /// <param name="text">Rewrites the tooltip, the target frame, the macro name and the title of the target slide.</param>
    /// <returns>The link.</returns>
    internal Hyperlink Rewrite(Func<string, string> address, Func<string, string> text)
    {
        return this with
        {
            Url = Url is null ? null : address(Url),
            Path = Path is null ? null : address(Path),
            RawAction = RawAction is null ? null : address(RawAction),
            RawTarget = RawTarget is null ? null : address(RawTarget),
            MacroName = MacroName is null ? null : text(MacroName),
            Tooltip = Tooltip is null ? null : text(Tooltip),
            TargetFrame = TargetFrame is null ? null : text(TargetFrame),
            SlideTitleInTarget = string.IsNullOrEmpty(SlideTitleInTarget) ? SlideTitleInTarget : text(SlideTitleInTarget),
        };
    }

    /// <summary>Gets the kind of action (FR-DOM-222).</summary>
    public HyperlinkActionType ActionType { get; }

    /// <summary>
    /// Gets the URL of a <see cref="HyperlinkActionType.Url"/> link exactly as given: an absolute or relative reference or a
    /// <c>mailto:</c> address, never altered, trimmed or normalized (FR-DOM-223). <see langword="null"/> for other actions.
    /// </summary>
    public string? Url { get; private init; }

    /// <summary>Gets the slide a <see cref="HyperlinkActionType.Slide"/> link jumps to, or <see langword="null"/> for other actions.</summary>
    public Slide? TargetSlide { get; private init; }

    /// <summary>Gets the custom show a <see cref="HyperlinkActionType.CustomShow"/> link starts, or <see langword="null"/> for other actions.</summary>
    public CustomShow? TargetCustomShow => CustomShowTarget as CustomShow;

    /// <summary>
    /// Gets a value indicating whether a <see cref="HyperlinkActionType.CustomShow"/> link returns to the slide it started
    /// from when the custom show ends (<c>return=true</c>); <see langword="false"/> for other actions.
    /// </summary>
    public bool ReturnAfterCustomShow { get; private init; }

    /// <summary>
    /// Gets the path of the file, presentation or program of an <see cref="HyperlinkActionType.OpenFile"/>,
    /// <see cref="HyperlinkActionType.OpenPresentation"/> or <see cref="HyperlinkActionType.Program"/> link as given, or
    /// <see langword="null"/> for other actions. It is data; nothing opens or runs it.
    /// </summary>
    public string? Path { get; private init; }

    /// <summary>
    /// Gets the slide that an <see cref="HyperlinkActionType.OpenPresentation"/> link opens the other presentation at, as the
    /// <c>slideindex</c> parameter of the action stores it, or <see langword="null"/> for the start of the presentation and for
    /// other actions.
    /// </summary>
    public int? SlideIndexInTarget { get; private init; }

    /// <summary>
    /// Gets the title of the target slide that a file stores next to <see cref="SlideIndexInTarget"/>, or <see langword="null"/> when the link was not
    /// read from a file or the file has none. It is kept so that saving does not lose it.
    /// </summary>
    internal string? SlideTitleInTarget { get; init; }

    /// <summary>Gets the <c>action</c> attribute that the link was read from. It takes no part in equality, and is written only while it still says what the link says.</summary>
    internal SourceText ReadAction { get; init; }

    /// <summary>Gets the name of the macro of a <see cref="HyperlinkActionType.Macro"/> link, or <see langword="null"/> for other actions. It is data; nothing runs it.</summary>
    public string? MacroName { get; private init; }

    /// <summary>Gets the verb of an <see cref="HyperlinkActionType.OleVerb"/> link, or <see langword="null"/> for other actions.</summary>
    public int? OleVerb { get; private init; }

    /// <summary>Gets the <c>action</c> attribute of an <see cref="HyperlinkActionType.Unknown"/> link as read, or <see langword="null"/> when the file had none or for other actions.</summary>
    public string? RawAction { get; private init; }

    /// <summary>
    /// Gets the target of the relationship of an <see cref="HyperlinkActionType.Unknown"/> link as read, or
    /// <see langword="null"/> when the file had none or for other actions.
    /// </summary>
    public string? RawTarget { get; private init; }

    /// <summary>Gets or initializes the tooltip shown while the pointer is over the link (<c>tooltip</c>), or <see langword="null"/> for none.</summary>
    public string? Tooltip { get; init; }

    /// <summary>Gets or initializes the frame or window the target opens in (<c>tgtFrame</c>), or <see langword="null"/> for the default.</summary>
    public string? TargetFrame { get; init; }

    /// <summary>Gets or initializes whether following the link adds it to the navigation history (<c>history</c>). The default is <see langword="true"/>.</summary>
    public bool History { get; init; } = true;

    /// <summary>Gets or initializes whether the link is highlighted when clicked (<c>highlightClick</c>). The default is <see langword="false"/>.</summary>
    public bool HighlightClick { get; init; }

    /// <summary>Gets or initializes whether the sound that is playing stops when the link is followed (<c>endSnd</c>). The default is <see langword="false"/>.</summary>
    public bool EndSounds { get; init; }

    /// <summary>Gets or initializes the sound played when the link is followed (<c>a:snd</c>), or <see langword="null"/> for none.</summary>
    public HyperlinkSound? Sound { get; init; }

    /// <summary>Gets or initializes which color a hyperlinked text run takes. The default is <see cref="HyperlinkColorSource.Theme"/>.</summary>
    public HyperlinkColorSource ColorSource { get; init; }

    /// <summary>Gets the link that does nothing (<see cref="HyperlinkActionType.NoAction"/>).</summary>
    public static Hyperlink None => s_none;

    /// <summary>Gets the link that jumps to the next slide.</summary>
    public static Hyperlink NextSlide => s_nextSlide;

    /// <summary>Gets the link that jumps to the previous slide.</summary>
    public static Hyperlink PreviousSlide => s_previousSlide;

    /// <summary>Gets the link that jumps to the first slide.</summary>
    public static Hyperlink FirstSlide => s_firstSlide;

    /// <summary>Gets the link that jumps to the last slide.</summary>
    public static Hyperlink LastSlide => s_lastSlide;

    /// <summary>Gets the link that jumps to the slide shown last.</summary>
    public static Hyperlink LastViewedSlide => s_lastViewedSlide;

    /// <summary>Gets the link that ends the slide show.</summary>
    public static Hyperlink EndShow => s_endShow;

    /// <summary>Gets the link that starts or stops the media of the object it is on.</summary>
    public static Hyperlink StartStopMedia => s_startStopMedia;

    /// <summary>
    /// Creates a link that opens <paramref name="url"/>. The string is kept exactly as given, also when it is not a valid
    /// URI (FR-DOM-223).
    /// </summary>
    /// <param name="url">An absolute or relative URI reference or a <c>mailto:</c> address.</param>
    /// <param name="allowUnsafeScheme">
    /// <see langword="true"/> to accept the schemes <c>javascript</c>, <c>vbscript</c> and <c>data</c>, which are refused by
    /// default (FR-DOM-228).
    /// </param>
    /// <returns>The link.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="url"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="url"/> is empty (use <see cref="None"/>), or it has an unsafe scheme and
    /// <paramref name="allowUnsafeScheme"/> is <see langword="false"/>. Leading control characters and spaces, and tabs and
    /// line breaks inside the scheme, do not hide a scheme from the check, because applications ignore them too.
    /// </exception>
    public static Hyperlink ToUrl(string url, bool allowUnsafeScheme = false)
    {
        ArgumentException.ThrowIfNullOrEmpty(url);
        if (!allowUnsafeScheme && HyperlinkUrl.HasUnsafeScheme(url))
        {
            throw new ArgumentException(
                "The URL has the scheme javascript, vbscript or data, which hyperlinks refuse by default (FR-DOM-228). Pass allowUnsafeScheme to keep it.",
                nameof(url));
        }

        return new Hyperlink(HyperlinkActionType.Url) { Url = url };
    }

    /// <summary>Creates a link that jumps to <paramref name="slide"/>.</summary>
    /// <param name="slide">The slide; it must belong to the presentation of the shape that holds the link.</param>
    /// <returns>The link.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="slide"/> is <see langword="null"/>.</exception>
    public static Hyperlink ToSlide(Slide slide)
    {
        ArgumentNullException.ThrowIfNull(slide);
        slide.MayBeTarget = true;
        return new Hyperlink(HyperlinkActionType.Slide) { TargetSlide = slide };
    }

    /// <summary>Creates a link that opens the file <paramref name="path"/>.</summary>
    /// <param name="path">The path or URI of the file, kept as given.</param>
    /// <returns>The link.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="path"/> is empty.</exception>
    public static Hyperlink OpenFile(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        return new Hyperlink(HyperlinkActionType.OpenFile) { Path = path };
    }

    /// <summary>Creates a link that opens another presentation, optionally at one of its slides.</summary>
    /// <param name="path">The path or URI of the presentation, kept as given.</param>
    /// <param name="slideIndex">The value of the <c>slideindex</c> parameter, or <see langword="null"/> to open at the start.</param>
    /// <returns>The link.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="path"/> is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="slideIndex"/> is negative.</exception>
    public static Hyperlink OpenPresentation(string path, int? slideIndex = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        if (slideIndex is { } index)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(index, nameof(slideIndex));
        }

        return new Hyperlink(HyperlinkActionType.OpenPresentation) { Path = path, SlideIndexInTarget = slideIndex };
    }

    /// <summary>Creates a link that runs the macro <paramref name="name"/>. PowerSharp stores the name and never runs the macro.</summary>
    /// <param name="name">The macro name, kept as given.</param>
    /// <returns>The link.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="name"/> is empty.</exception>
    public static Hyperlink RunMacro(string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        return new Hyperlink(HyperlinkActionType.Macro) { MacroName = name };
    }

    /// <summary>Creates a link that runs the program <paramref name="path"/>. PowerSharp stores the path and never runs the program.</summary>
    /// <param name="path">The path of the program, kept as given.</param>
    /// <returns>The link.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="path"/> is empty.</exception>
    public static Hyperlink RunProgram(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        return new Hyperlink(HyperlinkActionType.Program) { Path = path };
    }

    /// <summary>Creates a link that invokes a verb of the OLE object it is on. PowerSharp stores the verb and never invokes it.</summary>
    /// <param name="verb">The verb number; any value, since OLE defines negative standard verbs.</param>
    /// <returns>The link.</returns>
    public static Hyperlink InvokeOleVerb(int verb)
    {
        return new Hyperlink(HyperlinkActionType.OleVerb) { OleVerb = verb };
    }

    /// <summary>
    /// Gets a value indicating whether the link is anything but a <see cref="HyperlinkActionType.Url"/> link whose string fails
    /// the URI-reference grammar of RFC 3986 (FR-DOM-223). The string of such a link is kept exactly as given; PPTX stores it in
    /// <c>invalidUrl</c>. It is <see langword="true"/> for every other action.
    /// </summary>
    public bool IsValidUri => ActionType != HyperlinkActionType.Url || HyperlinkUrl.IsValidUri(Url);

    /// <summary>
    /// Says what following the link would reach, so that callers and the security scan can filter links without parsing URIs
    /// themselves (FR-DOM-229). Nothing is followed. Slide jumps, custom shows, media, OLE verbs and no action are
    /// <see cref="HyperlinkRisk.Internal"/>; <see cref="HyperlinkActionType.OpenFile"/> and
    /// <see cref="HyperlinkActionType.OpenPresentation"/> are <see cref="HyperlinkRisk.ExternalFile"/>, or
    /// <see cref="HyperlinkRisk.UnsafeScheme"/> when their path has an unsafe scheme; a URL is classified by its scheme
    /// (<c>javascript</c>, <c>vbscript</c> and <c>data</c> are <see cref="HyperlinkRisk.UnsafeScheme"/>; <c>file</c>, drive
    /// and UNC paths and relative references <see cref="HyperlinkRisk.ExternalFile"/>; a reference to a fragment of the same
    /// document <see cref="HyperlinkRisk.Internal"/>; anything else <see cref="HyperlinkRisk.ExternalWeb"/>). A link of an
    /// unknown action is classified by its raw target and is <see cref="HyperlinkRisk.Internal"/> without one.
    /// </summary>
    /// <returns>The risk class.</returns>
    public HyperlinkRisk Classify()
    {
        switch (ActionType)
        {
            case HyperlinkActionType.Url:
                return HyperlinkUrl.Classify(Url);
            case HyperlinkActionType.OpenFile:
            case HyperlinkActionType.OpenPresentation:
                return HyperlinkUrl.HasUnsafeScheme(Path) ? HyperlinkRisk.UnsafeScheme : HyperlinkRisk.ExternalFile;
            case HyperlinkActionType.Program:
                return HyperlinkRisk.Program;
            case HyperlinkActionType.Macro:
                return HyperlinkRisk.Macro;
            case HyperlinkActionType.Unknown:
                if (HyperlinkUrl.HasUnsafeScheme(RawAction) || HyperlinkUrl.HasUnsafeScheme(RawTarget))
                {
                    return HyperlinkRisk.UnsafeScheme;
                }

                return RawTarget is null ? HyperlinkRisk.Internal : HyperlinkUrl.Classify(RawTarget);
            default:
                return HyperlinkRisk.Internal;
        }
    }

    /// <summary>The target of a custom-show link as a node; <see cref="TargetCustomShow"/> is the public view of it.</summary>
    internal ModelNode? CustomShowTarget { get; private init; }

    /// <summary>
    /// Creates a link that starts <paramref name="show"/>. When the show is removed from the presentation, the link becomes
    /// <see cref="None"/> (FR-DOM-225, FR-DOM-263).
    /// </summary>
    /// <param name="show">The custom show; it must belong to the presentation of the shape that holds the link.</param>
    /// <param name="returnAfter">Whether the show returns to the slide it started from when the custom show ends.</param>
    /// <returns>The link.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="show"/> is <see langword="null"/>.</exception>
    public static Hyperlink ToCustomShow(CustomShow show, bool returnAfter)
    {
        return ToCustomShow((ModelNode)show, returnAfter);
    }

    /// <summary>
    /// Creates a link that starts a custom show from its node; the public overload over <see cref="CustomShow"/> calls it.
    /// </summary>
    /// <param name="show">The custom show node, which belongs to the presentation of the shape that holds the link.</param>
    /// <param name="returnAfter">Whether the show returns to the starting slide when the custom show ends.</param>
    /// <returns>The link.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="show"/> is <see langword="null"/>.</exception>
    internal static Hyperlink ToCustomShow(ModelNode show, bool returnAfter)
    {
        ArgumentNullException.ThrowIfNull(show);
        return new Hyperlink(HyperlinkActionType.CustomShow) { CustomShowTarget = show, ReturnAfterCustomShow = returnAfter };
    }

    /// <summary>
    /// Creates the link of an action this version does not know, keeping what the file said so that saving writes it back
    /// unchanged. The format readers call it (FR-DOM-222).
    /// </summary>
    /// <param name="rawAction">The <c>action</c> attribute as read, or <see langword="null"/> when there was none.</param>
    /// <param name="rawTarget">The target of the relationship as read, or <see langword="null"/> when there was none.</param>
    /// <returns>The link, with <see cref="ActionType"/> <see cref="HyperlinkActionType.Unknown"/>.</returns>
    internal static Hyperlink Unknown(string? rawAction, string? rawTarget)
    {
        return new Hyperlink(HyperlinkActionType.Unknown) { RawAction = rawAction, RawTarget = rawTarget };
    }

    /// <summary>A text of the file whose form does not make two links different.</summary>
    /// <param name="value">The text.</param>
    internal readonly struct SourceText(string? value) : IEquatable<SourceText>
    {
        /// <summary>Gets the text, or <see langword="null"/> when there is none.</summary>
        public string? Value { get; } = value;

        /// <inheritdoc/>
        public bool Equals(SourceText other)
        {
            return true;
        }

        /// <inheritdoc/>
        public override bool Equals(object? obj)
        {
            return obj is SourceText;
        }

        /// <inheritdoc/>
        public override int GetHashCode()
        {
            return 0;
        }
    }
}
