// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Formats.Pptx;
using PowerSharp.Objects;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Sanitization;
using PowerSharp.Security;
using PowerSharp.Security.Risk;

namespace PowerSharp.SecurityScanning.Checks;

/// <summary>
/// The checks of embedded objects (T40.26.03): the objects of the model by their <see cref="OleRiskFlags"/> (FR-ENH-203), and the embedded parts of the file that belong
/// to a chart or to content that the model does not hold. The names of embedded files are not reported, because their paths name people.
/// </summary>
internal static class OlePackageChecks
{
    private const SecurityCheck Check = SecurityCheck.EmbeddedObjects;
    private const string EmbeddingsFolder = "/ppt/embeddings/";

    private const OleRiskFlags Runs = OleRiskFlags.Executable | OleRiskFlags.Script | OleRiskFlags.Shortcut;

    internal static void Run(ScanContext context)
    {
        var known = new KnownObjects();
        foreach (OleObjectRisk risk in SecurityRiskSummary.Create(context.Presentation).Objects)
        {
            context.CancellationToken.ThrowIfCancellationRequested();
            Report(context, risk.Flags, ElementRef.TryOf(risk.Frame, out ElementRef? reference) ? [reference] : [], []);
            if (risk.Frame.Source is EmbeddedOle { Data: { } data })
            {
                known.Add(data);
            }
        }

        if (context.Presentation.SourcePackage is { } source)
        {
            HashSet<string> gone = RemovedSinceLoad(context.Presentation, source, context.CancellationToken);
            foreach ((OpcPart part, OleRiskFlags flags) in PartsOf(source, known, context.CancellationToken).Where(item => !gone.Contains(item.Part.Name.Value)))
            {
                Report(context, flags, [], [part.Name.Value]);
            }
        }
    }

    /// <summary>Lists the embedded parts that no object of the model shows and that hold a program, a script or a shortcut.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="cancellationToken">The token.</param>
    /// <returns>The names of the parts.</returns>
    internal static IEnumerable<string> FindProgramParts(Presentation presentation, CancellationToken cancellationToken)
    {
        if (presentation.SourcePackage is not { } source)
        {
            return [];
        }

        // Every save keeps a preserved part, and a part that a page is related to without naming it.
        _ = ReadLinks(source, cancellationToken, out HashSet<string> kept);
        kept.UnionWith(presentation.PreservedContent.Parts.Select(static part => part.PartName));
        kept.ExceptWith(source.Package.Parts.Where(part => presentation.IsPreservedPartRemoved(part.Name)).Select(static part => part.Name.Value));
        return PartsOf(source, new KnownObjects(), cancellationToken).Where(item => (item.Flags & Runs) != 0 && kept.Contains(item.Part.Name.Value)).Select(static item => item.Part.Name.Value);
    }

    // The loaded file keeps the part of an object that was removed or replaced until the next save, which leaves it out. As the save does it, a relationship of a page belonged to such an
    // object when the XML of the page names it; one that nothing names stays in the file. An object that is still on the page was examined before. Whatever is not certain is reported.
    private static HashSet<string> RemovedSinceLoad(Presentation presentation, PptxSourcePackage source, CancellationToken cancellationToken)
    {
        var gone = new HashSet<string>(StringComparer.Ordinal);
        if (presentation.LoadedVersion is not { } loaded || loaded == presentation.Version)
        {
            return gone;
        }

        HashSet<string> named = ReadLinks(source, cancellationToken, out HashSet<string> others);
        gone.UnionWith(named);
        gone.ExceptWith(others);
        gone.ExceptWith(presentation.PreservedContent.Parts.Select(static part => part.PartName));
        gone.UnionWith(source.Package.Parts.Where(part => presentation.IsPreservedPartRemoved(part.Name)).Select(static part => part.Name.Value));
        return gone;
    }

