// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;
using PowerSharp.Sanitization;
using PowerSharp.Shapes;

namespace PowerSharp.SecurityScanning.Checks;

/// <summary>
/// The checks of hyperlinks (T40.26.05): scripts, files and programs behind a link, and a text that shows another domain than the address has. A finding has schemes and
/// hosts in ASCII form and never an address.
/// </summary>
internal static class HyperlinkChecks
{
    private const SecurityCheck Check = SecurityCheck.Hyperlinks;

    internal static void Run(ScanContext context)
    {
        Presentation presentation = context.Presentation;
        foreach (HyperlinkUse use in HyperlinkQuery.ReadPages(presentation, ImageUsageTracker.EnumeratePages(presentation)))
        {
            context.CancellationToken.ThrowIfCancellationRequested();
            ElementRef[] refs = ElementRef.TryParse(use.ContainerRef, out ElementRef? reference) ? [reference] : [];
            if (UnsafeSchemeOf(use.Value) is { } scheme)
            {
                ReportUnsafe(context, scheme, refs, []);
            }
            else if (use.Value.ActionType == HyperlinkActionType.Macro)
            {
                context.Findings.Add(new SecurityFinding(
                    Check, ScanContext.RulePrefix + "macroLink", DiagnosticSeverity.Warning, "The link runs a macro when it is used.", refs, null, SanitizeCategory.Macros));
            }
            else if (FindDeceptiveHosts(use) is { } hosts)
            {
                context.Findings.Add(SecurityFinding.OfCode(
                    Check,
                    "PSL4034",
                    "The text shows " + MessageText.Sanitize(hosts.Shown) + " and the link leads to " + MessageText.Sanitize(hosts.Target) + ".",
                    refs,
                    null,
                    SanitizeCategory.UnsafeLinks,
                    null,
                    new LintValue("shownHost", hosts.Shown),
                    new LintValue("targetHost", hosts.Target)));
            }
        }

        // The hyperlinks of parts that the model does not hold, whose text is not known.
        foreach (ExternalResourceInfo item in presentation.GetExternalResources())
        {
            if (item is { IsHyperlink: true, OwnerRef: null } && LinkAddress.SchemeOf(item.Target) is var scheme && LinkAddress.IsScriptOrFile(scheme))
            {
                ReportUnsafe(context, scheme, [], item.SourcePartName is null ? [] : [item.SourcePartName]);
            }
        }
    }

    /// <summary>Lists the hyperlinks of the slides, layouts, masters, notes and handouts.</summary>
    internal static IEnumerable<HyperlinkUse> UsesOf(Presentation presentation)
    {
        return ImageUsageTracker.EnumeratePages(presentation).SelectMany(static page => HyperlinkQuery.OfPage(page, null));
    }

    /// <summary>Gets the scheme of a link that runs a script or a program or opens a local file, or <see langword="null"/> for another link.</summary>
    internal static string? UnsafeSchemeOf(Hyperlink link)
    {
        if (link.ActionType == HyperlinkActionType.Program)
        {
            return "program";
        }

        foreach (string? address in (string?[])[link.Url, link.Path, link.RawTarget, link.RawAction])
        {
            if (address is not null && LinkAddress.SchemeOf(address) is var scheme && LinkAddress.IsScriptOrFile(scheme))
            {
                return scheme;
            }
        }

        return null;
    }

    /// <summary>Gets the host that the text of a link shows and the one that the link leads to when they do not belong together, or <see langword="null"/>.</summary>
    internal static (string Shown, string Target)? FindDeceptiveHosts(HyperlinkUse use)
    {
        return use.Value.Url is { } url
            && LinkAddress.HostOf(url) is { } target
            && TextOf(use) is { Length: > 0 } text
            && LinkAddress.HostShownIn(text) is { } shown
            && !LinkAddress.AreRelated(shown, target)
                ? (shown, target)
                : null;
    }

    private static void ReportUnsafe(ScanContext context, string scheme, ElementRef[] refs, string[] parts)
    {
        string what = scheme == "program" ? "The link starts a program." : "The scheme is " + MessageText.Sanitize(scheme) + ".";
        context.Findings.Add(SecurityFinding.OfCode(Check, "PSL4033", what, refs, parts, SanitizeCategory.UnsafeLinks, null, new LintValue("scheme", scheme)));
    }

    // The text that a reader takes for the link: of the runs in a row that have the same link, which formatting splits, or of the shape. The first run stands for all.
    private static string? TextOf(HyperlinkUse use)
    {
        if (use.Container is Shape shape)
        {
            return shape is ITextBodyOwner { TextBody: { } body } ? body.GetPlainText() : null;
        }

        if (use.Container is not Run { Parent: Paragraph paragraph } run)
        {
            return null;
        }

        int index = 0;
        while (!ReferenceEquals(paragraph.Items[index], run))
        {
            index++;
        }

        if (index > 0 && HasLink(paragraph.Items[index - 1], use))
        {
            return null;
        }

        var text = new StringBuilder();
        for (; index < paragraph.Items.Count && HasLink(paragraph.Items[index], use); index++)
        {
            _ = text.Append(((Run)paragraph.Items[index]).Text);
        }

        return text.ToString();
    }

    /// <summary>Lists the uses that are one link for the reader: the given one, and those of the runs behind it with the same address.</summary>
    /// <param name="use">The first use.</param>
    /// <returns>The uses.</returns>
    internal static IEnumerable<HyperlinkUse> RunsOf(HyperlinkUse use)
    {
        if (use.Container is not Run { Parent: Paragraph paragraph } run)
        {
            return [use];
        }

        return paragraph.Items.SkipWhile(item => !ReferenceEquals(item, run)).TakeWhile(item => HasLink(item, use)).Select(item => new HyperlinkUse(item, use.Trigger, use.Value));
    }

    private static bool HasLink(InlineItem item, HyperlinkUse use)
    {
        return item is Run run
            && (use.Trigger == HyperlinkTrigger.Click ? run.Properties.ClickHyperlink : run.Properties.HoverHyperlink) is { } link
            && string.Equals(link.Url, use.Value.Url, StringComparison.Ordinal);
    }
}
