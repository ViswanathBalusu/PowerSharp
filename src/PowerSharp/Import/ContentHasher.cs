// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Formats.Pptx.Themes;
using PowerSharp.Formatting;
using PowerSharp.Packaging.Opc;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Themes;

namespace PowerSharp;

/// <summary>
/// Hashes masters and layouts by content (spec 07 section 6.7, FR-DOM-282, T07.14.02): SHA-256 over what the PPTX writer writes for the page, in which a relationship is named by the hash of what it
/// leads to. So the same master in two files has one hash, whatever its part name, page ID, creation ID and relationship identifiers are.
/// </summary>
/// <remarks>The hash of a master covers its theme but not its layouts, which have hashes of their own.</remarks>
internal sealed class ContentHasher
{
    private const string PartName = "/canonical.xml";

    private readonly Presentation _presentation;
    private readonly Dictionary<SlideBase, string> _known = new(ReferenceEqualityComparer.Instance);

    /// <summary>Initializes the hasher.</summary>
    /// <param name="presentation">The presentation of the pages.</param>
    public ContentHasher(Presentation presentation)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        _presentation = presentation;
    }

    /// <summary>Hashes a master or layout. The hash is kept, so the page must not change while the hasher is in use.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The hash, as lower-case hexadecimal digits.</returns>
    /// <exception cref="ArgumentException">The page is neither a master nor a layout.</exception>
    public string Hash(SlideBase page)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (!_known.TryGetValue(page, out string? hash))
        {
            hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Serialize(page))));
            _known.Add(page, hash);
        }

        return hash;
    }

    private string Serialize(SlideBase page)
    {
        using var scope = new OperationScope(new ResourceLimits(), new DiagnosticsReporter(DiagnosticsSinks.Null) { EmitTelemetry = false });
        ShapeHome? home = PageShapeReaders.FindPageHome(_presentation, page);
        var host = new Host(home, _presentation);

        // A page that was read has its own readers; the shapes of a copy find those that they came with.
        bool isRead = _presentation.SourcePackage?.Pages.ContainsKey(page) == true;
        var writers = new PageShapeWriters(host, TextBodyWriter.CanonicalHyperlinkHost.Instance, isRead ? home!.Readers : null, isCanonical: true);
        writers.Seams.CustomData = CanonicalNodeWriter.WriteCustomData;
        var options = new PageWriteOptions
        {
            BlipHost = host,
            HyperlinkHost = TextBodyWriter.CanonicalHyperlinkHost.Instance,
            ShapeTree = writers.ShapeTree,
            MapRelationship = home is null ? null : id => RawXmlRelationships.Carry(id, home.Readers.Blips, host),
            AddSound = static audio => "s:" + audio.ToString(),
        };
        using var output = new MemoryStream();
        switch (page)
        {
            case SlideMaster master:
                SlideMasterPartMapper.Write(master, new SlideMasterPartRelationships([], master.Layouts.ToDictionary(static layout => layout, static _ => "l")), output, scope, PartName, options);
                return Normalize(output) + SerializeTheme(ThemeNodes.Of(master.Theme), scope, (writer, emitter, ids) => ThemePartWriter.Write(writer, emitter, master.Theme, ids));
            case SlideLayout layout:
                SlideLayoutPartMapper.Write(layout, output, scope, PartName, options);
                return Normalize(output) + (layout.ThemeOverride is { } theme
                    ? SerializeTheme(ThemeNodes.Of(theme), scope, (writer, emitter, ids) => ThemePartWriter.WriteOverride(writer, emitter, theme, ids))
                    : string.Empty);
            default:
                throw new ArgumentException("Only masters and layouts are compared by content, not " + page.DiagnosticName + ".", nameof(page));
        }
    }

    private static string SerializeTheme(IEnumerable<ModelNode> nodes, OperationScope scope, Action<PptxXmlWriter, PreservedXmlEmitter, Func<string, string?>> write)
    {
        var targets = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (ModelNode node in nodes)
        {
            if (!ThemeRelationshipTargets.TryGet(node, out ThemeTargetSet? set))
            {
                continue;
            }

            foreach ((string id, ThemeRelationshipTarget target) in set!.Targets)
            {
                targets[id] = target.Image is { } image ? "i:" + image.Reference.Id.ToString() : "t:" + target.Type + ":" + target.ExternalTarget;
            }
        }

        using var output = new MemoryStream();
        using (var writer = new PptxXmlWriter(output, scope, PartName))
        {
            write(writer, new PreservedXmlEmitter(scope), id => targets.GetValueOrDefault(id));
        }

        return Normalize(output);
    }

    // Without what differs between two copies of one page.
    private static string Normalize(MemoryStream output)
    {
        output.Position = 0;
        XElement root;
        using (var reader = XmlReader.Create(output, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, CheckCharacters = false }))
        {
            root = XElement.Load(reader, System.Xml.Linq.LoadOptions.PreserveWhitespace);
        }

        XNamespace p = PptxNames.PresentationMl;
        root.Elements(p + "sldLayoutIdLst").Remove();
        foreach (XElement id in root.Descendants().Where(static element => element.Name.LocalName == "creationId").ToArray())
        {
            if (id.Parent is { Parent: { Name.LocalName: PptxNames.ExtLst } list } extension)
            {
                extension.Remove();
                if (!list.HasElements)
                {
                    list.Remove();
                }
            }
        }

        // The ID of a field names one place of one page.
        root.Descendants(XName.Get("fld", PptxNames.DrawingMl)).Attributes("id").Remove();
        root.DescendantsAndSelf().Attributes().Where(static attribute => attribute.IsNamespaceDeclaration).Remove();
        return root.ToString(System.Xml.Linq.SaveOptions.DisableFormatting);
    }

    // Names each relationship by what it leads to; nothing is added to a part.
    private sealed class Host(ShapeHome? home, Presentation presentation) : IBlipWriteHost
    {
        public string? AddImageRelationship(ImageReference image, BlipImageRole role)
        {
            return "i:" + image.Id.ToString();
        }

        public string AddLinkRelationship(Uri link)
        {
            return "l:" + link.OriginalString;
        }

        public string? KeepUnresolvedRelationship(string id)
        {
            return null;
        }

        public string? KeepOtherRelationship(Relationship relationship)
        {
            if (relationship is not { TargetMode: TargetMode.Internal, ResolvedTarget: { } target })
            {
                return "t:" + relationship.Target;
            }

            if (home?.Imported is { } imported)
            {
                return imported.TryGet(target, out ImportedPart? part) ? "p:" + part.Id.ToString() : null;
            }

            if (presentation.SourcePackage?.Package.GetPart(target) is not { } source)
            {
                return null;
            }

            using Stream content = source.OpenRead();
            return "p:" + Convert.ToHexStringLower(SHA256.HashData(content));
        }
    }
}