    // Splits the embedded parts into those that only the XML of pages names, and those that are related in any other way.
    private static HashSet<string> ReadLinks(PptxSourcePackage source, CancellationToken cancellationToken, out HashSet<string> others)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null), cancellation: cancellationToken);
        var context = new PptxReadContext(scope);
        var embedded = source.Package.Parts.Where(IsEmbedded).Select(static part => part.Name.Value).ToHashSet(StringComparer.Ordinal);
        var named = new HashSet<string>(StringComparer.Ordinal);
        others = new HashSet<string>(StringComparer.Ordinal);
        foreach (OpcPart part in source.Package.Parts)
        {
            (string Id, string Target)[] links =
            [
                .. part.Relationships
                    .Where(relationship => relationship.TargetMode == TargetMode.Internal && relationship.ResolvedTarget is { } target && embedded.Contains(target.Value))
                    .Select(static relationship => (relationship.Id, relationship.ResolvedTarget!.Value.Value)),
            ];
            if (links.Length == 0)
            {
                continue;
            }

            HashSet<string> used = [];
            if (PptxPartTable.TryGetByContentType(part.ContentType, out PptxPartRow? row) && row.Kind is PartKind.Slide or PartKind.SlideLayout or PartKind.SlideMaster)
            {
                using Stream content = part.OpenRead();
                used = RelationshipUse.Find(context, content, part.Name.Value, links.Select(static link => link.Id).ToHashSet(StringComparer.Ordinal), anyAttribute: false);
            }

            foreach ((string id, string target) in links)
            {
                _ = (used.Contains(id) ? named : others).Add(target);
            }
        }

        return named;
    }

    // The part of an object of the model was examined with it. Any other one is not in the model: nothing on the slide shows it, and it is named by its part.
    private static IEnumerable<(OpcPart Part, OleRiskFlags Flags)> PartsOf(PptxSourcePackage source, KnownObjects known, CancellationToken cancellationToken)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null), cancellation: cancellationToken);
        foreach (OpcPart part in source.Package.Parts)
        {
            if (!IsEmbedded(part))
            {
                continue;
            }

            cancellationToken.ThrowIfCancellationRequested();
            OleRiskFlags flags;
            try
            {
                if (known.Contains(part))
                {
                    continue;
                }

                flags = OleRiskClassifier.ClassifyPart(part, scope);

                // Nothing on a slide shows this part, so of a large one it is said that only its first bytes were examined, also when they were enough.
                if (part.Length is not { } length || length > OleRiskClassifier.MaxPayloadBytes)
                {
                    flags |= OleRiskFlags.NotFullyChecked;
                }
            }
            catch (Exception exception) when (exception is IOException or InvalidDataException or PowerSharpException)
            {
                flags = OleRiskFlags.NotFullyChecked;
            }

            if (part.ContentType.Contains("macroEnabled", StringComparison.OrdinalIgnoreCase))
            {
                flags |= OleRiskFlags.MacroEnabledDocument;
            }

            yield return (part, flags);
        }
    }

    private static bool IsEmbedded(OpcPart part)
    {
        return (PptxPartTable.TryGetByContentType(part.ContentType, out PptxPartRow? row) && row.Kind is PartKind.OleObject or PartKind.EmbeddedPackage)
            || part.Name.Value.StartsWith(EmbeddingsFolder, StringComparison.OrdinalIgnoreCase);
    }

    private static void Report(ScanContext context, OleRiskFlags flags, ElementRef[] refs, string[] parts)
    {
        // A link says so in the check of the external links. A linked program is one all the same.
        if ((flags & Runs) != 0)
        {
            string kinds = string.Join(", ", new[] { OleRiskFlags.Executable, OleRiskFlags.Script, OleRiskFlags.Shortcut }.Where(kind => (flags & kind) != 0).Select(NameOf));
            context.Findings.Add(SecurityFinding.OfCode(
                Check,
                "PSL4031",
                "Found by signature or file extension: " + kinds + ".",
                refs,
                parts,
                SanitizeCategory.OleExecutables,
                null,
                new LintValue("kinds", kinds)));
        }

        if ((flags & OleRiskFlags.MacroEnabledDocument) != 0)
        {
            context.Findings.Add(new SecurityFinding(
                Check,
                ScanContext.RulePrefix + "embeddedMacros",
                DiagnosticSeverity.Warning,
                "An embedded document has macros of its own.",
                refs,
                parts,
                SanitizeCategory.EmbeddedObjects));
        }

        if ((flags & OleRiskFlags.Archive) != 0)
        {
            context.Findings.Add(new SecurityFinding(
                Check,
                ScanContext.RulePrefix + "embeddedArchive",
                DiagnosticSeverity.Info,
                "An embedded file is an archive, whose content was not examined.",
                refs,
                parts,
                SanitizeCategory.EmbeddedObjects));
        }

        if ((flags & OleRiskFlags.NotFullyChecked) != 0)
        {
            context.Gaps.Add(new SecurityScanGap(Check, "An embedded object was not examined completely: it is encrypted, damaged, of an unknown form or larger than 64 KiB.", refs, parts));
        }
    }

    private static string NameOf(OleRiskFlags kind)
    {
        return kind switch
        {
            OleRiskFlags.Executable => "program",
            OleRiskFlags.Script => "script",
            _ => "shortcut",
        };
    }

    /// <summary>The embedded data of the objects of the model.</summary>
    private sealed class KnownObjects
    {
        private readonly HashSet<string> _parts = new(StringComparer.Ordinal);
        private readonly HashSet<BlobId> _blobs = [];
        private readonly HashSet<long> _lengths = [];

        internal void Add(OleEmbeddedData data)
        {
            // An object of the loaded file is its part, which is not read for it.
            if (data.Part is { } part)
            {
                _ = _parts.Add(part.Name.Value);
                return;
            }

            try
            {
                if (data.Home?.Blobs.TryGet(data.Data, out IBlobSource? blob) == true)
                {
                    _ = _blobs.Add(data.Data);
                    _ = _lengths.Add(blob.Length);
                }
            }
            catch (Exception exception) when (exception is IOException or InvalidDataException or PowerSharpException)
            {
                // The data cannot be read, which its own finding says.
            }
        }

        // A copy of an object, for example on a cloned slide, has the bytes of its part and not its name. Only a part of the same length can be it.
        internal bool Contains(OpcPart part)
        {
            if (_parts.Contains(part.Name.Value))
            {
                return true;
            }

            if (part.Length is not { } length || !_lengths.Contains(length))
            {
                return false;
            }

            using Stream content = part.OpenRead();
            return _blobs.Contains(new BlobId(SHA256.HashData(content)));
        }
    }
}
