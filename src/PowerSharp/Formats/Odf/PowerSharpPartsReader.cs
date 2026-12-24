// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Formats.Odf.Writer;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Odf;

/// <summary>Reads the custom XML parts and the tags that <see cref="PowerSharpPartsWriter"/> stores (T23.19.02, FR-ODP-412).</summary>
/// <remarks>
/// The files come from the document and are not trusted: the list is read with the limits of every XML part, a path is only looked up among the files of the package,
/// and an owner that is not there any more is left out with PS2306.
/// </remarks>
internal static class PowerSharpPartsReader
{
    /// <summary>Reads the list and what it names.</summary>
    /// <param name="presentation">The presentation, whose slides are attached.</param>
    /// <param name="registry">The files of the package.</param>
    /// <param name="scope">The operation.</param>
    /// <returns>The paths of the files that were read; nothing else has to keep them.</returns>
    public static HashSet<string> Read(Presentation presentation, OdfResourceRegistry registry, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(scope);
        var taken = new HashSet<string>(StringComparer.Ordinal);
        if (!registry.TryGetResource(PowerSharpPartsWriter.DataPath, out OdfResource? list))
        {
            return taken;
        }

        using Stream stream = presentation.Blobs.Get(registry.GetBlobId(list)).OpenRead();
        using XmlReader reader = SafeXml.CreateReader(stream, OdfXmlReaderFactory.Options, scope);
        if (reader.MoveToContent() != XmlNodeType.Element || !OdfNamespaces.IsElement(reader, OdfNamespace.PowerSharp, "data"))
        {
            return taken;
        }

        _ = taken.Add(PowerSharpPartsWriter.DataPath);
        var parts = new Dictionary<Guid, CustomXmlPart>();
        OdfXmlWalk.ReadChildren(reader, child =>
        {
            scope.Cancellation.ThrowIfCancellationRequested();
            if (OdfNamespaces.IsElement(child, OdfNamespace.PowerSharp, "custom-xml"))
            {
                ReadPart(child, presentation, registry, scope, parts, taken);
            }
            else if (OdfNamespaces.IsElement(child, OdfNamespace.PowerSharp, "owner"))
            {
                ReadOwner(child, presentation, scope, parts);
            }
            else
            {
                child.Skip();
            }
        });
        return taken;
    }

    private static string? Get(XmlReader reader, string localName)
    {
        return OdfNamespaces.GetAttribute(reader, OdfNamespace.PowerSharp, localName);
    }

    private static Guid? GetId(XmlReader reader)
    {
        return Guid.TryParseExact(Get(reader, "id"), "B", out Guid id) ? id : null;
    }

    private static void ReadPart(XmlReader reader, Presentation presentation, OdfResourceRegistry registry, OperationScope scope, Dictionary<Guid, CustomXmlPart> parts, HashSet<string> taken)
    {
        Guid? id = GetId(reader);
        string path = Get(reader, "path") ?? string.Empty;
        var schemas = new List<string>();
        OdfXmlWalk.ReadChildren(reader, child =>
        {
            if (OdfNamespaces.IsElement(child, OdfNamespace.PowerSharp, "schema") && Get(child, "uri") is { Length: > 0 } uri)
            {
                schemas.Add(uri);
            }

            child.Skip();
        });
        if (!path.StartsWith(PowerSharpPartsWriter.Folder, StringComparison.Ordinal) || !registry.TryGetResource(path, out OdfResource? resource) || !taken.Add(path))
        {
            ReportUnresolved(scope, path);
            return;
        }

        CustomXmlPart part = presentation.CustomXmlParts.AddLoaded(registry.GetBlobId(resource), id, schemas, scope.Diagnostics);
        if (id is { } known)
        {
            _ = parts.TryAdd(known, part);
        }
    }

    private static void ReadOwner(XmlReader reader, Presentation presentation, OperationScope scope, Dictionary<Guid, CustomXmlPart> parts)
    {
        CustomData? data = FindOwner(reader, presentation);
        if (data is null)
        {
            ReportUnresolved(scope, "owner");
            reader.Skip();
            return;
        }

        OdfXmlWalk.ReadChildren(reader, child =>
        {
            if (OdfNamespaces.IsElement(child, OdfNamespace.PowerSharp, "tag"))
            {
                _ = data.Tags.AddLoaded(Get(child, "name"), Get(child, "value"), scope.Diagnostics);
            }
            else if (OdfNamespaces.IsElement(child, OdfNamespace.PowerSharp, "part") && GetId(child) is { } id && parts.TryGetValue(id, out CustomXmlPart? part))
            {
                data.AddPart(part);
            }

            child.Skip();
        });
    }

    private static CustomData? FindOwner(XmlReader reader, Presentation presentation)
    {
        if (Get(reader, "page") is not { } page)
        {
            return presentation.CustomData;
        }

        if (!OdfNumber.TryParseInt64(page, out long number) || number < 1 || number > presentation.Slides.Count)
        {
            return null;
        }

        Slide slide = presentation.Slides[(int)number - 1];
        if (Get(reader, "part") is { } part)
        {
            foreach ((SlideBase known, string name) in PowerSharpPartsWriter.PagesOf(slide))
            {
                if (name == part)
                {
                    return known.CustomData;
                }
            }

            return null;
        }

        if (Get(reader, "shape-id") is not { } text)
        {
            return slide.CustomData;
        }

        return OdfNumber.TryParseInt64(text, out long id) && id is > 0 and <= uint.MaxValue ? slide.Shapes.FindById((uint)id)?.CustomData : null;
    }

    private static void ReportUnresolved(OperationScope scope, string what)
    {
        scope.Diagnostics.Report(DiagnosticDescriptors.UnresolvedOrDuplicateReference, deduplicationKey: "odf.powerSharp:" + what);
    }
}
