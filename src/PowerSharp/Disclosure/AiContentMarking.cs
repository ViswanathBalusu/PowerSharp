// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;
using PowerSharp.AgentInterface;
using PowerSharp.Diagnostics;
using PowerSharp.Formats;
using PowerSharp.Formatting;
using PowerSharp.Packaging.Xml;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Disclosure;

/// <summary>A picture that a model made or changed and whose file does not say so. The record of the presentation still does.</summary>
/// <param name="Ref">The picture.</param>
/// <param name="Reason">Why its file was left as it is, in English.</param>
public sealed record AiUnmarkedImage(ElementRef Ref, string Reason);

/// <summary>What <see cref="AiContentMarking.Mark"/> did beside the record.</summary>
public sealed class AiMarkingResult
{
    internal AiMarkingResult(IReadOnlyList<ElementRef> markedImages, IReadOnlyList<AiUnmarkedImage> unmarkedImages)
    {
        MarkedImages = markedImages;
        UnmarkedImages = unmarkedImages;
    }

    /// <summary>Gets the pictures whose own metadata names a model as their source now.</summary>
    public IReadOnlyList<ElementRef> MarkedImages { get; }

    /// <summary>Gets the pictures of the change set whose files could not be marked.</summary>
    public IReadOnlyList<AiUnmarkedImage> UnmarkedImages { get; }
}

/// <summary>
/// Records in a presentation what a model made (spec 40 FR-ENH-163, T40.24.03): a custom XML part lists the elements with the feature, the model and the time, and the metadata of a
/// picture (IPTC Digital Source Type in XMP) says that a model made or changed it. The record is part of the file and can be read by anyone who has it.
/// </summary>
public static class AiContentMarking
{
    /// <summary>The namespace of the record part, whose root element is <c>aiGeneration</c>.</summary>
    public const string RecordNamespace = "http://schemas.powersharp.dev/2026/ai-generation";

    private const string RootName = "aiGeneration";

    // One ID, so that the same calls give the same file.
    private static readonly Guid s_itemId = new("5d2e0a5c-6d1e-4c39-9a43-0f7f5b0c2b11");

    private static readonly string[] s_kinds = ["generated", "edited", "imageGenerated", "imageEdited"];

    /// <summary>
    /// Records a change set and marks its pictures. All of it is one change of the presentation, inside the open transaction if there is one. An older record of the same feature,
    /// model, element and kind is replaced.
    /// </summary>
    /// <param name="presentation">The presentation, with the changes made.</param>
    /// <param name="changeSet">What the model changed.</param>
    /// <returns>Which picture files were marked. Their pixels do not change; a file that carries a signed C2PA manifest is left alone, because any change breaks its signature.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A ref of the change set leads to nothing in the presentation.</exception>
    /// <exception cref="ObjectDisposedException"><paramref name="presentation"/> was disposed.</exception>
    public static AiMarkingResult Mark(Presentation presentation, AiChangeSet changeSet)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(changeSet);
        var nodes = new List<(AiChange Change, object Node)>(changeSet.Changes.Count);
        foreach (AiChange change in changeSet.Changes)
        {
            nodes.Add(RefResolver.Default.TryResolve(presentation, change.Ref, out object? node, out RefError? error)
                ? (change, node)
                : throw new ArgumentException("The ref " + change.Ref + " leads to nothing: " + error, nameof(changeSet)));
        }

        var marked = new List<ElementRef>();
        var unmarked = new List<AiUnmarkedImage>();
        if (nodes.Count > 0)
        {
            ImportTransaction.Run(presentation, _ =>
            {
                foreach ((AiChange change, object node) in nodes)
                {
                    if (change.Kind is AiChangeKind.ImageGenerated or AiChangeKind.ImageEdited)
                    {
                        if (MarkImage(presentation, node, change.Kind) is { } reason)
                        {
                            unmarked.Add(new AiUnmarkedImage(change.Ref, reason));
                        }
                        else
                        {
                            marked.Add(change.Ref);
                        }
                    }
                }

                Append(presentation, changeSet);
            });
        }

