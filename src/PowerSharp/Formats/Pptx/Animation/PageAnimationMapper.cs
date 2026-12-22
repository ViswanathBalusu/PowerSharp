// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.Transitions;

namespace PowerSharp.Formats.Pptx.Animation;

/// <summary>
/// Maps the <c>p:transition</c> of a page part (spec 20 sections 5.7 and 5.8). The page keeps the markup as a preserved payload, as the file has it, and the model is read from it. The save writes the payload
/// again while the model has the values that were read, and markup of the model in its place when it has others.
/// </summary>
internal static class PageAnimationMapper
{
    /// <summary>Reads the animation elements of a page whose root has been read.</summary>
    /// <param name="page">The page.</param>
    /// <param name="schema">The schema of its root.</param>
    /// <param name="findSound">Gives the audio that a relationship of the part leads to, or <see langword="null"/>.</param>
    /// <param name="scope">The operation.</param>
    /// <param name="partName">The part that diagnostics name.</param>
    public static void Read(SlideBase page, PageSchema schema, Func<string, BlobId?>? findSound, OperationScope scope, string? partName)
    {
        if (schema.GapOf(PptxNames.Transition) >= 0 && TransitionReader.Read(page, findSound, Report) is { } transition)
        {
            SetTransition(page, transition);
        }

        void Report(DiagnosticDescriptor descriptor, string what)
        {
            scope.Diagnostics.Report(descriptor, new DiagnosticLocation(PartName: partName), default, descriptor.Code + ":" + partName + ":" + what);
        }
    }

    /// <summary>Decides what a page is written with, and leaves the payloads out that the model replaces. It comes before the payloads of the page are planned.</summary>
    /// <param name="page">The page.</param>
    /// <param name="schema">The schema of its root.</param>
    /// <param name="save">The payloads of the save.</param>
    /// <param name="addSound">Gives the relationship of an audio.</param>
    /// <returns>The markup to write in place of the children of the root, by local name.</returns>
    public static IReadOnlyDictionary<string, XElement> Plan(SlideBase page, PageSchema schema, AlternateContentSave save, Func<BlobId, string>? addSound)
    {
        var written = new Dictionary<string, XElement>(StringComparer.Ordinal);
        if (schema.GapOf(PptxNames.Transition) >= 0)
        {
            SlideTransition? transition = TransitionOf(page);
            PreservedPayload? payload = AnimationXml.Find(page, PptxNames.Transition)?.Payload;
            bool isUnchanged = payload is not null && transition?.Loaded is { } loaded && loaded.Payload.IsSameEntryAs(payload) && loaded.State == transition.State;
            if (!isUnchanged)
            {
                if (payload is not null)
                {
                    save.Skip(payload);
                }

                if (transition is not null && TransitionWriter.Write(transition.State, addSound) is { } element)
                {
                    written.Add(PptxNames.Transition, element);
                }
            }
        }

        return written;
    }

    /// <summary>Gives the copy of a page the animation of its original.</summary>
    /// <param name="source">The original.</param>
    /// <param name="copy">The copy, whose preserved content has been copied.</param>
    public static void Copy(SlideBase source, SlideBase copy)
    {
        if (TransitionOf(source) is { } transition)
        {
            RemovePayload(copy, PptxNames.Transition);
            var created = new SlideTransition();
            SetTransition(copy, created);
            created.CopyFrom(transition);
        }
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

    private static void SetTransition(SlideBase page, SlideTransition transition)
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
        while (AnimationXml.Find(page, localName) is { } found)
        {
            _ = page.Preserved.Remove(found.Payload);
        }
    }
}
