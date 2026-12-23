// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using PowerSharp.Graphics.Tags;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Diagnostics;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Scene;

/// <summary>The result of mapping a hyperlink: a target, or nothing, with the diagnostic to report if something was dropped.</summary>
internal readonly record struct MappedLink(LinkTarget? Target, DiagnosticDescriptor? Dropped = null);

/// <summary>A hyperlink of a page that has no region in the display list, with the diagnostic that says why.</summary>
internal sealed record DroppedLink(Hyperlink Hyperlink, DiagnosticDescriptor Reason);

/// <summary>
/// Maps click hyperlinks of the model to link targets (spec 24 section 6.16, FR-SCN-400 to FR-SCN-402). Hover hyperlinks are never mapped;
/// sounds do not change a target, and a tooltip becomes its screen tip.
/// </summary>
internal static class LinkTargetMapper
{
    private const string MailScheme = "mailto:";
    private const string Unreserved = "-._~";
    private const string AddressCharacters = "-._~!$'()*+,;@";

    /// <summary>Maps the click hyperlink of a shape.</summary>
    internal static MappedLink MapClick(Shape shape, OutputPages pages, bool allowScriptLinks)
    {
        return shape.ClickAction is { } link ? MapLink(link, pages, allowScriptLinks) : default;
    }

    /// <summary>Maps the click hyperlink of a shape or run and reports what is dropped (PS2406, PS2407).</summary>
    internal static LinkTarget? Resolve(Hyperlink link, PageBuildState page, string elementRef)
    {
        MappedLink mapping = MapLink(link, page.Request.Output, page.Options.AllowScriptLinks);
        if (mapping.Dropped is { } descriptor)
        {
            page.DroppedLinks.Add(new DroppedLink(link, descriptor));
            page.ReportOnce(descriptor, elementRef, elementRef);
        }

        return mapping.Target;
    }

    /// <summary>Maps a hyperlink.</summary>
    /// <param name="link">The hyperlink.</param>
    /// <param name="pages">The pages of the output.</param>
    /// <param name="allowScriptLinks">Whether <c>javascript:</c> URIs are kept.</param>
    internal static MappedLink MapLink(Hyperlink link, OutputPages pages, bool allowScriptLinks)
    {
        ArgumentNullException.ThrowIfNull(link);
        ArgumentNullException.ThrowIfNull(pages);
        string? tip = link.Tooltip;
        return link.ActionType switch
        {
            HyperlinkActionType.Url => MapUrl(link.Url, tip, allowScriptLinks),
            HyperlinkActionType.OpenFile or HyperlinkActionType.OpenPresentation => MapUrl(link.Path, tip, allowScriptLinks),
            HyperlinkActionType.Slide => MapSlide(link.TargetSlide, tip, pages),
            HyperlinkActionType.NextSlide => Named(NamedAction.NextPage, tip),
            HyperlinkActionType.PreviousSlide or HyperlinkActionType.LastViewedSlide => Named(NamedAction.PreviousPage, tip),
            HyperlinkActionType.FirstSlide => Named(NamedAction.FirstPage, tip),
            HyperlinkActionType.LastSlide => Named(NamedAction.LastPage, tip),
            HyperlinkActionType.EndShow => Named(NamedAction.EndShow, tip),
            HyperlinkActionType.Program or HyperlinkActionType.Macro or HyperlinkActionType.OleVerb => Unsafe(),

            // An action that is not known is never run; without an action the target of the relationship is an ordinary one.
            HyperlinkActionType.Unknown => link.RawAction is null ? MapUrl(link.RawTarget, tip, allowScriptLinks) : Unsafe(),
            _ => default,
        };
    }

    private static MappedLink Named(NamedAction action, string? tip)
    {
        return new MappedLink(LinkTarget.ToAction(action, tip));
    }

    private static MappedLink Unsafe()
    {
        return new MappedLink(null, DiagnosticDescriptors.UnsafeLinkDropped);
    }

    private static MappedLink MapSlide(Slide? slide, string? tip, OutputPages pages)
    {
        return slide is not null && pages.TryFind(slide, out int page)
            ? new MappedLink(LinkTarget.ToPage(page, tip))
            : new MappedLink(null, DiagnosticDescriptors.LinkTargetExcluded);
    }

