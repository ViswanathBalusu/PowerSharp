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
/// Not yet here, with their owners: parsing and formatting of the <c>action</c> attribute (T07.07.02), the validity test of
/// URLs and <c>Classify</c> (T07.07.03), the custom-show target (public <c>ToCustomShow</c> and <c>TargetCustomShow</c> with
/// <c>CustomShow</c>, T07.08.04) and the PPTX mapping (T07.07.05). The agent operation is T07.20.06 and the lint rule PSL0710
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

    /// <summary>Gets the kind of action (FR-DOM-222).</summary>
    public HyperlinkActionType ActionType { get; }

    /// <summary>
    /// Gets the URL of a <see cref="HyperlinkActionType.Url"/> link exactly as given: an absolute or relative reference or a
    /// <c>mailto:</c> address, never altered, trimmed or normalized (FR-DOM-223). <see langword="null"/> for other actions.
    /// </summary>
    public string? Url { get; private init; }

    /// <summary>Gets the slide a <see cref="HyperlinkActionType.Slide"/> link jumps to, or <see langword="null"/> for other actions.</summary>
    public Slide? TargetSlide { get; private init; }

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
        if (!allowUnsafeScheme && HasUnsafeScheme(url))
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

    /// <summary>The target of a custom-show link; the public <c>TargetCustomShow</c> of <c>CustomShow</c> type follows with T07.08.04.</summary>
    internal ModelNode? CustomShowTarget { get; private init; }

    /// <summary>
    /// Creates a link that starts a custom show. Internal until <c>CustomShow</c> exists (T07.08.04), which adds the public
    /// overload of this name over it.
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

    // Whether the scheme of the string is javascript, vbscript or data. The scheme is read the way applications read it:
    // control characters and spaces before it are skipped and tabs and line breaks inside it are ignored, so that
    // "\tjava\nscript:" is found as well as "JavaScript:". A string without a valid scheme, such as a relative reference or a
    // Windows path, is not unsafe. T07.07.03 moves URL handling into HyperlinkUrl and keeps this rule.
    private static bool HasUnsafeScheme(string url)
    {
        int i = 0;
        while (i < url.Length && url[i] <= ' ')
        {
            i++;
        }

        if (i >= url.Length || !char.IsAsciiLetter(url[i]))
        {
            return false;
        }

        // The longest unsafe scheme, vbscript or javascript, has 10 letters; a longer scheme cannot be one of them.
        Span<char> scheme = stackalloc char[10];
        int length = 0;
        for (; i < url.Length; i++)
        {
            char c = url[i];
            if (c == ':')
            {
                break;
            }

            if (c is '\t' or '\r' or '\n')
            {
                continue;
            }

            if (!(char.IsAsciiLetterOrDigit(c) || c is '+' or '-' or '.') || length == scheme.Length)
            {
                return false;
            }

            scheme[length++] = c;
        }

        if (i >= url.Length)
        {
            return false;
        }

        ReadOnlySpan<char> text = scheme[..length];
        return text.Equals("javascript", StringComparison.OrdinalIgnoreCase)
            || text.Equals("vbscript", StringComparison.OrdinalIgnoreCase)
            || text.Equals("data", StringComparison.OrdinalIgnoreCase);
    }
}
