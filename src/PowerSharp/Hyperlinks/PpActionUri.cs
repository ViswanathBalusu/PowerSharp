// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Text;
using System.Text.Unicode;

namespace PowerSharp;

/// <summary>
/// What the <c>action</c> attribute of a <c>CT_Hyperlink</c> says, parsed (spec 07 section 6.11). Which members carry a value
/// depends on <see cref="ActionType"/>; the others are <see langword="null"/> or <see langword="false"/>. A value that does
/// not parse has <see cref="HyperlinkActionType.Unknown"/> and nothing else, and the caller keeps the raw string (AP2).
/// </summary>
/// <param name="ActionType">The kind of action. <see cref="HyperlinkActionType.Url"/> never results from parsing, since a URL has no <c>action</c> value.</param>
/// <param name="CustomShowId">The <c>id</c> parameter of <c>customshow</c>.</param>
/// <param name="ReturnAfterCustomShow">The <c>return</c> parameter of <c>customshow</c>; <see langword="false"/> when it is missing.</param>
/// <param name="SlideIndex">The <c>slideindex</c> parameter of <c>hlinkpres</c>, as stored, or <see langword="null"/> when it is missing.</param>
/// <param name="SlideTitle">The <c>slidetitle</c> parameter of <c>hlinkpres</c>, percent-decoded, or <see langword="null"/> when it is missing.</param>
/// <param name="MacroName">The <c>name</c> parameter of <c>macro</c>, percent-decoded.</param>
/// <param name="OleVerb">The <c>verb</c> parameter of <c>ole</c>.</param>
/// <param name="HasExtraContent">
/// Whether the string had parameters the action does not use, repeated parameters or a fragment. Writing the parsed value
/// drops them, so a caller that must keep the file as it was keeps the raw string instead.
/// </param>
internal readonly record struct PpAction(
    HyperlinkActionType ActionType,
    uint? CustomShowId = null,
    bool ReturnAfterCustomShow = false,
    int? SlideIndex = null,
    string? SlideTitle = null,
    string? MacroName = null,
    int? OleVerb = null,
    bool HasExtraContent = false)
{
    /// <summary>Gets the result for a string that is not a known action. (A default value would be <see cref="HyperlinkActionType.NoAction"/>.)</summary>
    internal static PpAction Unrecognized => new(HyperlinkActionType.Unknown);

    /// <summary>Creates the action a hyperlink stands for.</summary>
    /// <param name="link">The hyperlink.</param>
    /// <param name="customShowId">The id of the custom show of a <see cref="HyperlinkActionType.CustomShow"/> link, which the link itself does not know.</param>
    /// <returns>The action; its <see cref="ActionType"/> is that of the link.</returns>
    internal static PpAction From(Hyperlink link, uint? customShowId = null)
    {
        ArgumentNullException.ThrowIfNull(link);
        return new PpAction(
            link.ActionType,
            customShowId,
            link.ReturnAfterCustomShow,
            link.SlideIndexInTarget,
            SlideTitle: null,
            link.MacroName,
            link.OleVerb);
    }
}

/// <summary>
/// Parser and formatter of the <c>ppaction://</c> URIs that PowerPoint stores in the <c>action</c> attribute of hyperlinks
/// (spec 07 section 6.11, SR-DOM-081, ECMA-376 Part 1 section 20.1.2.2.23). Parsing compares the scheme, the action name and the
/// parameter names ignoring case and percent-decodes parameter values; writing uses the lower-case forms of the table and
/// percent-encodes values (RFC 3986). It reads and writes strings only: it opens nothing and runs nothing (spec 07 section 8.3).
/// </summary>
internal static class PpActionUri
{
    private const string Scheme = "ppaction://";

    /// <summary>The <c>action</c> value of a link that does nothing.</summary>
    internal const string NoActionValue = "ppaction://noaction";

    /// <summary>The <c>action</c> value of a link to a slide of the presentation, which the relationship names.</summary>
    internal const string SlideJumpValue = "ppaction://hlinksldjump";

