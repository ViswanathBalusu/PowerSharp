// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using System.Xml;
using PowerSharp.Charts;
using PowerSharp.Primitives.Blobs;

namespace PowerSharp.Formats.Pptx.Charts.ChartEx;

/// <summary>
/// The outlines of the regions of a map (<c>cx:geoCache</c>, SR-CHM-107). The element is kept content of the settings, so that it goes back into the file as it was; nothing fetches, refreshes or decodes it. The content that
/// <see cref="RegionMapSettings.Cache"/> names is put into the blob store of the presentation when somebody asks for it.
/// </summary>
internal static class GeographyCacheMapper
{
    /// <summary>The name of the element that has the cache.</summary>
    public const string Geography = "geography";

    private static readonly ConditionalWeakTable<PreservedPayload, Entry> s_entries = [];

    /// <summary>Gets the cache of a map.</summary>
    /// <param name="settings">The settings of the map.</param>
    /// <returns>The cache, or <see langword="null"/> when the file has none.</returns>
    public static GeoCacheBlob? GetCache(RegionMapSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (Find(settings) is not { } payload || !s_entries.TryGetValue(payload, out Entry? entry) && (entry = Read(payload)) is null)
        {
            return null;
        }

        s_entries.AddOrUpdate(payload, entry);
        if (settings.Presentation is { } presentation && !presentation.Blobs.Contains(entry.Blob.Content))
        {
            _ = presentation.Blobs.Add(entry.Content);
        }

        return entry.Blob;
    }

    private static PreservedPayload? Find(RegionMapSettings settings)
    {
        if (settings.KeptChildren.TryGetValue(Geography, out KeptChartContent? geography) && geography.HasPreserved)
        {
            foreach (PreservedPayload payload in geography.Preserved)
            {
                if (payload.LocalName == "geoCache" && payload.NamespaceUri == ChartExNamespaces.Cx && payload.Kind != PreservedKind.Attribute)
                {
                    return payload;
                }
            }
        }

        return null;
    }

    private static Entry? Read(PreservedPayload payload)
    {
        if (payload.Text is not { } text)
        {
            return null;
        }

        try
        {
            var names = new XmlNamespaceManager(new NameTable());
            foreach (PreservedNamespace name in payload.Namespaces)
            {
                names.AddNamespace(name.Prefix, name.NamespaceUri);
            }

            var settings = new XmlReaderSettings { ConformanceLevel = ConformanceLevel.Fragment, DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
            using var reader = XmlReader.Create(new StringReader(text), settings, new XmlParserContext(null, names, null, XmlSpace.None));
            if (reader.MoveToContent() != XmlNodeType.Element)
            {
                return null;
            }

            string provider = reader.GetAttribute("provider") ?? string.Empty;
            string content = reader.ReadInnerXml();
            bool isBinary = false;
            using var inner = XmlReader.Create(new StringReader(content), settings, new XmlParserContext(null, names, null, XmlSpace.None));
            if (inner.MoveToContent() == XmlNodeType.Element && inner.LocalName == "binary" && inner.NamespaceURI == ChartExNamespaces.Cx)
            {
                isBinary = true;
                content = inner.ReadElementContentAsString();
            }

            byte[] bytes = Encoding.UTF8.GetBytes(content);
            return new Entry(new GeoCacheBlob(provider, BlobId.Compute(bytes), isBinary), bytes);
        }
        catch (XmlException)
        {
            return null;
        }
    }

    private sealed record Entry(GeoCacheBlob Blob, byte[] Content);
}