    private static MappedLink MapUrl(string? url, string? tip, bool allowScriptLinks)
    {
        if (string.IsNullOrEmpty(url))
        {
            return default;
        }

        if (HyperlinkUrl.HasUnsafeScheme(url))
        {
            return allowScriptLinks && IsScript(url) ? new MappedLink(LinkTarget.ToUri(url, tip)) : Unsafe();
        }

        if (!url.StartsWith(MailScheme, StringComparison.OrdinalIgnoreCase))
        {
            return new MappedLink(LinkTarget.ToUri(url, tip));
        }

        string rest = url[MailScheme.Length..];
        int query = rest.IndexOf('?', StringComparison.Ordinal);
        string address = System.Uri.UnescapeDataString(query < 0 ? rest : rest[..query]);
        string? subject = query < 0
            ? null
            : rest[(query + 1)..].Split('&')
                .Where(static part => part.StartsWith("subject=", StringComparison.OrdinalIgnoreCase))
                .Select(static part => System.Uri.UnescapeDataString(part["subject=".Length..]))
                .FirstOrDefault();
        return new MappedLink(LinkTarget.ToEmail(address, subject, tip));
    }

    // Only javascript: can be allowed; the other unsafe schemes are always dropped. Browsers skip blanks and controls inside a scheme.
    private static bool IsScript(string url)
    {
        return string.Concat(url.Where(static c => c > ' ')).StartsWith("javascript:", StringComparison.OrdinalIgnoreCase);
    }

    // The URIs that exporters write for links (spec 27 FR-PDF-231, FR-PDF-234, spec 28 FR-XPS-091). Links come from untrusted decks.

    /// <summary>Converts an IRI to a 7-bit URI by percent-encoding (RFC 3987 section 3.1).</summary>
    /// <param name="target">The target of the link.</param>
    /// <returns>The URI, or <see langword="null"/> for an empty target and for <c>javascript:</c>, <c>vbscript:</c> and <c>data:</c>.</returns>
    public static string? ToUri(string target)
    {
        string trimmed = target.Trim();
        if (trimmed.Length == 0 || HasForbiddenScheme(trimmed))
        {
            return null;
        }

        var uri = new StringBuilder(trimmed.Length);
        foreach (byte value in Encoding.UTF8.GetBytes(trimmed))
        {
            // Blanks, controls, bytes above ASCII and the delimiters that URIs exclude; an existing escape stays.
            if (value is <= 0x20 or >= 0x7F || "\"<>\\^`{|}".Contains((char)value, StringComparison.Ordinal))
            {
                Escape(uri, value);
            }
            else
            {
                _ = uri.Append((char)value);
            }
        }

        return uri.ToString();
    }

    /// <summary>Makes a <c>mailto:</c> URI (RFC 6068).</summary>
    /// <param name="address">The address, not encoded.</param>
    /// <param name="subject">The subject, not encoded, or <see langword="null"/>.</param>
    /// <returns>The URI.</returns>
    public static string ToMailto(string address, string? subject)
    {
        var uri = new StringBuilder("mailto:");
        Encode(uri, address, AddressCharacters);
        if (!string.IsNullOrEmpty(subject))
        {
            _ = uri.Append("?subject=");
            Encode(uri, subject, Unreserved);
        }

        return uri.ToString();
    }

    // Browsers skip blanks and controls inside a scheme, so they do not hide one.
    private static bool HasForbiddenScheme(string target)
    {
        var scheme = new StringBuilder(12);
        foreach (char character in target)
        {
            if (character <= ' ' || char.IsWhiteSpace(character) || char.IsControl(character))
            {
                continue;
            }

            if (character == ':')
            {
                string name = scheme.ToString();
                return name.Equals("javascript", StringComparison.OrdinalIgnoreCase)
                    || name.Equals("vbscript", StringComparison.OrdinalIgnoreCase)
                    || name.Equals("data", StringComparison.OrdinalIgnoreCase);
            }

            if (scheme.Length > 10)
            {
                return false;
            }

            _ = scheme.Append(character);
        }

        return false;
    }

    private static void Encode(StringBuilder uri, string text, string kept)
    {
        foreach (byte value in Encoding.UTF8.GetBytes(text))
        {
            if (char.IsAsciiLetterOrDigit((char)value) || kept.Contains((char)value, StringComparison.Ordinal))
            {
                _ = uri.Append((char)value);
            }
            else
            {
                Escape(uri, value);
            }
        }
    }

    private static void Escape(StringBuilder uri, byte value)
    {
        _ = uri.Append('%').Append(value.ToString("X2", CultureInfo.InvariantCulture));
    }
}