    /// <summary>The <c>action</c> value of a link to a file, which the relationship names.</summary>
    internal const string OpenFileValue = "ppaction://hlinkfile";

    /// <summary>The <c>action</c> value of a link that runs a program, which the relationship names.</summary>
    internal const string ProgramValue = "ppaction://program";

    /// <summary>The <c>action</c> value of a link that starts or stops media.</summary>
    internal const string MediaValue = "ppaction://media";

    private static readonly UTF8Encoding s_utf8 = new(encoderShouldEmitUTF8Identifier: false);

    /// <summary>
    /// Parses an <c>action</c> attribute value. The caller handles an absent or empty attribute (a URL link or none) before
    /// calling; here <see langword="null"/> and the empty string are not actions.
    /// </summary>
    /// <param name="action">The attribute value as read, not trimmed.</param>
    /// <returns>
    /// The action, or <see cref="PpAction.Unrecognized"/> for another scheme or action name, a missing or malformed required
    /// parameter, or a malformed percent-encoding.
    /// </returns>
    internal static PpAction Parse(string? action)
    {
        if (action is null || !action.StartsWith(Scheme, StringComparison.OrdinalIgnoreCase))
        {
            return PpAction.Unrecognized;
        }

        ReadOnlySpan<char> rest = action.AsSpan(Scheme.Length);
        int end = rest.IndexOfAny('?', '#');
        ReadOnlySpan<char> name = end < 0 ? rest : rest[..end];
        ReadOnlySpan<char> query = default;
        bool extra = false;
        if (end >= 0)
        {
            ReadOnlySpan<char> tail = rest[end..];
            if (tail[0] == '?')
            {
                tail = tail[1..];
                int hash = tail.IndexOf('#');
                extra = hash >= 0;
                query = hash < 0 ? tail : tail[..hash];
            }
            else
            {
                extra = true;
            }
        }

        int total = CountParameters(query);
        if (Is(name, "noaction"))
        {
            return Done(new PpAction(HyperlinkActionType.NoAction), total, 0, extra);
        }

        if (Is(name, "hlinksldjump"))
        {
            return Done(new PpAction(HyperlinkActionType.Slide), total, 0, extra);
        }

        if (Is(name, "hlinkfile"))
        {
            return Done(new PpAction(HyperlinkActionType.OpenFile), total, 0, extra);
        }

        if (Is(name, "program"))
        {
            return Done(new PpAction(HyperlinkActionType.Program), total, 0, extra);
        }

        if (Is(name, "media"))
        {
            return Done(new PpAction(HyperlinkActionType.StartStopMedia), total, 0, extra);
        }

        if (Is(name, "hlinkshowjump"))
        {
            return ParseJump(query, total, extra);
        }

        if (Is(name, "customshow"))
        {
            return ParseCustomShow(query, total, extra);
        }

        if (Is(name, "hlinkpres"))
        {
            return ParseOpenPresentation(query, total, extra);
        }

        if (Is(name, "macro"))
        {
            return ParseMacro(query, total, extra);
        }

        if (Is(name, "ole"))
        {
            return ParseOle(query, total, extra);
        }

        return PpAction.Unrecognized;
    }

