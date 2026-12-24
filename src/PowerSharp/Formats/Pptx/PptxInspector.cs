// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Xml;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Packaging.FlatOpc;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Vba;

namespace PowerSharp.Formats.Pptx;

/// <summary>
/// The inspector of the PPTX family (spec 21 section 6.12, FR-PPTX-260): it reads the content types, the relationships and the head of the
/// main part, and no slide, layout or master part. The document properties are read only by <see cref="ReadProperties(InspectionContext)"/>.
/// </summary>
/// <remarks>
/// The content summary (FR-DOM-309) is taken from relationships, except the comment count, which streams the comment parts when the summary
/// is asked for. The hidden-slide count is stored in the slide parts, which inspection does not open, so it is zero.
/// </remarks>
internal sealed class PptxInspector : IPresentationInspector
{
    private const string CustomXmlSuffix = "/relationships/customXml";

    private static readonly DocumentFormat[] s_formats =
    [
        DocumentFormat.Pptx, DocumentFormat.Pptm, DocumentFormat.Ppsx, DocumentFormat.Ppsm,
        DocumentFormat.Potx, DocumentFormat.Potm, DocumentFormat.PptxFlatXml,
    ];

    /// <summary>Gets the instance; it has no state.</summary>
    internal static PptxInspector Instance { get; } = new();

    public IReadOnlyList<DocumentFormat> Formats => s_formats;

    public PresentationFacts Inspect(InspectionContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        using OpcPackage package = Open(context);
        OpcPart? main = Target(package, package.Relationships, PartKind.Presentation);
        var facts = new PresentationFacts
        {
            Conformance = ConformanceDetector.Detect(package),
            HasMacros = main is not null && HasMacros(package, main),
            HasDigitalSignatures = IsSigned(package),
        };
        return main is null ? facts : ReadMainPart(context, package, main, facts);
    }

    public DocumentProperties ReadProperties(InspectionContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        using OpcPackage package = Open(context);
        return ReadProperties(context, package);
    }

    /// <summary>Opens the package of a context: a ZIP archive, or a flat OPC document.</summary>
    internal static OpcPackage Open(InspectionContext context)
    {
        context.Source.Position = 0;
        return context.Format == DocumentFormat.PptxFlatXml
            ? FlatOpcReader.Read(context.Source, PackageReadOptions.Default, context.Scope)
            : OpcPackage.Open(context.Source, PackageReadOptions.Default, context.Scope);
    }

    /// <summary>Finds the part that the first internal relationship of a kind leads to.</summary>
    internal static OpcPart? Target(OpcPackage package, RelationshipCollection relationships, PartKind kind)
    {
        foreach (Relationship relationship in relationships)
        {
            if (relationship.TargetMode == TargetMode.Internal && CommentPartsWiring.KindOf(relationship) == kind
                && relationship.ResolvedTarget is { } name && package.GetPart(name) is { } part)
            {
                return part;
            }
        }

        return null;
    }

    /// <summary>Reads the core, extended and custom property parts of an opened package into a new set of properties.</summary>
    internal static DocumentProperties ReadProperties(InspectionContext context, OpcPackage package)
    {
        var properties = new DocumentProperties();
        var reading = new PptxReadContext(context.Scope, conformance: ConformanceDetector.ToClass(ConformanceDetector.Detect(package)));
        if (Target(package, package.Relationships, PartKind.CoreProperties) is { } core)
        {
            using Stream content = core.OpenRead();
            CorePropertiesMapper.Read(content, context.Scope, core.Name, properties.Core);
        }

        if (Target(package, package.Relationships, PartKind.ExtendedProperties) is { } extended)
        {
            using PptxPartReader reader = reading.OpenPart(extended);
            ExtendedPropertiesMapper.Read(reading, reader, properties.Extended);
        }

        if (Target(package, package.Relationships, PartKind.CustomProperties) is { } custom)
        {
            using PptxPartReader reader = reading.OpenPart(custom);
            CustomPropertiesMapper.Read(reading, reader, properties);
        }

        return properties;
    }

    private static bool HasMacros(OpcPackage package, OpcPart main)
    {
        foreach (Relationship relationship in main.Relationships)
        {
            if (relationship.TargetMode == TargetMode.Internal && relationship.Type == VbaProjectLocator.RelationshipType
                && relationship.ResolvedTarget is { } name && package.GetPart(name) is { } project
                && VbaProjectLocator.IsProjectContentType(project.ContentType))
            {
                return true;
            }
        }

        return false;
    }

    internal static bool IsSigned(OpcPackage package)
    {
        foreach (Relationship origin in package.Relationships.GetByType(PackageSignatureInfo.OriginRelationshipType))
        {
            if (origin.TargetMode != TargetMode.Internal || origin.ResolvedTarget is not { } name || package.GetPart(name) is not { } part)
            {
                continue;
            }

            foreach (Relationship signature in part.Relationships.GetByType(PackageSignatureInfo.SignatureRelationshipType))
            {
                if (signature.TargetMode == TargetMode.Internal && signature.ResolvedTarget is { } target && package.GetPart(target) is not null)
                {
                    return true;
                }
            }
        }

        return false;
    }

