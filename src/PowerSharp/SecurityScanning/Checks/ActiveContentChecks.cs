// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Objects;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Sanitization;
using PowerSharp.Security;

namespace PowerSharp.SecurityScanning.Checks;

/// <summary>The checks of ActiveX controls and of the links that lead out of the file (T40.26.04). A finding has the scheme of a link and never its address.</summary>
internal static class ActiveContentChecks
{
    // Schemes that open an application and fetch nothing.
    private static readonly string[] s_contactSchemes = ["mailto", "sms", "tel"];

    internal static void FindControls(ScanContext context)
    {
        const string Rule = ScanContext.RulePrefix + "activeXControl";
        foreach (Slide slide in context.Presentation.Slides)
        {
            foreach (ActiveXControl control in slide.ControlsOrNull ?? Enumerable.Empty<ActiveXControl>())
            {
                string classId = control.ClassId.ToString("B", CultureInfo.InvariantCulture).ToUpperInvariant();
                context.Findings.Add(new SecurityFinding(
                    SecurityCheck.ActiveXControls,
                    Rule,
                    DiagnosticSeverity.Warning,
                    "An ActiveX control of the class " + classId + " can run code when the slide is shown.",
                    [ElementRef.TryOf(control, out ElementRef? reference) ? reference : ElementRef.Of(slide)],
                    null,
                    SanitizeCategory.EmbeddedObjects,
                    null,
                    new LintValue("classId", classId)));
            }
        }

        // Controls that the model does not hold, for example those of a layout.
        string[] parts =
        [
            .. context.Presentation.PreservedContent.Parts
                .Where(static part => PptxPartTable.TryGetByContentType(part.ContentType, out PptxPartRow? row) && row.Kind == PartKind.ActiveXControl)
                .Select(static part => part.PartName),
        ];
        if (parts.Length > 0)
        {
            context.Findings.Add(new SecurityFinding(
                SecurityCheck.ActiveXControls,
                Rule,
                DiagnosticSeverity.Warning,
                "The file has parts of ActiveX controls that are not on a slide of the model; their classes were not read.",
                null,
                parts,
                SanitizeCategory.EmbeddedObjects,
                null,
                new LintValue("count", parts.Length)));
        }
    }

    internal static void FindExternalLinks(ScanContext context)
    {
        Presentation presentation = context.Presentation;
        var others = new SortedDictionary<string, LinkGroup>(StringComparer.Ordinal);
        foreach ((string kind, string target, ElementRef? reference, string? part, bool isHyperlink) in Links(presentation))
        {
            context.CancellationToken.ThrowIfCancellationRequested();
            string scheme = LinkAddress.SchemeOf(target);
            if (scheme.Length == 0 || (isHyperlink && LinkAddress.IsScriptOrFile(scheme)))
            {
                // A hyperlink to a script or a file is PSL4033, of the check of the hyperlinks.
                continue;
            }

            if (scheme != "https" && !(isHyperlink && Array.IndexOf(s_contactSchemes, scheme) >= 0))
            {
                string shown = MessageText.Sanitize(scheme);
                context.Findings.Add(SecurityFinding.OfCode(
                    SecurityCheck.ExternalLinks,
                    "PSL4032",
                    scheme == LinkAddress.Relative
                        ? "The " + kind + " has no scheme and is looked for beside the file."
                        : "The " + kind + " has the scheme " + shown + ".",
                    reference is null ? null : [reference],
                    part is null ? null : [part],
                    SanitizeCategory.ExternalLinks,
                    null,
                    new LintValue("kind", kind),
                    new LintValue("scheme", scheme)));
                continue;
            }

            string key = scheme + " " + kind;
            if (!others.TryGetValue(key, out LinkGroup? group))
            {
                group = new LinkGroup(scheme, kind);
                others.Add(key, group);
            }

            group.Add(reference, part);
        }

        foreach (LinkGroup group in others.Values)
        {
            context.Findings.Add(new SecurityFinding(
                SecurityCheck.ExternalLinks,
                ScanContext.RulePrefix + "externalLink",
                DiagnosticSeverity.Info,
                string.Create(CultureInfo.InvariantCulture, $"Links that lead out of the file: {group.Count} of the kind {group.Kind} with the scheme {group.Scheme}."),
                group.Refs,
                group.Parts,
                SanitizeCategory.ExternalLinks,
                null,
                new LintValue("kind", group.Kind),
                new LintValue("scheme", group.Scheme),
                new LintValue("count", group.Count)));
        }

        if (presentation.ExternalResourceGaps != ExternalResourceGaps.None)
        {
            context.Gaps.Add(new SecurityScanGap(SecurityCheck.ExternalLinks, "Content that is kept as it was read names links whose addresses the model does not record.", [ElementRef.Deck]));
        }
    }

    // The links that the model records, and the linked objects, which are not among them.
    private static IEnumerable<(string Kind, string Target, ElementRef? Reference, string? Part, bool IsHyperlink)> Links(Presentation presentation)
    {
        foreach (ExternalResourceInfo item in presentation.GetExternalResources())
        {
            string kind = item.IsHyperlink ? "hyperlink" : KindOf(item);
            yield return (kind, item.Target, ElementRef.TryParse(item.OwnerRef, out ElementRef? owner) ? owner : null, item.SourcePartName, item.IsHyperlink);
        }

        foreach (OleObjectRisk risk in SecurityRiskSummary.Create(presentation).Objects)
        {
            if (risk.Frame.Source is LinkedOle link)
            {
                yield return ("linked object", link.Target.OriginalString, ElementRef.TryOf(risk.Frame, out ElementRef? reference) ? reference : null, null, false);
            }
        }
    }

    private static string KindOf(ExternalResourceInfo item)
    {
        return item.Kind switch
        {
            Primitives.Resources.ResourceKind.Image => "linked picture",
            Primitives.Resources.ResourceKind.Audio => "linked audio",
            Primitives.Resources.ResourceKind.Video => "linked video",
            Primitives.Resources.ResourceKind.OleObject => "linked object",
            Primitives.Resources.ResourceKind.Workbook => "linked workbook",
            _ => "external relationship",
        };
    }

    private sealed class LinkGroup(string scheme, string kind)
    {
        public string Scheme { get; } = scheme;

        public string Kind { get; } = kind;

        public int Count { get; private set; }

        public List<ElementRef> Refs { get; } = [];

        public List<string> Parts { get; } = [];

        public void Add(ElementRef? reference, string? part)
        {
            Count++;
            if (reference is not null)
            {
                Refs.Add(reference);
            }

            if (part is not null)
            {
                Parts.Add(part);
            }
        }
    }
}
