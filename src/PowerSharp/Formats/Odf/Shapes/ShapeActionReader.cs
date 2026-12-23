// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Tables;
using PowerSharp.Formats.Odf.Text;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Odf.Shapes;

/// <summary>Reads links around shapes, their event listeners and their protection (FR-ODP-128, FR-ODP-129, FR-ODP-131).</summary>
/// <remarks>Nothing is started or opened: a program or a document that an action names is kept as text.</remarks>
internal sealed class ShapeActionReader
{
    private static readonly OdfPropertySpec s_protect = new(OdfPropertyGroup.Graphic, OdfNamespace.Style, "protect");

    private readonly List<Pending> _pending = [];

    /// <summary>Reads a <c>draw:a</c>: every shape in it gets the link as its click action.</summary>
    /// <param name="reader">The reader, on the start tag. It ends on the node after the element.</param>
    /// <param name="page">The page.</param>
    /// <param name="drawing">The reader of drawing elements.</param>
    /// <param name="items">Receives the shapes.</param>
    public void ReadLink(XmlReader reader, OdfPageContext page, OdfDrawingReader drawing, List<OdfDrawingItem> items)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(drawing);
        ArgumentNullException.ThrowIfNull(items);
        OdfPartContext part = page.Part;
        DiagnosticLocation? location = part.Locate(reader);
        string? href = OdfNamespaces.GetAttribute(reader, OdfNamespace.Xlink, "href");
        string? tooltip = OdfNamespaces.GetAttribute(reader, OdfNamespace.Office, "title");
        string? frame = OdfNamespaces.GetAttribute(reader, OdfNamespace.Office, "target-frame-name");
        if (string.IsNullOrEmpty(href))
        {
            OdfValueSupport.ReportInvalid(part.Scope, "xlink:href", location);
        }

        int first = items.Count;
        OdfXmlWalk.ReadChildren(reader, child =>
        {
            if (!drawing.TryRead(child, page, items))
            {
                part.Capture.CaptureElement(child, page.Extras, PreservedAnchor.PartLevel);
            }
        });
        if (string.IsNullOrEmpty(href))
        {
            return;
        }