    /// <summary>Writes the <c>action</c> attribute value of an action in the lower-case forms of spec 07 section 6.11.</summary>
    /// <param name="action">The action.</param>
    /// <returns>
    /// The value, or <see langword="null"/> for <see cref="HyperlinkActionType.Url"/>, which has none, and for
    /// <see cref="HyperlinkActionType.Unknown"/>, whose raw value the caller writes back.
    /// </returns>
    /// <exception cref="ArgumentException">
    /// The action lacks a value its kind requires: the id of a custom show, the name of a macro, the verb of an OLE object. A
    /// negative slide index is also refused.
    /// </exception>
    internal static string? Format(in PpAction action)
    {
        switch (action.ActionType)
        {
            case HyperlinkActionType.NoAction:
                return NoActionValue;
            case HyperlinkActionType.NextSlide:
                return JumpPrefix + "nextslide";
            case HyperlinkActionType.PreviousSlide:
                return JumpPrefix + "previousslide";
            case HyperlinkActionType.FirstSlide:
                return JumpPrefix + "firstslide";
            case HyperlinkActionType.LastSlide:
                return JumpPrefix + "lastslide";
            case HyperlinkActionType.LastViewedSlide:
                return JumpPrefix + "lastslideviewed";
            case HyperlinkActionType.EndShow:
                return JumpPrefix + "endshow";
            case HyperlinkActionType.Slide:
                return SlideJumpValue;
            case HyperlinkActionType.OpenFile:
                return OpenFileValue;
            case HyperlinkActionType.Program:
                return ProgramValue;
            case HyperlinkActionType.StartStopMedia:
                return MediaValue;
            case HyperlinkActionType.CustomShow:
                if (action.CustomShowId is not { } id)
                {
                    throw new ArgumentException("A custom-show action needs the id of the custom show.", nameof(action));
                }

                return string.Create(
                    CultureInfo.InvariantCulture,
                    $"{Scheme}customshow?id={id}&return={(action.ReturnAfterCustomShow ? "true" : "false")}");
            case HyperlinkActionType.OpenPresentation:
                return FormatOpenPresentation(action);
            case HyperlinkActionType.Macro:
                if (string.IsNullOrEmpty(action.MacroName))
                {
                    throw new ArgumentException("A macro action needs the name of the macro.", nameof(action));
                }

                return Scheme + "macro?name=" + Encode(action.MacroName);
            case HyperlinkActionType.OleVerb:
                if (action.OleVerb is not { } verb)
                {
                    throw new ArgumentException("An OLE verb action needs the verb.", nameof(action));
                }

                return string.Create(CultureInfo.InvariantCulture, $"{Scheme}ole?verb={verb}");
            default:
                return null;
        }
    }

    /// <summary>Writes the <c>action</c> attribute value of a hyperlink.</summary>
    /// <param name="link">The hyperlink.</param>
    /// <param name="customShowId">The id of the custom show of a <see cref="HyperlinkActionType.CustomShow"/> link.</param>
    /// <returns>
    /// The value; the raw action of an <see cref="HyperlinkActionType.Unknown"/> link (possibly <see langword="null"/>); or
    /// <see langword="null"/> for a <see cref="HyperlinkActionType.Url"/> link, which has no <c>action</c> attribute.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="link"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A custom-show link without <paramref name="customShowId"/>.</exception>
    internal static string? Format(Hyperlink link, uint? customShowId = null)
    {
        ArgumentNullException.ThrowIfNull(link);
        if (link.ActionType == HyperlinkActionType.Unknown)
        {
            return link.RawAction;
        }

        return Format(PpAction.From(link, customShowId));
    }

    private const string JumpPrefix = Scheme + "hlinkshowjump?jump=";

    private static string FormatOpenPresentation(in PpAction action)
    {
        if (action.SlideIndex is < 0)
        {
            throw new ArgumentException("The slide index must not be negative.", nameof(action));
        }

        string text = Scheme + "hlinkpres";
        if (action.SlideIndex is { } index)
        {
            text += string.Create(CultureInfo.InvariantCulture, $"?slideindex={index}");
            if (action.SlideTitle is { } title)
            {
                text += "&slidetitle=" + Encode(title);
            }
        }
        else if (action.SlideTitle is { } onlyTitle)
        {
            text += "?slidetitle=" + Encode(onlyTitle);
        }

        return text;
    }

    private static PpAction ParseJump(ReadOnlySpan<char> query, int total, bool extra)
    {
        if (GetParameter(query, "jump", out string jump) != ParameterState.Found)
        {
            return PpAction.Unrecognized;
        }

        HyperlinkActionType type;
        if (jump.Equals("nextslide", StringComparison.OrdinalIgnoreCase))
        {
            type = HyperlinkActionType.NextSlide;
        }
        else if (jump.Equals("previousslide", StringComparison.OrdinalIgnoreCase))
        {
            type = HyperlinkActionType.PreviousSlide;
        }
        else if (jump.Equals("firstslide", StringComparison.OrdinalIgnoreCase))
        {
            type = HyperlinkActionType.FirstSlide;
        }
        else if (jump.Equals("lastslide", StringComparison.OrdinalIgnoreCase))
        {
            type = HyperlinkActionType.LastSlide;
        }
        else if (jump.Equals("lastslideviewed", StringComparison.OrdinalIgnoreCase))
        {
            type = HyperlinkActionType.LastViewedSlide;
        }
        else if (jump.Equals("endshow", StringComparison.OrdinalIgnoreCase))
        {
            type = HyperlinkActionType.EndShow;
        }
        else
        {
            return PpAction.Unrecognized;
        }

        return Done(new PpAction(type), total, 1, extra);
    }

