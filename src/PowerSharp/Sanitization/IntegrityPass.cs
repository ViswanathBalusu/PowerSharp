// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Xml;
using PowerSharp.Formats;
using PowerSharp.Formats.Pptx;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.SmartArt;

namespace PowerSharp.Sanitization;

/// <summary>
/// Checks the file that the presentation gives after a sanitize run (T40.14.05, FR-ENH-402). The writer plans relationships, parts and content types from the model, so what a
/// remover took out is not written; this pass proves it on the bytes: every internal relationship has its part, every part is reached from the package root and has a content
/// type, and every relationship ID that an XML part names exists.
/// </summary>
internal static class IntegrityPass
{
    private const string TransitionalRelationships = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string StrictRelationships = "http://purl.oclc.org/ooxml/officeDocument/relationships";

    /// <summary>Saves the presentation to memory and checks the file.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="cancellationToken">The token.</param>
    /// <exception cref="InvalidOperationException">The file has a defect that the loaded file did not have.</exception>
    internal static void Verify(Presentation presentation, CancellationToken cancellationToken)
    {
        using var saved = new MemoryStream();
        DocumentFormat format = presentation.IsVbaProjectLoaded || presentation.VbaProject is not null ? DocumentFormat.Pptm : DocumentFormat.Pptx;
        PptxPresentationSaver.SaveCopy(
            presentation,
            saved,
            new SaveOptions { Pptx = new PptxSaveOptions { SmartArtDrawing = SmartArtSavePolicy.KeepStale } },
            cancellationToken,
            format);
        saved.Position = 0;
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null), cancellation: cancellationToken);
        using var package = OpcPackage.Open(saved, PackageReadOptions.Default, scope);
        List<string> problems = FindProblems(package, scope);
        if (problems.Count > 0 && presentation.SourcePackage is { } source)
        {
            // A defect that the file already had is not one of the removal.
            problems = [.. problems.Except(FindProblems(source.Package, scope), StringComparer.Ordinal)];
        }

        if (problems.Count > 0)
        {
            throw new InvalidOperationException("The presentation was not sanitized, because the result would be damaged: " + string.Join("; ", problems.Take(5)) + ". This is a defect of PowerSharp.");
        }
    }

    /// <summary>Lists the defects of a package. The texts name parts and relationship IDs and nothing of the content.</summary>
    /// <param name="package">The package.</param>
    /// <param name="scope">The limits of the look.</param>
    /// <returns>The defects.</returns>
    internal static List<string> FindProblems(OpcPackage package, OperationScope scope)
    {
        var problems = new List<string>();
        var reached = new HashSet<PartName>();
        var queue = new Queue<PartName>();
        void Follow(IEnumerable<Relationship> relationships, string source)
        {
            foreach (Relationship relationship in relationships)
            {
                if (relationship.TargetMode == TargetMode.External)
                {
                    continue;
                }

                if (relationship.ResolvedTarget is not { } target || package.GetPart(target) is null)
                {
                    // A link that names a place in its own part has no part of its own.
                    if (!relationship.Target.StartsWith('#'))
                    {
                        problems.Add("the relationship " + relationship.Id + " of " + source + " leads to no part");
                    }
                }
                else if (reached.Add(target))
                {
                    queue.Enqueue(target);
                }
            }
        }

        Follow(package.Relationships, "the package");
        while (queue.TryDequeue(out PartName name))
        {
            Follow(package.GetPart(name)!.Relationships, name.Value);
        }

        foreach (OpcPart part in package.Parts)
        {
            scope.Cancellation.ThrowIfCancellationRequested();
            if (!reached.Contains(part.Name))
            {
                problems.Add("nothing leads to the part " + part.Name.Value);
            }

            if (string.IsNullOrEmpty(part.ContentType))
            {
                problems.Add("the part " + part.Name.Value + " has no content type");
            }
            else if (part.ContentType.EndsWith("+xml", StringComparison.OrdinalIgnoreCase))
            {
                FindDanglingIds(part, scope, problems);
            }
        }

        return problems;
    }

    private static void FindDanglingIds(OpcPart part, OperationScope scope, List<string> problems)
    {
        HashSet<string> known = [.. part.Relationships.Select(static relationship => relationship.Id)];
        try
        {
            using Stream content = part.OpenRead();
            using XmlReader reader = SafeXml.CreateReader(content, SafeXmlReaderOptions.Default, scope, part.Name.Value);
            while (reader.Read())
            {
                if (reader.NodeType != XmlNodeType.Element || !reader.HasAttributes)
                {
                    continue;
                }

                while (reader.MoveToNextAttribute())
                {
                    // An empty ID is how a picture says that it has no image, and a hyperlink that it has only an action.
                    if (reader.NamespaceURI is TransitionalRelationships or StrictRelationships && reader.Value.Length > 0 && !known.Contains(reader.Value))
                    {
                        problems.Add("the part " + part.Name.Value + " names the missing relationship " + reader.Value);
                    }
                }

                _ = reader.MoveToElement();
            }
        }
        catch (Exception exception) when (exception is XmlException or PowerSharpException)
        {
            problems.Add("the part " + part.Name.Value + " is not well-formed");
        }
    }
}
