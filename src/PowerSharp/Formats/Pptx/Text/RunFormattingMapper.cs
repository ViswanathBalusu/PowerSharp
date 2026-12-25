// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Security;
using System.Text;
using System.Xml;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formatting;
using PowerSharp.Packaging.Opc;
using PowerSharp.Pictures;
using PowerSharp.RichText;

namespace PowerSharp.Formats.Pptx.Text;

/// <summary>The five members of run properties that <see cref="RunFormattingMapper"/> maps; each is one choice of the schema.</summary>
internal enum RunFormattingSlot
{
    /// <summary><c>a:ln</c>.</summary>
    Outline,

    /// <summary>The fill choice: <c>a:noFill</c>, <c>a:solidFill</c>, <c>a:gradFill</c>, <c>a:blipFill</c>, <c>a:pattFill</c> or <c>a:grpFill</c>.</summary>
    Fill,

    /// <summary>The effect choice: <c>a:effectLst</c> or <c>a:effectDag</c>.</summary>
    Effects,

    /// <summary><c>a:uLnTx</c> or <c>a:uLn</c>.</summary>
    UnderlineLine,

    /// <summary><c>a:uFillTx</c> or <c>a:uFill</c>.</summary>
    UnderlineFill,
}

/// <summary>
/// Maps the outline, the fill, the effects and the underline line and fill of <c>a:rPr</c>, <c>a:defRPr</c> and <c>a:endParaRPr</c> to <see cref="RunProperties"/> and back (spec 11 SR-TXT-094, SR-TXT-097,
/// FR-TXT-086, FR-TXT-088) with the mappers of spec 10.
/// </summary>
/// <remarks>
/// The relationships of images need the part. Without one, an element that names a relationship stays raw XML, as an unknown child does, and is dropped when there is no recorder; on write a picture that has no part
/// to go to is left out.
/// </remarks>
internal static class RunFormattingMapper
{
    private const string PayloadName = "text formatting";

    /// <summary>Tells which member the element that the reader is on belongs to.</summary>
    /// <param name="reader">The reader, on the start tag of a child of a run property element in the DrawingML namespace.</param>
    /// <returns>The member, or <see langword="null"/> for another child.</returns>
    public static RunFormattingSlot? SlotOf(PptxPartReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        return reader.LocalName switch
        {
            "ln" => RunFormattingSlot.Outline,
            "noFill" or "solidFill" or "gradFill" or "blipFill" or "pattFill" or "grpFill" => RunFormattingSlot.Fill,
            "effectLst" or "effectDag" => RunFormattingSlot.Effects,
            "uLnTx" or "uLn" => RunFormattingSlot.UnderlineLine,
            "uFillTx" or "uFill" => RunFormattingSlot.UnderlineFill,
            _ => null,
        };
    }

    /// <summary>Reads the element that the reader is on into its member.</summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="reader">The reader, on the start tag of an element that <see cref="SlotOf"/> knows.</param>
    /// <param name="target">The properties.</param>
    /// <param name="images">The part that holds the element, or <see langword="null"/>.</param>
    /// <param name="keep">Keeps the element as raw XML on <paramref name="target"/>, or <see langword="null"/> when nothing records.</param>
    /// <returns><see langword="true"/> when the member was set; <see langword="false"/> when the element was kept or dropped.</returns>
    public static bool Read(PptxReadContext context, PptxPartReader reader, RunProperties target, IBlipReadHost? images, Action? keep)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(target);
        if (reader is { LocalName: "solidFill", IsEmptyElement: true })
        {
            // No record holds a solid fill without a color.
            keep?.Invoke();
            return false;
        }

        if (images is not null)
        {
            var host = new KeptImageReadHost(images);
            bool read = ReadMember(context, reader, target, host);
            host.RecordFor(target);
            return read;
        }

        if (reader.LocalName is not ("blipFill" or "effectLst" or "effectDag" or "uFill"))
        {
            return ReadMember(context, reader, target, NoTargets.Instance);
        }