    private static PpAction ParseCustomShow(ReadOnlySpan<char> query, int total, bool extra)
    {
        if (GetParameter(query, "id", out string idText) != ParameterState.Found
            || !uint.TryParse(idText, NumberStyles.None, CultureInfo.InvariantCulture, out uint id))
        {
            return PpAction.Unrecognized;
        }

        bool returnAfter = false;
        int used = 1;
        ParameterState returnState = GetParameter(query, "return", out string returnText);
        if (returnState == ParameterState.Malformed)
        {
            return PpAction.Unrecognized;
        }

        if (returnState == ParameterState.Found)
        {
            if (returnText.Equals("true", StringComparison.OrdinalIgnoreCase))
            {
                returnAfter = true;
            }
            else if (!returnText.Equals("false", StringComparison.OrdinalIgnoreCase))
            {
                return PpAction.Unrecognized;
            }

            used++;
        }

        return Done(new PpAction(HyperlinkActionType.CustomShow, CustomShowId: id, ReturnAfterCustomShow: returnAfter), total, used, extra);
    }

    private static PpAction ParseOpenPresentation(ReadOnlySpan<char> query, int total, bool extra)
    {
        int used = 0;
        int? slideIndex = null;
        ParameterState indexState = GetParameter(query, "slideindex", out string indexText);
        if (indexState == ParameterState.Malformed)
        {
            return PpAction.Unrecognized;
        }

        if (indexState == ParameterState.Found)
        {
            if (!int.TryParse(indexText, NumberStyles.None, CultureInfo.InvariantCulture, out int index))
            {
                return PpAction.Unrecognized;
            }

            slideIndex = index;
            used++;
        }

        string? title = null;
        ParameterState titleState = GetParameter(query, "slidetitle", out string titleText);
        if (titleState == ParameterState.Malformed)
        {
            return PpAction.Unrecognized;
        }

        if (titleState == ParameterState.Found)
        {
            title = titleText;
            used++;
        }

        return Done(new PpAction(HyperlinkActionType.OpenPresentation, SlideIndex: slideIndex, SlideTitle: title), total, used, extra);
    }

    private static PpAction ParseMacro(ReadOnlySpan<char> query, int total, bool extra)
    {
        if (GetParameter(query, "name", out string macro) != ParameterState.Found || macro.Length == 0)
        {
            return PpAction.Unrecognized;
        }

        return Done(new PpAction(HyperlinkActionType.Macro, MacroName: macro), total, 1, extra);
    }

    private static PpAction ParseOle(ReadOnlySpan<char> query, int total, bool extra)
    {
        if (GetParameter(query, "verb", out string verbText) != ParameterState.Found
            || !int.TryParse(verbText, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int verb))
        {
            return PpAction.Unrecognized;
        }

        return Done(new PpAction(HyperlinkActionType.OleVerb, OleVerb: verb), total, 1, extra);
    }

    // A result is extra when the string had more parameters than the action reads, which includes repeated ones.
    private static PpAction Done(PpAction action, int totalParameters, int usedParameters, bool extra)
    {
        return totalParameters > usedParameters || extra ? action with { HasExtraContent = true } : action;
    }

    private static bool Is(ReadOnlySpan<char> text, string lowerCaseName)
    {
        return text.Equals(lowerCaseName, StringComparison.OrdinalIgnoreCase);
    }

