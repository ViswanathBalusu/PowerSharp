// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.Formats.Pptx.Objects;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Privacy;

/// <summary>A place whose content was not searched.</summary>
/// <param name="Place">The kind of place.</param>
/// <param name="Reason">Why.</param>
/// <param name="Ref">The object, or <see langword="null"/>.</param>
/// <param name="PartName">The part, or <see langword="null"/>.</param>
internal readonly record struct UncoveredPlace(PiiPlace Place, PiiNotCoveredReason Reason, ElementRef? Ref, string? PartName);

/// <summary>
/// The texts of a zip package inside the presentation, for example the workbook of a chart or an embedded document: of every XML entry, and of the packages inside it. After the masking the package is written again with the other entries as they were.
/// </summary>
internal sealed class NestedPackage : RedactionUnit
{
    private const int MaxDepth = 4;
    private readonly List<Entry> _entries = [];
    private readonly Func<byte[], bool> _commit;

    private NestedPackage(Func<byte[], bool> commit)
    {
        _commit = commit;
    }

    /// <summary>Tells whether bytes start as a zip file does.</summary>
    public static bool IsPackage(ReadOnlySpan<byte> bytes)
    {
        return bytes.StartsWith("PK\u0003\u0004"u8);
    }

    /// <summary>Reads a package.</summary>
    /// <param name="bytes">The package.</param>
    /// <param name="place">The place that its texts are reported under.</param>
    /// <param name="reference">The object that holds it, or <see langword="null"/>.</param>
    /// <param name="partName">The part that is it, or <see langword="null"/>.</param>
    /// <param name="commit">Takes the bytes of the masked package.</param>
    /// <param name="sources">Receives the texts.</param>
    /// <param name="uncovered">Receives what cannot be read.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    /// <param name="depth">The number of packages around it.</param>
    /// <returns>The unit, or <see langword="null"/> when it is no readable package, which <paramref name="uncovered"/> then says.</returns>
    public static NestedPackage? Read(
        byte[] bytes, PiiPlace place, ElementRef? reference, string? partName, Func<byte[], bool> commit, List<TextSource> sources, List<UncoveredPlace> uncovered, CancellationToken cancellationToken, int depth = 1)
    {
        var package = new NestedPackage(commit);
        var texts = new List<TextSource>();
        var missing = new List<UncoveredPlace>();
        if (depth <= MaxDepth)
        {
            try
            {
                using OperationScope scope = CreateScope(cancellationToken);
                using var zip = ZipPackageReader.Open(new MemoryStream(bytes, writable: false), scope);
                foreach (ZipPackageEntry entry in zip.Entries)
                {
                    if (!entry.IsFolder)
                    {
                        package.ReadEntry(zip, entry, place, reference, partName, texts, missing, depth, cancellationToken);
                    }
                }

                scope.Complete();
                sources.AddRange(texts);
                uncovered.AddRange(missing);
                return package;
            }
            catch (Exception exception) when (exception is PowerSharpException or IOException or InvalidDataException && exception is not OperationCanceledException)
            {
                // Damaged, encrypted or larger than the limits.
            }
        }

        uncovered.Add(new UncoveredPlace(place, PiiNotCoveredReason.NotExamined, reference, partName));
        return null;
    }

    public override bool Commit()
    {
        bool isDone = true;
        foreach (Entry entry in _entries)
        {
            if (entry.Unit is { IsChanged: true } unit)
            {
                isDone &= unit.Commit();
            }
        }

        using var output = new MemoryStream();
        using OperationScope scope = CreateScope(CancellationToken.None);
        using (var zip = new DeterministicZipWriter(output, ZipWriteOptions.Default, scope))
        {
            foreach (Entry entry in _entries)
            {
                using Stream target = zip.CreateEntry(entry.Name);
                target.Write(entry.Content);
            }

            zip.Finish();
        }

        scope.Complete();
        return _commit(output.ToArray()) && isDone;
    }