        return new AiMarkingResult(marked, unmarked);
    }

    /// <summary>Reads the records of a presentation, oldest first. What is damaged or unknown in a record part is left out.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <returns>The change sets; none when no model is recorded. A ref can lead to an element that is not there any more.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    public static IReadOnlyList<AiChangeSet> GetChangeSets(Presentation presentation)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        return [.. RecordParts(presentation).SelectMany(static part => Read(part))];
    }

    /// <summary>Lists the slides that show something that a model made or changed, by the records of the presentation.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <returns>The slides in their order. Notes, layouts and masters do not count, and neither does an element that is not there any more.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    public static IReadOnlyList<Slide> FindSlides(Presentation presentation)
    {
        var found = new HashSet<Slide>(ReferenceEqualityComparer.Instance);
        foreach (AiChange change in GetChangeSets(presentation).SelectMany(static set => set.Changes))
        {
            if (change.Ref.Scope.Kind == RefScopeKind.Slide && RefResolver.Default.TryResolve(presentation, change.Ref, out object? node, out _))
            {
                for (var current = node as ModelNode; current is not null; current = current.Parent)
                {
                    if (current is Slide slide)
                    {
                        _ = found.Add(slide);
                        break;
                    }
                }
            }
        }

        return found.Count == 0 ? [] : [.. presentation.Slides.Where(found.Contains)];
    }

    /// <summary>Reads the IPTC Digital Source Type from the metadata of a PNG or JPEG image. Anybody can have written it.</summary>
    /// <param name="image">The image.</param>
    /// <returns>The URI as the file has it, or <see langword="null"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="image"/> is <see langword="null"/>.</exception>
    public static string? GetDigitalSourceType(PresentationImage image)
    {
        ArgumentNullException.ThrowIfNull(image);
        return DigitalSourceTypeWriter.Read(image.ReadAllBytes().Span);
    }

    /// <summary>Lists the recorded pictures whose own metadata names a source type.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <returns>The pictures, each once.</returns>
    internal static IEnumerable<ElementRef> FindMarkedPictures(Presentation presentation)
    {
        var seen = new HashSet<ElementRef>();
        foreach (AiChange change in GetChangeSets(presentation).SelectMany(static set => set.Changes))
        {
            if (change.Kind is AiChangeKind.ImageGenerated or AiChangeKind.ImageEdited
                && seen.Add(change.Ref)
                && RefResolver.Default.TryResolve(presentation, change.Ref, out object? node, out _)
                && node is PictureFrame { Fill.Blip.Image: { } reference }
                && reference.TryResolve(presentation, out PresentationImage? image)
                && GetDigitalSourceType(image) is not null)
            {
                yield return change.Ref;
            }
        }
    }

    /// <summary>Tells whether a custom XML part is a record of this class.</summary>
    /// <param name="part">The part.</param>
    /// <returns>The answer.</returns>
    internal static bool IsRecord(CustomXmlPart part)
    {
        return part.RootElement is { Name: RootName, Namespace: RecordNamespace };
    }

    /// <summary>Lists the record parts. More than one can come from merged files.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <returns>The parts.</returns>
    internal static CustomXmlPart[] RecordParts(Presentation presentation)
    {
        return presentation.ExistingCustomXmlParts is { Count: > 0 } parts ? [.. parts.Where(IsRecord)] : [];
    }

    // Gives the reason when the file stays as it is.
    private static string? MarkImage(Presentation presentation, object node, AiChangeKind kind)
    {
        if (node is not PictureFrame { Fill: { Blip.Image: { } reference } fill } frame || !reference.TryResolve(presentation, out PresentationImage? image))
        {
            return "The element is not a picture whose file is in the presentation.";
        }

        string source = kind == AiChangeKind.ImageGenerated ? DigitalSourceTypeWriter.TrainedAlgorithmicMedia : DigitalSourceTypeWriter.CompositeWithTrainedAlgorithmicMedia;
        ReadOnlyMemory<byte> data = image.ReadAllBytes();
        switch (DigitalSourceTypeWriter.TryWrite(data.Span, source, out byte[]? changed))
        {
            case DigitalSourceTypeOutcome.Written:
                frame.Fill = fill with { Blip = fill.Blip with { Image = presentation.Images.Add(changed!).Reference } };
                return null;
            case DigitalSourceTypeOutcome.Unchanged:
                return null;
            case DigitalSourceTypeOutcome.Signed:
                return "The file has a signed C2PA manifest, which a change would break.";
            case DigitalSourceTypeOutcome.TooLarge:
                return "The metadata of the file has no room for the mark.";
            default:
                return "Only PNG and JPEG files can be marked.";
        }
    }

    private static void Append(Presentation presentation, AiChangeSet added)
    {
        CustomXmlPart? part = RecordParts(presentation).FirstOrDefault();
        var replaced = new HashSet<AiChange>(added.Changes);
        var sets = new List<AiChangeSet>();
        foreach (AiChangeSet old in part is null ? [] : Read(part))
        {
            AiChange[] rest = old.Feature == added.Feature && old.ModelId == added.ModelId ? [.. old.Changes.Where(change => !replaced.Contains(change))] : [.. old.Changes];
            if (rest.Length > 0)
            {
                sets.Add(new AiChangeSet(old.Feature, old.ModelId, old.Time, rest));
            }
        }

        sets.Add(added);
        byte[] xml = Write(sets);
        if (part is not null)
        {
            part.SetData(xml);
        }
        else if (presentation.CustomXmlParts.FindByItemId(s_itemId) is null)
        {
            _ = presentation.CustomXmlParts.Add(s_itemId, xml);
        }
        else
        {
            _ = presentation.CustomXmlParts.Add(xml);
        }
    }

    private static byte[] Write(IEnumerable<AiChangeSet> sets)
    {
        using var output = new MemoryStream();
        using (XmlWriter xml = SafeXml.CreateWriter(output, SafeXmlWriterOptions.Default))
        {
            xml.WriteStartElement(RootName, RecordNamespace);
            xml.WriteAttributeString("version", "1");
            foreach (AiChangeSet set in sets)
            {
                xml.WriteStartElement("record", RecordNamespace);
                xml.WriteAttributeString("feature", set.Feature);
                xml.WriteAttributeString("model", set.ModelId);
                xml.WriteAttributeString("time", set.Time.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'", CultureInfo.InvariantCulture));
                foreach (AiChange change in set.Changes)
                {
                    xml.WriteStartElement("change", RecordNamespace);
                    xml.WriteAttributeString("ref", change.Ref.ToString());
                    xml.WriteAttributeString("kind", s_kinds[(int)change.Kind]);
                    xml.WriteEndElement();
                }

                xml.WriteEndElement();
            }

            xml.WriteEndElement();
        }

        return output.ToArray();
    }

    // A record can come from any file, so nothing in it is trusted: an entry that this class could not have written is skipped.
    private static List<AiChangeSet> Read(CustomXmlPart part)
    {
        var sets = new List<AiChangeSet>();
        string? feature = null, model = null;
        DateTimeOffset time = default;
        var changes = new List<AiChange>();
        try
        {
            using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null));
            using var stream = new MemoryStream(part.Data.ToArray(), writable: false);
            using XmlReader xml = SafeXml.CreateReader(stream, new SafeXmlReaderOptions(XmlDtdPolicy.Prohibit, RecoverInvalidCharacters: false) { ReportNonUtfEncoding = false }, scope);
            while (xml.Read())
            {
                if (xml.NodeType != XmlNodeType.Element || xml.NamespaceURI != RecordNamespace)
                {
                    continue;
                }

                if (xml.LocalName == "record")
                {
                    Flush();
                    feature = xml.GetAttribute("feature");
                    model = xml.GetAttribute("model");
                    if (!DateTimeOffset.TryParse(xml.GetAttribute("time"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out time))
                    {
                        feature = null;
                    }
                }
                else if (xml.LocalName == "change" && ElementRef.TryParse(xml.GetAttribute("ref"), out ElementRef? reference) && Array.IndexOf(s_kinds, xml.GetAttribute("kind")) is >= 0 and var kind)
                {
                    changes.Add(new AiChange(reference, (AiChangeKind)kind));
                }
            }

            scope.Complete();
        }
        catch (Exception exception) when (exception is XmlException or PowerSharpException)
        {
            // What was read before the damage counts.
        }

        Flush();
        return sets;

        void Flush()
        {
            if (AiChangeSet.IsName(feature) && AiChangeSet.IsName(model) && changes.Count > 0)
            {
                sets.Add(new AiChangeSet(feature!, model!, time, changes));
            }

            changes.Clear();
        }
    }
}
