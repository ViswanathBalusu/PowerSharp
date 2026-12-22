// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Diagnostics;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Scene;

/// <summary>What a link does in an output (spec 03 section 4.8).</summary>
internal abstract record SceneLinkTarget;

/// <summary>Opens a URI, kept as the document has it.</summary>
internal sealed record UriLinkTarget(string Uri) : SceneLinkTarget;

/// <summary>Jumps to a page of the output, counted from zero.</summary>
internal sealed record PageLinkTarget(int Index) : SceneLinkTarget;

/// <summary>A jump of a slide show.</summary>
internal enum LinkAction
{
    NextPage,
    PreviousPage,
    FirstPage,
    LastPage,
    EndShow,
}

internal sealed record NamedLinkTarget(LinkAction Action) : SceneLinkTarget;

internal sealed record EmailLinkTarget(string Address, string? Subject) : SceneLinkTarget;

/// <summary>The result of mapping a hyperlink: a target, or nothing, with the diagnostic to report if something was dropped.</summary>
internal readonly record struct LinkMapping(SceneLinkTarget? Target, DiagnosticDescriptor? Dropped = null);

/// <summary>
/// Maps click hyperlinks of the model to link targets (spec 24 section 6.16, FR-SCN-400 to FR-SCN-402). Hover hyperlinks are never mapped;
/// tooltips and sounds do not change a target.
/// </summary>
internal static class LinkTargetMapper
{
    private const string MailScheme = "mailto:";

    /// <summary>Maps the click hyperlink of a shape.</summary>
    internal static LinkMapping MapClick(Shape shape, IReadOnlyList<PageRef> pages, bool allowScriptLinks)
    {
        return shape.ClickAction is { } link ? Map(link, pages, allowScriptLinks) : default;
    }

    /// <summary>Maps the click hyperlink of a shape or run and reports what is dropped (PS2406, PS2407).</summary>
    internal static SceneLinkTarget? Resolve(Hyperlink link, IReadOnlyList<PageRef> pages, PageBuildState page, string elementRef)
    {
        LinkMapping mapping = Map(link, pages, page.Options.AllowScriptLinks);
        if (mapping.Dropped is { } descriptor)
        {
            page.ReportOnce(descriptor, elementRef, elementRef);
        }

        return mapping.Target;
    }

    /// <summary>Maps a hyperlink.</summary>
    /// <param name="link">The hyperlink.</param>
    /// <param name="pages">The pages of the output, in output order.</param>
    /// <param name="allowScriptLinks">Whether <c>javascript:</c> URIs are kept.</param>
    internal static LinkMapping Map(Hyperlink link, IReadOnlyList<PageRef> pages, bool allowScriptLinks)
    {
        ArgumentNullException.ThrowIfNull(link);
        ArgumentNullException.ThrowIfNull(pages);
        return link.ActionType switch
        {
            HyperlinkActionType.Url => MapUrl(link.Url, allowScriptLinks),
            HyperlinkActionType.OpenFile or HyperlinkActionType.OpenPresentation => MapUrl(link.Path, allowScriptLinks),
            HyperlinkActionType.Slide => MapSlide(link.TargetSlide, pages),
            HyperlinkActionType.NextSlide => Named(LinkAction.NextPage),
            HyperlinkActionType.PreviousSlide or HyperlinkActionType.LastViewedSlide => Named(LinkAction.PreviousPage),
            HyperlinkActionType.FirstSlide => Named(LinkAction.FirstPage),
            HyperlinkActionType.LastSlide => Named(LinkAction.LastPage),
            HyperlinkActionType.EndShow => Named(LinkAction.EndShow),
            HyperlinkActionType.Program or HyperlinkActionType.Macro or HyperlinkActionType.OleVerb => Unsafe(),

            // An action that is not known is never run; without an action the target of the relationship is an ordinary one.
            HyperlinkActionType.Unknown => link.RawAction is null ? MapUrl(link.RawTarget, allowScriptLinks) : Unsafe(),
            _ => default,
        };
    }

    private static LinkMapping Named(LinkAction action)
    {
        return new LinkMapping(new NamedLinkTarget(action));
    }

    private static LinkMapping Unsafe()
    {
        return new LinkMapping(null, DiagnosticDescriptors.UnsafeLinkDropped);
    }

    private static LinkMapping MapSlide(Slide? slide, IReadOnlyList<PageRef> pages)
    {
        if (slide is not null && ElementRef.TryOf(slide, out ElementRef? reference))
        {
            for (int i = 0; i < pages.Count; i++)
            {
                if (pages[i].Kind == ScenePageKind.Slide && reference.Equals(pages[i].Source))
                {
                    return new LinkMapping(new PageLinkTarget(i));
                }
            }
        }

        return new LinkMapping(null, DiagnosticDescriptors.LinkTargetExcluded);
    }

    private static LinkMapping MapUrl(string? url, bool allowScriptLinks)
    {
        if (string.IsNullOrEmpty(url))
        {
            return default;
        }

        if (HyperlinkUrl.HasUnsafeScheme(url))
        {
            return allowScriptLinks && IsScript(url) ? new LinkMapping(new UriLinkTarget(url)) : Unsafe();
        }

        if (!url.StartsWith(MailScheme, StringComparison.OrdinalIgnoreCase))
        {
            return new LinkMapping(new UriLinkTarget(url));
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
        return new LinkMapping(new EmailLinkTarget(address, subject));
    }

    // Only javascript: can be allowed; the other unsafe schemes are always dropped. Browsers skip blanks and controls inside a scheme.
    private static bool IsScript(string url)
    {
        return string.Concat(url.Where(static c => c > ' ')).StartsWith("javascript:", StringComparison.OrdinalIgnoreCase);
    }
}