        return keep is null ? reader.LocalName != "blipFill" && ReadMember(context, reader, target, NoTargets.Instance) : ReadKept(context, target, keep);
    }

    /// <summary>Registers the namespaces that <see cref="Write"/> uses on the root of the part.</summary>
    /// <param name="namespaces">The namespace set of the part.</param>
    /// <param name="source">The properties that the part holds.</param>
    public static void RegisterNamespaces(NamespaceOrder namespaces, RunProperties source)
    {
        RunFormattingDetails? details = source.FormattingDetails;
        if (source.Outline is { } outline)
        {
            LineWriter.RegisterNamespaces(namespaces, outline, details?.Outline);
        }

        if (source.Fill is { } fill)
        {
            FillWriter.RegisterNamespaces(namespaces, fill, details?.Fill);
        }

        if (source.Effects is EffectList list)
        {
            EffectListWriter.RegisterNamespaces(namespaces, list, details?.Effects);
        }
        else if (source.Effects is EffectDag dag)
        {
            EffectDagMapping.RegisterNamespaces(namespaces, dag.Root);
        }

        if (source.UnderlineLine is UnderlineLine.Explicit { Line: { } line })
        {
            LineWriter.RegisterNamespaces(namespaces, line, details?.UnderlineLine);
        }

        if (source.UnderlineFill is UnderlineFill.Explicit { Fill: { } underlineFill })
        {
            FillWriter.RegisterNamespaces(namespaces, underlineFill, details?.UnderlineFill);
        }
    }

    /// <summary>Writes the element of a member when it is declared.</summary>
    /// <param name="writer">The part writer, with the run property element open.</param>
    /// <param name="prefix">The prefix of the DrawingML namespace.</param>
    /// <param name="source">The properties.</param>
    /// <param name="slot">The member.</param>
    /// <param name="images">The part that is written, or <see langword="null"/>.</param>
    /// <param name="gaps">The preserved content between the children.</param>
    public static void Write(PptxXmlWriter writer, string prefix, RunProperties source, RunFormattingSlot slot, IBlipWriteHost? images, TextWriteSupport.ChildGaps gaps)
    {
        RunFormattingDetails? details = source.FormattingDetails;
        bool declared = slot switch
        {
            RunFormattingSlot.Outline => source.Outline is not null,
            RunFormattingSlot.Fill => source.Fill is not null,
            RunFormattingSlot.Effects => source.Effects is not null,
            RunFormattingSlot.UnderlineLine => source.UnderlineLine is not null,
            _ => source.UnderlineFill is not null,
        };
        if (!declared || (images is null && HasPicture(source, slot)))
        {
            return;
        }

        IBlipWriteHost host = images is null ? NoPart.Instance : KeptImageWriteHost.For(images, source);
        gaps.BeforeChild();
        switch (slot)
        {
            case RunFormattingSlot.Outline:
                _ = LineWriter.Write(writer, source.Outline, details?.Outline, prefix, blipHost: host);
                break;
            case RunFormattingSlot.Fill:
                _ = FillWriter.Write(writer, source.Fill, host, details?.Fill, prefix);
                break;
            case RunFormattingSlot.Effects:
                _ = source.Effects is EffectDag dag
                    ? EffectDagMapping.Write(writer, dag, host)
                    : EffectListWriter.Write(writer, source.Effects as EffectList, host, details?.Effects, prefix);
                EffectDagMapping.ReportReplaced(writer, details?.EffectGraph, source.Effects);
                break;
            case RunFormattingSlot.UnderlineLine when source.UnderlineLine is UnderlineLine.Explicit { Line: { } line }:
                _ = LineWriter.Write(writer, line, details?.UnderlineLine, prefix, "uLn", host);
                break;
            case RunFormattingSlot.UnderlineLine:
                writer.StartElement(prefix, "uLnTx");
                writer.EndElement();
                break;
            case RunFormattingSlot.UnderlineFill when source.UnderlineFill is UnderlineFill.Explicit { Fill: { } fill }:
                writer.StartElement(prefix, "uFill");
                _ = FillWriter.Write(writer, fill, host, details?.UnderlineFill, prefix);
                writer.EndElement();
                break;
            default:
                writer.StartElement(prefix, "uFillTx");
                writer.EndElement();
                break;
        }

        gaps.ChildWritten();
    }

    private static bool ReadMember(PptxReadContext context, PptxPartReader reader, RunProperties target, IBlipReadHost host)
    {
        RunFormattingDetails details = target.FormattingDetails ?? new RunFormattingDetails();
        switch (reader.LocalName)
        {
            case "ln":
                (target.Outline, LineReadDetails outline) = LineReader.Read(context, reader, host);
                target.SetFormattingDetails(details with { Outline = outline });
                return true;
            case "effectLst":
                (target.Effects, EffectListReadDetails effects) = EffectListReader.Read(context, reader, host);
                target.SetFormattingDetails(details with { Effects = effects });
                return true;
            case "effectDag":
                target.Effects = EffectDagMapping.Read(context, reader, host);
                if (EffectDagMapping.GetReplaceableSource(target.Effects) is { } graph)
                {
                    target.SetFormattingDetails(details with { EffectGraph = graph });
                }

                return true;
            case "uLnTx":
                target.UnderlineLine = new UnderlineLine.FollowText();
                return true;
            case "uLn":
                (LineProperties line, LineReadDetails lineDetails) = LineReader.Read(context, reader, host);
                target.UnderlineLine = new UnderlineLine.Explicit(line);
                target.SetFormattingDetails(details with { UnderlineLine = lineDetails });
                return true;
            case "uFillTx":
                target.UnderlineFill = new UnderlineFill.FollowText();
                return true;
            case "uFill":
                (Fill? fill, FillReadDetails? fillDetails) = ReadUnderlineFill(context, reader, host);
                if (fill is null)
                {
                    return false;
                }

                target.UnderlineFill = new UnderlineFill.Explicit(fill);
                target.SetFormattingDetails(details with { UnderlineFill = fillDetails });
                return true;
            default:
                FillReadResult own = FillReader.Read(context, reader, host);
                if (own.Fill is null)
                {
                    return false;
                }

                target.Fill = own.Fill;
                target.SetFormattingDetails(details with { Fill = own.Details });
                return true;
        }
    }

    // CT_TextUnderlineFillGroupWrapper: one fill, which the schema requires.
    private static (Fill? Fill, FillReadDetails? Details) ReadUnderlineFill(PptxReadContext context, PptxPartReader reader, IBlipReadHost host)
    {
        Fill? fill = null;
        FillReadDetails? details = null;
        if (reader.IsEmptyElement)
        {
            TextReadSupport.ReportInvalidElement(context, reader, "empty");
            return (null, null);
        }

        int depth = reader.Depth;
        while (FillReader.NextChild(reader, depth))
        {
            int childDepth = reader.Depth;
            if (fill is null && FillReader.IsFillChoice(reader))
            {
                (fill, details) = FillReader.Read(context, reader, host);
            }
            else
            {
                TextReadSupport.ReportInvalidElement(context, reader, "unexpected");
            }

            TextReadSupport.FinishChild(reader, childDepth);
        }

        return (fill, details);
    }

    // Keeps the element first, as only the kept text tells whether it names a relationship; one that names none is then read like any other.
    private static bool ReadKept(PptxReadContext context, RunProperties target, Action keep)
    {
        int count = target.PreservedOrNull?.Count ?? 0;
        keep();
        if (target.PreservedOrNull is not { } preserved || preserved.Count != count + 1 || preserved[count] is not { Text: { } text, RelationshipReferences.Count: 0 } payload)
        {
            return false;
        }

        using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(Wrap(payload, text))), PayloadName, ownsStream: true);
        for (int elements = 0; elements < 2;)
        {
            if (!reader.Read())
            {
                return false;
            }

            elements += reader.NodeType == XmlNodeType.Element ? 1 : 0;
        }

        // Setting the member takes the kept element away.
        return ReadMember(context, reader, target, NoTargets.Instance);
    }

    // The wrapper declares the prefixes that the element takes from outside.
    private static string Wrap(PreservedPayload payload, string text)
    {
        var builder = new StringBuilder(text.Length + 256);
        builder.Append("<text");
        foreach (PreservedNamespace declaration in payload.Namespaces)
        {
            if (declaration.Prefix is not ("xml" or "xmlns") && declaration.NamespaceUri.Length > 0)
            {
                builder.Append(declaration.Prefix.Length == 0 ? " xmlns" : " xmlns:")
                    .Append(declaration.Prefix)
                    .Append("=\"")
                    .Append(SecurityElement.Escape(declaration.NamespaceUri))
                    .Append('"');
            }
        }

        return builder.Append('>').Append(text).Append("</text>").ToString();
    }

    private static bool HasPicture(RunProperties source, RunFormattingSlot slot)
    {
        bool found = false;
        if (slot == RunFormattingSlot.Effects)
        {
            ImageHandles.VisitBlips(source.Effects, _ => found = true, _ => found = true);
        }
        else if (slot is RunFormattingSlot.Fill or RunFormattingSlot.UnderlineFill)
        {
            ImageHandles.VisitBlips(slot == RunFormattingSlot.Fill ? source.Fill : (source.UnderlineFill as UnderlineFill.Explicit)?.Fill, _ => found = true);
        }

        return found;
    }

    private sealed class NoTargets : IBlipReadHost
    {
        internal static NoTargets Instance { get; } = new();

        public bool HasRelationships => false;

        public Relationship? GetRelationship(string id)
        {
            return null;
        }

        public bool TryGetImage(Relationship relationship, out ImageReference image)
        {
            image = default;
            return false;
        }
    }

    // Never asked for an image: content with a picture is not written without a part.
    private sealed class NoPart : IBlipWriteHost
    {
        internal static NoPart Instance { get; } = new();

        public string? AddImageRelationship(ImageReference image, BlipImageRole role)
        {
            return null;
        }

        public string AddLinkRelationship(Uri link)
        {
            throw new InvalidOperationException("Text with a linked picture needs the part that is written.");
        }

        public string? KeepUnresolvedRelationship(string id)
        {
            return null;
        }
    }
}