    // Streams the main part up to p:sldSz (or the first element behind it): the slide list and the slide size are all that inspection needs.
    private static PresentationFacts ReadMainPart(InspectionContext context, OpcPackage package, OpcPart main, PresentationFacts facts)
    {
        var reading = new PptxReadContext(context.Scope, conformance: ConformanceDetector.ToClass(facts.Conformance ?? OoxmlConformance.Transitional));
        var slides = new List<string?>();
        SlideSize? size = null;
        using (PptxPartReader reader = reading.OpenPart(main))
        {
            while (reader.Read())
            {
                if (reader.NodeType != XmlNodeType.Element)
                {
                    continue;
                }

                if (reader.Depth == 2 && reader.LocalName == "sldId")
                {
                    slides.Add(RelationshipId(reader));
                }
                else if (reader.Depth == 1 && reader.LocalName == "sldSz")
                {
                    size = ReadSlideSize(reader);
                    break;
                }
                else if (reader.Depth == 1 && reader.LocalName == "notesSz")
                {
                    break;
                }
            }
        }

        return facts with
        {
            SlideCount = slides.Count,
            SlideSize = size,
            Content = context.Options.IncludeContentSummary ? Summarize(context, package, main, slides) : null,
        };
    }

    private static string? RelationshipId(XmlReader reader)
    {
        string? id = null;
        while (reader.MoveToNextAttribute())
        {
            if (reader.LocalName == "id" && reader.NamespaceURI.EndsWith("/relationships", StringComparison.Ordinal))
            {
                id = reader.Value;
            }
        }

        _ = reader.MoveToElement();
        return id;
    }

    // The sizes are clamped as the loader clamps them (PresentationPartReader); a size that is not a pair of numbers is not reported.
    private static SlideSize? ReadSlideSize(XmlReader reader)
    {
        if (!long.TryParse(reader.GetAttribute("cx"), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out long cx)
            || !long.TryParse(reader.GetAttribute("cy"), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out long cy))
        {
            return null;
        }

        cx = Math.Clamp(cx, SlideSize.MinExtentEmu, SlideSize.MaxExtentEmu);
        cy = Math.Clamp(cy, SlideSize.MinExtentEmu, SlideSize.MaxExtentEmu);
        string? type = reader.GetAttribute("type");
        SlideSizePreset preset;
        if (type is null)
        {
            preset = cx == SlideSize.Default.Width.Emu && cy == SlideSize.Default.Height.Emu ? SlideSizePreset.Widescreen : SlideSizePreset.Custom;
        }
        else if (!PresentationPartReader.TryParseSlideSizeType(type, out preset))
        {
            preset = SlideSizePreset.Custom;
        }

        return new SlideSize(new Length(cx), new Length(cy), preset);
    }

    private static PresentationContentSummary Summarize(InspectionContext context, OpcPackage package, OpcPart main, List<string?> slides)
    {
        int notes = 0;
        foreach (string? id in slides)
        {
            if (id is not null && main.Relationships.GetById(id) is { TargetMode: TargetMode.Internal, ResolvedTarget: { } name }
                && package.GetPart(name) is { } slide && Target(package, slide.Relationships, PartKind.NotesSlide) is not null)
            {
                notes++;
            }
        }

        var customXml = new HashSet<PartName>();
        var embedded = new HashSet<PartName>();
        var comments = new HashSet<PartName>();
        int external = 0;
        Scan(package.Relationships, isPage: false);
        CancellationCheckpoint checkpoint = context.Scope.CreateCheckpoint();
        foreach (OpcPart part in package.Parts)
        {
            checkpoint.Tick();
            bool isPage = PptxPartTable.TryGetByContentType(part.ContentType, out PptxPartRow? row)
                && row.Kind is PartKind.Slide or PartKind.SlideLayout or PartKind.SlideMaster or PartKind.NotesSlide or PartKind.NotesMaster or PartKind.HandoutMaster;
            Scan(part.Relationships, isPage);
        }

        var reading = new PptxReadContext(context.Scope);
        int commentCount = 0;
        foreach (PartName name in comments)
        {
            if (package.GetPart(name) is not { } part)
            {
                continue;
            }

            using Stream content = part.OpenRead();
            using XmlReader xml = reading.OpenUninterpreted(content, name.Value);
            while (xml.Read())
            {
                if (xml.NodeType == XmlNodeType.Element && xml.LocalName is "cm" or "reply")
                {
                    commentCount++;
                }
            }
        }

        return new PresentationContentSummary
        {
            SlideCount = slides.Count,
            NotesPageCount = notes,
            CommentCount = commentCount,
            CustomXmlPartCount = customXml.Count,
            ExternalRelationshipCount = external,
            EmbeddedObjectCount = embedded.Count,
        };

        void Scan(RelationshipCollection relationships, bool isPage)
        {
            foreach (Relationship relationship in relationships)
            {
                if (relationship.TargetMode == TargetMode.External)
                {
                    external++;
                    continue;
                }

                if (relationship.ResolvedTarget is not { } target || package.GetPart(target) is null)
                {
                    continue;
                }

                if (relationship.Type.EndsWith(CustomXmlSuffix, StringComparison.Ordinal))
                {
                    _ = customXml.Add(target);
                    continue;
                }

                PartKind kind = CommentPartsWiring.KindOf(relationship);
                if (kind is PartKind.LegacyComments or PartKind.ModernComments)
                {
                    _ = comments.Add(target);
                }
                else if (isPage && kind is PartKind.OleObject or PartKind.EmbeddedPackage or PartKind.ActiveXControl)
                {
                    _ = embedded.Add(target);
                }
            }
        }
    }
}
