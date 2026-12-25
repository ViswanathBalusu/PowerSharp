// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Animation;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx.Drawing;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.Transitions;

namespace PowerSharp.Formats.Pptx.Animation;

/// <summary>
/// Maps the <c>p:transition</c> and the <c>p:timing</c> of a page part (spec 20 section 5). The page keeps the markup as a preserved payload, as the file has it, and the model is read from it. The save writes the payload
/// again while the model has the values that were read, and markup of the model in its place when it has others.
/// </summary>
internal static class PageAnimationMapper
{
    /// <summary>Reads the animation elements of a page whose root has been read.</summary>
    /// <param name="page">The page.</param>
    /// <param name="schema">The schema of its root.</param>
    /// <param name="findSound">Gives the audio that a relationship of the part leads to, or <see langword="null"/>.</param>
    /// <param name="context">The read context of the part.</param>
    /// <param name="partName">The part that diagnostics name.</param>
    /// <param name="timingSource">The <c>p:timing</c> of the part and the payload that it became, when the part is still open and its text is in memory.</param>
    public static void Read(SlideBase page, PageSchema schema, Func<string, BlobId?>? findSound, PptxReadContext context, string? partName, (PlainXmlElement Element, PreservedPayload Payload)? timingSource = null)
    {
        OperationScope scope = context.Scope;
        if (schema.GapOf(PptxNames.Transition) >= 0 && TransitionReader.Read(page, findSound, Report) is { } transition)
        {
            SetTransition(page, transition);
        }

        if (schema.GapOf(PptxNames.Timing) >= 0)
        {
            HashSet<uint>? shapes = null;
            SlideTiming? timing = TimingReader.Read(page, new TimingReadContext
            {
                FindSound = findSound,
                ReadColor = element => ReadColor(element, context, partName),
                HasShape = id => (shapes ??= [.. page.Shapes.Descendants().Where(static shape => shape.HasId).Select(static shape => shape.Id)]).Contains(id),
                IsMediaFrame = id => page.Shapes.FindById(id) is PowerSharp.Media.MediaFrame,
                Report = Report,
                Limits = TimingLimits.From(scope.Limits),
            }, timingSource);
            if (timing is not null)
            {
                SetTiming(page, timing);
            }
        }

        void Report(DiagnosticDescriptor descriptor, string what)
        {
            // A preset that the catalog does not have is reported once for the presentation, everything else once for the part.
            string place = ReferenceEquals(descriptor, DiagnosticDescriptors.EffectPreset) ? string.Empty : partName + ":";
            scope.Diagnostics.Report(descriptor, new DiagnosticLocation(PartName: partName), default, descriptor.Code + ":" + place + what);
        }
    }

    /// <summary>Decides what a page is written with, and leaves the payloads out that the model replaces. It comes before the payloads of the page are planned.</summary>
    /// <param name="page">The page.</param>
    /// <param name="schema">The schema of its root.</param>
    /// <param name="save">The payloads of the save.</param>
    /// <param name="writer">The writer of the part.</param>
    /// <param name="addSound">Gives the relationship of an audio.</param>
    /// <returns>The markup to write in place of the children of the root, by local name.</returns>
    public static IReadOnlyDictionary<string, IPageMarkup> Plan(SlideBase page, PageSchema schema, AlternateContentSave save, PptxXmlWriter writer, Func<BlobId, string>? addSound)
    {
        var written = new Dictionary<string, IPageMarkup>(StringComparer.Ordinal);
        if (schema.GapOf(PptxNames.Transition) >= 0)
        {
            SlideTransition? transition = TransitionOf(page);
            PreservedPayload? payload = AnimationXml.FindPayload(page, PptxNames.Transition);
            bool isUnchanged = payload is not null && transition?.Loaded is { } loaded && loaded.Payload.IsSameEntryAs(payload) && loaded.State == transition.State;
            if (!isUnchanged)
            {
                if (payload is not null)
                {
                    save.Skip(payload);
                }

                if (transition is not null && TransitionWriter.Write(transition.State, addSound) is { } element)
                {
                    written.Add(PptxNames.Transition, new ElementMarkup(element));
                }
            }
        }

        if (schema.GapOf(PptxNames.Timing) >= 0 && TimingOf(page) is { } timing && WriteTiming(page, timing, save, writer, addSound) is { } timingElement)
        {
            written.Add(PptxNames.Timing, timingElement);
        }

        return written;
    }

    private static IPageMarkup? WriteTiming(SlideBase page, SlideTiming timing, AlternateContentSave save, PptxXmlWriter writer, Func<BlobId, string>? addSound)
    {
        PreservedPayload? payload = AnimationXml.FindPayload(page, PptxNames.Timing);
        XElement? element = null;
        bool isRead = payload is not null && timing.Loaded?.Payload is { } read && read.IsSameEntryAs(payload);
        if (isRead && TimingPatch.TryMake(timing, payload!, writer, addSound, out TimingPatch? patch))
        {
            if (patch is not null)
            {
                save.Skip(payload!);
            }

            return patch;
        }

        if (isRead && !TimingWriter.TryWriteChanged(timing, timing.Loaded!, out element))
        {
            return null;
        }

        if (!isRead)
        {
            element = timing.IsReadOnly ? timing.Loaded is null ? null : new XElement(timing.Loaded.Element) : new TimingWriter().Write(timing);
        }

        if (element is not null)
        {
            TimingWriter.Finish(element, writer, addSound);
            AnimationXml.TrimDeclarations(element, forPage: true);
            element = TimingAlternateContent.Apply(element, timing.Loaded?.Requires ?? string.Empty);
        }

        if (payload is not null)
        {
            save.Skip(payload);
            if (payload.Kind == PreservedKind.AlternateContent)
            {
                DiagnosticDescriptor descriptor = DiagnosticDescriptors.StaleMcAlternateContentAroundEditedP;
                writer.Scope.Diagnostics.Report(descriptor, new DiagnosticLocation(PartName: writer.PartName), default, descriptor.Code + ":" + writer.PartName);
            }
        }

        return element is null ? null : new ElementMarkup(element);
    }