        for (int i = first; i < items.Count; i++)
        {
            // An event listener of the shape itself is closer to it than a link around it.
            if (items[i].Shape.ClickAction is null)
            {
                SetLink(items[i].Shape, href, tooltip, frame, location, part.Scope.Diagnostics);
            }
        }
    }

    /// <summary>Reads the <c>office:event-listeners</c> of a shape. What does not become its click action is preserved.</summary>
    /// <param name="reader">The reader, on the start tag. It ends on the node after the element.</param>
    /// <param name="shape">The shape.</param>
    /// <param name="page">The page.</param>
    public void ReadListeners(XmlReader reader, Shape shape, OdfPageContext page)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(shape);
        ArgumentNullException.ThrowIfNull(page);
        OdfXmlWalk.ReadChildren(reader, child =>
        {
            if (shape.ClickAction is null && OdfNamespaces.IsElement(child, OdfNamespace.Presentation, "event-listener")
                && OdfNamespaces.GetAttribute(child, OdfNamespace.Script, "event-name") is "dom:click" or "click" or "on-click"
                && TryReadAction(child, shape, page.Part))
            {
                OdfXmlWalk.ReadChildren(child, sound => ReadSound(sound, shape, page.Part));
            }
            else
            {
                page.Part.Scope.Diagnostics.Report(DiagnosticDescriptors.TextPictureOrFieldFeatureApproximated, page.Part.Locate(child), deduplicationKey: "odf.listener");
                page.Part.Capture.CaptureElement(child, shape, PreservedAnchor.PartLevel);
            }
        });
    }

    /// <summary>Turns the links that name a page into links to its slide.</summary>
    /// <param name="lookup">Finds a slide by the name of its page.</param>
    public void ResolveSlideLinks(Func<string, Slide?> lookup)
    {
        ArgumentNullException.ThrowIfNull(lookup);
        foreach (Pending pending in _pending)
        {
            if (OdfFieldMapper.FindSlide(lookup, pending.Name) is { } slide)
            {
                Hyperlink old = pending.Shape.ClickAction!;
                pending.Shape.ClickAction = Hyperlink.ToSlide(slide) with { Tooltip = old.Tooltip, TargetFrame = old.TargetFrame, Sound = old.Sound };
            }
            else
            {
                pending.Diagnostics.Report(DiagnosticDescriptors.UnresolvedOrDuplicateReference, pending.Location, deduplicationKey: "odf.link.slide:" + pending.Name);
            }
        }

        _pending.Clear();
    }

    /// <summary>Applies <c>style:protect</c> as locks.</summary>
    /// <param name="shape">The shape.</param>
    /// <param name="attributes">The attributes of the element.</param>
    /// <param name="part">The part.</param>
    public static void ApplyLocks(Shape shape, OdfShapeAttributes attributes, OdfPartContext part)
    {
        ArgumentNullException.ThrowIfNull(shape);
        ArgumentNullException.ThrowIfNull(attributes);
        ArgumentNullException.ThrowIfNull(part);
        if (!attributes.Layers.TryResolve(s_protect, out OdfEmittedValue value))
        {
            return;
        }

        ShapeLockFlags locks = ShapeLockFlags.None;
        ReadOnlySpan<char> text = value.Value;
        foreach (Range range in text.SplitAny(" \t\r\n"))
        {
            switch (text[range])
            {
                case "position":
                    locks |= ShapeLockFlags.Move;
                    break;
                case "size":
                    locks |= ShapeLockFlags.Resize;
                    break;
                case "content":
                    locks |= ShapeLockFlags.EditText;
                    break;
                case "" or "none":
                    break;
                default:
                    OdfValueSupport.ReportInvalid(part.Scope, "style:protect", attributes.Location);
                    break;
            }
        }

        locks &= shape.SupportedLocks;
        if (locks != ShapeLockFlags.None)
        {
            // A protected layer has locked it already.
            shape.Locks |= locks;
        }
    }

    private bool TryReadAction(XmlReader reader, Shape shape, OdfPartContext part)
    {
        DiagnosticLocation? location = part.Locate(reader);
        string? href = OdfNamespaces.GetAttribute(reader, OdfNamespace.Xlink, "href");
        if (!OdfActionMap.TryGet(OdfNamespaces.GetAttribute(reader, OdfNamespace.Presentation, "action"), out OdfActionKind kind, out Hyperlink? action))
        {
            OdfValueSupport.ReportInvalid(part.Scope, "presentation:action", location);
            return false;
        }

        switch (kind)
        {
            case OdfActionKind.Fixed:
                shape.ClickAction = action;
                return true;
            case OdfActionKind.Show when !string.IsNullOrEmpty(href):
                SetLink(shape, href, null, null, location, part.Scope.Diagnostics);
                return true;
            case OdfActionKind.Execute when !string.IsNullOrEmpty(href):
                shape.ClickAction = Hyperlink.RunProgram(href);
                return true;
            case OdfActionKind.Verb:
                if (OdfNumber.TryReadInt32(OdfNamespaces.GetAttribute(reader, OdfNamespace.Presentation, "verb") ?? "0", part.Scope, "presentation:verb", location, out int verb))
                {
                    shape.ClickAction = Hyperlink.InvokeOleVerb(verb);
                    return true;
                }

                return false;
            case OdfActionKind.Sound:
                shape.ClickAction = Hyperlink.None;
                return true;
            case OdfActionKind.Show or OdfActionKind.Execute:
                OdfValueSupport.ReportInvalid(part.Scope, "xlink:href", location);
                return false;
            default:
                return false;
        }
    }

    private static void ReadSound(XmlReader reader, Shape shape, OdfPartContext part)
    {
        if (OdfNamespaces.IsElement(reader, OdfNamespace.Presentation, "sound")
            && OdfNamespaces.GetAttribute(reader, OdfNamespace.Xlink, "href") is { Length: > 0 } href
            && part.Document.SoundLookup?.Invoke(href) is { } sound)
        {
            shape.ClickAction = shape.ClickAction! with { Sound = sound };
            reader.Skip();
            return;
        }

        part.Scope.Diagnostics.Report(DiagnosticDescriptors.TextPictureOrFieldFeatureApproximated, part.Locate(reader), deduplicationKey: "odf.listener.sound");
        part.Capture.CaptureElement(reader, shape, PreservedAnchor.PartLevel);
    }

    private void SetLink(Shape shape, string href, string? tooltip, string? frame, DiagnosticLocation? location, DiagnosticsReporter diagnostics)
    {
        shape.ClickAction = Hyperlink.ToUrl(href, allowUnsafeScheme: true) with { Tooltip = tooltip, TargetFrame = frame };
        if (href.Length > 1 && href[0] == '#')
        {
            _pending.Add(new Pending(shape, href[1..], location, diagnostics));
        }
    }

    private sealed record Pending(Shape Shape, string Name, DiagnosticLocation? Location, DiagnosticsReporter Diagnostics);
}