    // Number of non-empty "&"-separated segments of the query.
    private static int CountParameters(ReadOnlySpan<char> query)
    {
        int count = 0;
        while (!query.IsEmpty)
        {
            int amp = query.IndexOf('&');
            ReadOnlySpan<char> segment = amp < 0 ? query : query[..amp];
            if (!segment.IsEmpty)
            {
                count++;
            }

            query = amp < 0 ? default : query[(amp + 1)..];
        }

        return count;
    }

    private enum ParameterState
    {
        Missing,
        Found,
        Malformed,
    }

    // Finds the first parameter with the name (ignoring case) and percent-decodes its value. A value that is not valid
    // percent-encoded UTF-8 is Malformed, which is not the same as Missing: an optional parameter that is malformed makes the
    // whole action unrecognized.
    private static ParameterState GetParameter(ReadOnlySpan<char> query, string name, out string value)
    {
        while (!query.IsEmpty)
        {
            int amp = query.IndexOf('&');
            ReadOnlySpan<char> segment = amp < 0 ? query : query[..amp];
            query = amp < 0 ? default : query[(amp + 1)..];
            int equals = segment.IndexOf('=');
            ReadOnlySpan<char> key = equals < 0 ? segment : segment[..equals];
            if (key.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                return TryDecode(equals < 0 ? default : segment[(equals + 1)..], out value) ? ParameterState.Found : ParameterState.Malformed;
            }
        }

        value = string.Empty;
        return ParameterState.Missing;
    }

    // Percent-decodes as UTF-8. A literal non-ASCII character is accepted; a "%" without two hex digits, a lone surrogate or
    // bytes that are not UTF-8 make the value malformed.
    private static bool TryDecode(ReadOnlySpan<char> text, out string value)
    {
        if (text.IndexOf('%') < 0 && text.IndexOfAnyInRange('\uD800', '\uDFFF') < 0)
        {
            value = text.ToString();
            return true;
        }

        Span<byte> bytes = text.Length <= 256 ? stackalloc byte[text.Length * 3] : new byte[text.Length * 3];
        int count = 0;
        for (int i = 0; i < text.Length;)
        {
            char c = text[i];
            if (c == '%')
            {
                if (i + 2 >= text.Length || !char.IsAsciiHexDigit(text[i + 1]) || !char.IsAsciiHexDigit(text[i + 2]))
                {
                    value = string.Empty;
                    return false;
                }

                bytes[count++] = (byte)((HexValue(text[i + 1]) << 4) | HexValue(text[i + 2]));
                i += 3;
            }
            else
            {
                if (Rune.DecodeFromUtf16(text[i..], out Rune rune, out int consumed) != System.Buffers.OperationStatus.Done)
                {
                    value = string.Empty;
                    return false;
                }

                count += rune.EncodeToUtf8(bytes[count..]);
                i += consumed;
            }
        }

        ReadOnlySpan<byte> utf8 = bytes[..count];
        if (!Utf8.IsValid(utf8))
        {
            value = string.Empty;
            return false;
        }

        value = s_utf8.GetString(utf8);
        return true;
    }

    private static int HexValue(char c)
    {
        return c <= '9' ? c - '0' : (c | 0x20) - 'a' + 10;
    }

    // Percent-encodes everything except the unreserved characters of RFC 3986, as UTF-8 with upper-case hex digits.
    private static string Encode(string text)
    {
        StringBuilder builder = new(text.Length);
        Span<byte> buffer = stackalloc byte[4];
        foreach (Rune rune in text.EnumerateRunes())
        {
            if (rune.IsAscii && (char.IsAsciiLetterOrDigit((char)rune.Value) || rune.Value is '-' or '.' or '_' or '~'))
            {
                builder.Append((char)rune.Value);
                continue;
            }

            int length = rune.EncodeToUtf8(buffer);
            for (int i = 0; i < length; i++)
            {
                builder.Append('%');
                builder.Append(HexDigit(buffer[i] >> 4));
                builder.Append(HexDigit(buffer[i] & 0xF));
            }
        }

        return builder.ToString();
    }

    private static char HexDigit(int value)
    {
        return (char)(value < 10 ? '0' + value : 'A' + value - 10);
    }
}