    internal static OperationScope CreateScope(CancellationToken cancellationToken)
    {
        return new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null), cancellation: cancellationToken);
    }

    /// <summary>Reads an entry to its end; the reader of the package counts it against the limits.</summary>
    internal static byte[] ReadAll(ZipPackageReader zip, ZipPackageEntry entry)
    {
        using Stream stream = zip.OpenEntry(entry);
        using var content = new MemoryStream();
        stream.CopyTo(content);
        return content.ToArray();
    }

    private void ReadEntry(
        ZipPackageReader zip, ZipPackageEntry entry, PiiPlace place, ElementRef? reference, string? partName, List<TextSource> texts, List<UncoveredPlace> missing, int depth, CancellationToken cancellationToken)
    {
        byte[] content = ReadAll(zip, entry);
        var item = new Entry(entry.Name, content);
        _entries.Add(item);
        if (PackageContent.IsMarkup(entry.Name))
        {
            if (!MarkupBytes.TryRead(content, out string text, out Encoding encoding) || MarkupText.Read(text, hasLinks: PackageContent.IsRelationships(entry.Name)) is not { IsComplete: true } markup)
            {
                missing.Add(new UncoveredPlace(place, PiiNotCoveredReason.NotExamined, reference, partName));
                return;
            }

            item.Unit = new Nested(this, new MarkupUnit(markup, written =>
            {
                item.Content = MarkupBytes.Write(written.Write(), encoding);
                return true;
            }));
            foreach (MarkupSegment segment in markup.Segments)
            {
                texts.Add(new MarkupTextSource(place, reference, partName, segment, item.Unit));
            }
        }
        else if (IsPackage(content))
        {
            NestedPackage? inner = Read(
                content,
                place,
                reference,
                partName,
                bytes =>
                {
                    item.Content = bytes;
                    return true;
                },
                texts,
                missing,
                cancellationToken,
                depth + 1);
            if (inner is not null)
            {
                inner.Parent = this;
                item.Unit = inner;
            }
        }
        else if (content.Length > 0)
        {
            missing.Add(new UncoveredPlace(PackageContent.Classify(entry.Name) is var kind and not PiiPlace.PackagePart ? kind : place, PiiNotCoveredReason.NotExamined, reference, partName));
        }
    }

    /// <summary>Gets or sets the package around this one.</summary>
    public NestedPackage? Parent { get; private set; }

    private sealed class Entry(string name, byte[] content)
    {
        public string Name { get; } = name;

        public byte[] Content { get; set; } = content;

        public RedactionUnit? Unit { get; set; }
    }

    // The unit of an entry, which its package commits.
    private sealed class Nested(NestedPackage package, MarkupUnit inner) : RedactionUnit, INestedUnit
    {
        public NestedPackage Package { get; } = package;

        public override bool Commit()
        {
            return inner.Commit();
        }
    }
}

/// <summary>A unit that is written back by the package that holds it.</summary>
internal interface INestedUnit
{
    /// <summary>Gets the package.</summary>
    NestedPackage Package { get; }
}

/// <summary>What the entries of a package are, by their names.</summary>
internal static class PackageContent
{
    public static bool IsMarkup(string name)
    {
        return EndsWith(name, ".xml", ".rels", ".vml", ".svg", ".xhtml", ".html", ".htm", ".inkml", ".glox", ".xaml") && !EndsWith(name, ".glox");
    }

    public static bool IsRelationships(string name)
    {
        return EndsWith(name, ".rels");
    }

    /// <summary>Gets the kind of place of content that is no markup and no package.</summary>
    public static PiiPlace Classify(string name)
    {
        return EndsWith(name, ".png", ".jpg", ".jpeg", ".jpe", ".jfif", ".gif", ".bmp", ".dib", ".tif", ".tiff", ".emf", ".wmf", ".emz", ".wmz", ".pict", ".pct", ".wdp", ".hdp", ".jxr", ".webp", ".heic", ".avif", ".ico") ? PiiPlace.Image
            : EndsWith(name, ".mp4", ".m4v", ".mov", ".avi", ".wmv", ".mpg", ".mpeg", ".mkv", ".webm", ".mp3", ".m4a", ".wav", ".wma", ".aac", ".aif", ".aiff", ".au", ".mid", ".midi", ".ogg", ".flac", ".glb") ? PiiPlace.Media
            : EndsWith(name, ".fntdata", ".odttf", ".ttf", ".otf") ? PiiPlace.Font
            : EndsWith(name, "vbaproject.bin") ? PiiPlace.Macro
            : name.Contains("activex", StringComparison.OrdinalIgnoreCase) ? PiiPlace.ActiveXControl
            : name.Contains("embeddings/", StringComparison.OrdinalIgnoreCase) ? PiiPlace.EmbeddedObject
            : PiiPlace.PackagePart;
    }

    private static bool EndsWith(string name, params ReadOnlySpan<string> endings)
    {
        foreach (string ending in endings)
        {
            if (name.EndsWith(ending, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