    /// <summary>Gives the copy of a page the animation of its original.</summary>
    /// <param name="source">The original.</param>
    /// <param name="copy">The copy, whose preserved content has been copied.</param>
    public static void Copy(SlideBase source, SlideBase copy)
    {
        if (TransitionOf(source) is not null)
        {
            CopyTransition(source, copy);
        }

        if (TimingOf(source) is not null)
        {
            CopyTiming(source, copy);
        }
    }

    /// <summary>Gives a page the transition of another one, or none when that has none.</summary>
    /// <param name="source">The page with the transition.</param>
    /// <param name="copy">The page that gets a copy.</param>
    internal static void CopyTransition(SlideBase source, SlideBase copy)
    {
        RemovePayload(copy, PptxNames.Transition);
        if (TransitionOf(source) is not { } transition)
        {
            SetTransition(copy, null);
            return;
        }

        var created = new SlideTransition();
        SetTransition(copy, created);
        created.CopyFrom(transition);
    }

    /// <summary>Gives a page the timing of another one, whose shapes have the same IDs, or none when that has none.</summary>
    /// <param name="source">The page with the timing.</param>
    /// <param name="copy">The page that gets a copy.</param>
    internal static void CopyTiming(SlideBase source, SlideBase copy)
    {
        if (TimingOf(source) is null)
        {
            RemovePayload(copy, PptxNames.Timing);
            SetTiming(copy, null);
            return;
        }

        if (TimingOf(source) is { } timing && (timing.IsReadOnly ? timing.Loaded!.Element : new TimingWriter().Write(timing)) is { } element)
        {
            // The markup carries the audio and the colors, so the copy reads itself from it, and is written from its model.
            RemovePayload(copy, PptxNames.Timing);
            var loaded = new LoadedTiming(null, timing.IsReadOnly ? TimingXml.Copy(element) : element, timing.Loaded?.Requires ?? string.Empty);
            SetTiming(copy, timing.IsReadOnly ? new SlideTiming { IsReadOnly = true, Loaded = loaded } : TimingReader.ReadElement(loaded, TimingReadContext.Again));
        }
    }

    /// <summary>Gets the timing that a page declares.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The timing, or <see langword="null"/> when the page declares none or cannot have one.</returns>
    public static SlideTiming? TimingOf(SlideBase page)
    {
        return SlideTiming.Of(page);
    }

    /// <summary>Gives a page a timing.</summary>
    /// <param name="page">The page. One that cannot have a timing gets none.</param>
    /// <param name="timing">The timing.</param>
    internal static void SetTiming(SlideBase page, SlideTiming? timing)
    {
        switch (page)
        {
            case Slide slide:
                slide.SetTiming(timing);
                break;
            case SlideLayout layout:
                layout.SetTiming(timing);
                break;
            case SlideMaster master:
                master.SetTiming(timing);
                break;
            default:
                break;
        }
    }

    /// <summary>Reads a color. The readers of colors read parts, so the element is read as one.</summary>
    /// <param name="element">The element.</param>
    /// <param name="context">The read context.</param>
    /// <param name="partName">The part that diagnostics name.</param>
    /// <returns>The color, or <see langword="null"/> for another element.</returns>
    internal static ColorSpec? ReadColor(XElement element, PptxReadContext context, string? partName)
    {
        if (element.Name.Namespace != TimingXml.A)
        {
            return null;
        }

        using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(element.ToString(System.Xml.Linq.SaveOptions.DisableFormatting))), partName ?? string.Empty, ownsStream: true);
        _ = reader.MoveToContent();
        return DrawingColorReader.IsColorModel(reader) ? DrawingColorReader.ReadColorElement(reader, new PptxValueReader(context, reader)) : null;
    }

    /// <summary>Gets the transition that a page declares.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The transition, or <see langword="null"/> when the page declares none or cannot have one.</returns>
    public static SlideTransition? TransitionOf(SlideBase page)
    {
        return page switch
        {
            Slide slide => slide.Transition,
            SlideLayout layout => layout.Transition,
            SlideMaster master => master.Transition,
            _ => null,
        };
    }

    /// <summary>Gives a page a transition.</summary>
    /// <param name="page">The page. One that cannot have a transition gets none.</param>
    /// <param name="transition">The transition.</param>
    internal static void SetTransition(SlideBase page, SlideTransition? transition)
    {
        switch (page)
        {
            case Slide slide:
                slide.SetTransition(transition);
                break;
            case SlideLayout layout:
                layout.SetTransition(transition);
                break;
            case SlideMaster master:
                master.SetTransition(transition);
                break;
            default:
                break;
        }
    }

    // The copy is written from the model, so it does not keep the markup of the original as well.
    private static void RemovePayload(SlideBase page, string localName)
    {
        while (AnimationXml.FindPayload(page, localName) is { } found)
        {
            _ = page.Preserved.Remove(found);
        }
    }
}

/// <summary>Markup that a page is written with in place of a child of its root.</summary>
internal interface IPageMarkup
{
    /// <summary>Writes it.</summary>
    /// <param name="writer">The writer of the part.</param>
    void WriteTo(XmlWriter writer);
}

/// <summary>Markup that is there as an element.</summary>
/// <param name="element">The element.</param>
internal sealed class ElementMarkup(XElement element) : IPageMarkup
{
    /// <inheritdoc />
    public void WriteTo(XmlWriter writer)
    {
        element.WriteTo(writer);
    }
}
