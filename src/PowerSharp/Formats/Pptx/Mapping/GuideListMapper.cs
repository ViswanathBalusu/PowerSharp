// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using System.Xml;
using PowerSharp.Formats.Pptx.Drawing;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Packaging.Mce;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Formats.Pptx.Mapping;

/// <summary>
/// Maps the drawing guides of the <c>p15</c> guide lists, which are extensions ([MS-PPTX] 2.2.11 and 2.4.3.3; SR-DOM-013, SR-DOM-027, SR-DOM-028): <c>p15:sldGuideLst</c> of
/// <c>p:sldMaster</c>, <c>p:sldLayout</c>, <c>p:notesMaster</c> and <c>p:handoutMaster</c> to the <c>Guides</c> of the page, and <c>p15:sldGuideLst</c> and <c>p15:notesGuideLst</c> of
/// <c>p:presentation</c> to the guides of the slide view and the notes view. Its methods are the delegates of the rows of <see cref="PptxExtensions"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Reading.</b> The extension is read as raw XML and parsed with a reader that understands <c>p15</c>, because the reader of the part does not and would report the namespace (PS0653). A
/// list of the presentation replaces what <c>p:guideLst</c> of the view properties gave, whichever part is read first (SR-DOM-093).
/// </para>
/// <para>
/// <b>Writing.</b> <c>id</c> is required, so a guide without one gets the lowest ID that no guide of the list has; <c>pos</c> is in master units of 1/576 inch. What the model of a guide does
/// not hold goes back with the guide: a color that is no RGB color while the guide declares no other, attributes and child elements that the schema does not have, and the extension list.
/// <c>p15:clr</c> is required too, and PowerPoint rejects a file without it: a guide that declares no color gets the one that PowerPoint 16.0 gives to a new guide of the same owner.
/// A list that was read is written even when it has no guides left, so that an older <c>p:guideLst</c> does not take its place.
/// </para>
/// </remarks>
internal static class GuideListMapper
{
    private const string P15 = "http://schemas.microsoft.com/office/powerpoint/2012/main";
    private const string PrefixP15 = "p15";
    private const string SlideList = "sldGuideLst";
    private const string NotesList = "notesGuideLst";
    private const string GuideName = "guide";
    private const string ColorName = "clr";
    private const string XmlnsUri = "http://www.w3.org/2000/xmlns/";

    private static readonly MceOptions s_mceOptions = PptxUnderstoodNamespaces.MceOptions with { Understood = PptxUnderstoodNamespaces.Default.With(P15) };
    private static readonly PptxElementHandlerTable s_noRows = new([]);
    // What PowerPoint 16.0 build 20625 writes for a guide that was added without a color.
    private static readonly ColorSpec s_viewColor = ColorSpec.FromSrgb(new Rgb24(0xA4, 0xA3, 0xA4));
    private static readonly ColorSpec s_masterColor = ColorSpec.FromSrgb(new Rgb24(0xF2, 0x6B, 0x43));
    private static readonly ColorSpec s_layoutColor = ColorSpec.FromSrgb(new Rgb24(0xFB, 0xAE, 0x40));

    private static readonly PptxAttributeOrder s_guideOrder = new("id", "name", "orient", "pos", "userDrawn");

    // What a list and a guide had that the model has no member for. A list that was read has an entry even when it had nothing of the kind.
    private static readonly ConditionalWeakTable<DrawingGuideCollection, List<string>> s_lists = new();
    private static readonly ConditionalWeakTable<DrawingGuide, GuideExtras> s_guides = new();

    /// <summary>Reads the <c>p:ext</c> with a <c>p15:sldGuideLst</c> into the guides of its owner.</summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="reader">The reader, on the start tag of the <c>p:ext</c> element.</param>
    /// <param name="owner">A layout, a slide, notes or handout master, or the presentation, whose slide view gets the guides; another owner is ignored.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static void ReadExtension(PptxReadContext context, PptxPartReader reader, object owner)
    {
        Read(context, reader, owner, SlideList);
    }

    /// <summary>Reads the <c>p:ext</c> with the <c>p15:notesGuideLst</c> of the presentation into the guides of its notes view.</summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="reader">The reader, on the start tag of the <c>p:ext</c> element.</param>
    /// <param name="owner">The presentation; another owner is ignored.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static void ReadNotesExtension(PptxReadContext context, PptxPartReader reader, object owner)
    {
        Read(context, reader, owner, NotesList);
    }

    /// <summary>Writes the content of the <c>p:ext</c>: <c>p15:sldGuideLst</c> with the guides of its owner.</summary>
    /// <param name="writer">The writer, inside the <c>p:ext</c> element.</param>
    /// <param name="owner">The owner of the extension list.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static void WriteExtension(PptxXmlWriter writer, object owner)
    {
        Write(writer, owner, SlideList);
    }

    /// <summary>Writes the content of the <c>p:ext</c>: <c>p15:notesGuideLst</c> with the guides of the notes view.</summary>
    /// <param name="writer">The writer, inside the <c>p:ext</c> element.</param>
    /// <param name="owner">The presentation.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static void WriteNotesExtension(PptxXmlWriter writer, object owner)
    {
        Write(writer, owner, NotesList);
    }

    /// <summary>Tells whether an owner has a slide guide list to write: one with guides, or one that was read.</summary>
    /// <param name="owner">The owner of the extension list.</param>
    /// <returns><see langword="true"/> when there is a list to write.</returns>
    public static bool HasGuides(object owner)
    {
        return HasList(owner, SlideList);
    }

    /// <summary>Tells whether the presentation has a notes guide list to write: one with guides, or one that was read.</summary>
    /// <param name="owner">The presentation.</param>
    /// <returns><see langword="true"/> when there is a list to write.</returns>
    public static bool HasNotesGuides(object owner)
    {
        return HasList(owner, NotesList);
    }

    private static bool HasList(object owner, string listName)
    {
        ArgumentNullException.ThrowIfNull(owner);
        return FindGuides(owner, listName) is { } guides && (guides.Count > 0 || s_lists.TryGetValue(guides, out _));
    }

    private static DrawingGuideCollection? FindGuides(object owner, string listName)
    {
        return owner switch
        {
            SlideLayout layout => layout.Guides,
            SlideMaster master => master.Guides,
            NotesMaster master => master.Guides,
            HandoutMaster master => master.Guides,
            SlideSubsetPlan plan => FindGuides(plan.Presentation, listName),
            Presentation presentation => (listName == NotesList ? presentation.ViewProperties.Notes : presentation.ViewProperties.Slide)?.Guides,
            _ => null,
        };
    }

    // ---- reading ----------------------------------------------------------------------------------------------------------------------------------------

    private static void Read(PptxReadContext context, PptxPartReader reader, object owner, string listName)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(owner);
        DiagnosticLocation location = reader.CurrentLocation();
        string raw = reader.ReadRawElement(out _);

        // The limits, the names and the value syntax are those of the load; only the understood namespaces differ.
        var own = new PptxReadContext(context.Scope, context.Names, s_mceOptions, context.Conformance);
        using PptxPartReader content = own.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(raw)), reader.PartName ?? string.Empty, ownsStream: true);
        content.SetOrigin(location, 1);
        if (content.MoveToContent() != XmlNodeType.Element)
        {
            return;
        }

        bool taken = false;
        _ = s_noRows.ReadChildren(own, content, PartKind.Unknown, owner, (in PptxUnhandledChild child, PptxPartReader r) =>
        {
            if (!taken && Is(in child, listName))
            {
                taken = true;
                ReadList(own, r, owner, listName);
            }
        });
    }

    private static void ReadList(PptxReadContext context, PptxPartReader reader, object owner, string listName)
    {
        if (owner is Presentation presentation)
        {
            ViewProperties view = presentation.ViewProperties;
            CommonSlideViewProperties target = listName == NotesList ? view.Notes ??= new CommonSlideViewProperties() : view.Slide ??= new CommonSlideViewProperties();
            target.Guides.Clear();
            ViewPropsPartMapper.MarkGuidesFromList(target);
        }

        if (FindGuides(owner, listName) is not { } guides)
        {
            return;
        }

        var extras = new List<string>();
        s_lists.AddOrUpdate(guides, extras);
        var values = new PptxValueReader(context, reader);
        _ = s_noRows.ReadChildren(context, reader, PartKind.Unknown, guides, (in PptxUnhandledChild child, PptxPartReader r) =>
        {
            if (Is(in child, GuideName))
            {
                ReadGuide(context, r, values, guides);
            }
            else
            {
                extras.Add(r.ReadRawElement(out _));
            }
        });
    }

    private static void ReadGuide(PptxReadContext context, PptxPartReader reader, PptxValueReader values, DrawingGuideCollection guides)
    {
        uint? id = values.TryReadInteger("id", 0, uint.MaxValue, out long idValue) ? (uint)idValue : null;
        string? name = values.TryReadString("name", out string? nameValue) ? nameValue : null;
        DrawingGuideOrientation orientation = ViewPropsPartMapper.ReadOrientation(context, reader);
        long position = values.TryReadInteger("pos", int.MinValue, int.MaxValue, out long positionValue) ? positionValue : 0;
        bool userDrawn = values.TryReadBoolean("userDrawn", out bool userDrawnValue) && userDrawnValue;
        var extras = new GuideExtras();
        ReadUnknownAttributes(reader, extras);
        Rgb24? color = null;
        bool colorTaken = false;
        _ = s_noRows.ReadChildren(context, reader, PartKind.Unknown, guides, (in PptxUnhandledChild child, PptxPartReader r) =>
        {
            if (colorTaken || !Is(in child, ColorName))
            {
                extras.Elements.Add(r.ReadRawElement(out _));
                return;
            }

            colorTaken = true;
            ColorSpec? spec = DrawingColorReader.ReadChoice(r, values);
            if (spec is { Kind: ColorKind.Srgb } srgb && srgb.Equals(ColorSpec.FromSrgb(srgb.Srgb)))
            {
                color = srgb.Srgb;
            }
            else
            {
                extras.Color = spec;
            }
        });
        DrawingGuide guide = guides.AddLoaded(orientation, MasterUnits.ToLength(position), color, id, name, userDrawn);
        if (!extras.IsEmpty)
        {
            s_guides.Add(guide, extras);
        }
    }

    private static void ReadUnknownAttributes(PptxPartReader reader, GuideExtras extras)
    {
        if (!reader.MoveToFirstAttribute())
        {
            return;
        }

        do
        {
            bool isKnown = string.Equals(reader.NamespaceURI, XmlnsUri, StringComparison.Ordinal)
                || (reader.NamespaceURI.Length == 0 && reader.LocalName is "id" or "name" or "orient" or "pos" or "userDrawn");
            if (!isKnown)
            {
                extras.Attributes.Add((reader.Prefix, reader.LocalName, reader.NamespaceURI, reader.Value));
            }
        }
        while (reader.MoveToNextAttribute());
        _ = reader.MoveToElement();
    }

    private static bool Is(in PptxUnhandledChild child, string localName)
    {
        return string.Equals(child.Namespace, P15, StringComparison.Ordinal) && string.Equals(child.LocalName, localName, StringComparison.Ordinal);
    }

    // ---- writing ----------------------------------------------------------------------------------------------------------------------------------------

    private static void Write(PptxXmlWriter writer, object owner, string listName)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(owner);
        writer.StartElement(PrefixP15, listName);
        if (FindGuides(owner, listName) is { } guides)
        {
            WriteGuides(writer, guides, GetDefaultColor(owner));
            if (s_lists.TryGetValue(guides, out List<string>? extras))
            {
                WriteRaw(writer, extras);
            }
        }

        writer.EndElement();
    }

    private static ColorSpec GetDefaultColor(object owner)
    {
        return owner switch
        {
            SlideLayout => s_layoutColor,
            SlideMaster or NotesMaster or HandoutMaster => s_masterColor,
            _ => s_viewColor,
        };
    }

    private static void WriteGuides(PptxXmlWriter writer, DrawingGuideCollection guides, ColorSpec defaultColor)
    {
        var used = new HashSet<uint>();
        foreach (DrawingGuide guide in guides)
        {
            if (guide.Id is { } declared)
            {
                _ = used.Add(declared);
            }
        }

        uint next = 1;
        foreach (DrawingGuide guide in guides)
        {
            uint id;
            if (guide.Id is { } declared)
            {
                id = declared;
            }
            else
            {
                while (!used.Add(next))
                {
                    next++;
                }

                id = next;
            }

            _ = s_guides.TryGetValue(guide, out GuideExtras? extras);
            writer.StartElement(PrefixP15, GuideName, s_guideOrder);
            writer.WriteInt64("id", id);
            if (guide.Name is { } name)
            {
                writer.WriteAttribute("name", CommonSlideDataMapper.ToAttributeText(name));
            }

            writer.WriteAttribute("orient", ViewPropsPartMapper.OrientationToken(guide.Orientation), omitWhen: "vert");
            writer.WriteInt64("pos", MasterUnits.FromLength(guide.Position));
            writer.WriteBoolean("userDrawn", guide.UserDrawn, omitWhen: false);
            foreach ((string prefix, string localName, string namespaceUri, string value) in extras?.Attributes ?? [])
            {
                writer.Writer.WriteAttributeString(prefix.Length == 0 ? null : prefix, localName, namespaceUri.Length == 0 ? null : namespaceUri, value);
            }

            writer.StartElement(PrefixP15, ColorName);
            DrawingColorWriter.WriteChoice(writer, guide.Color is { } rgb ? ColorSpec.FromSrgb(rgb) : extras?.Color ?? defaultColor);
            writer.EndElement();

            if (extras is not null)
            {
                WriteRaw(writer, extras.Elements);
            }

            writer.EndElement();
        }
    }

    // The raw text of an element declares the prefixes it uses.
    private static void WriteRaw(PptxXmlWriter writer, List<string> elements)
    {
        foreach (string element in elements)
        {
            writer.Writer.WriteRaw(element);
        }
    }

    private sealed class GuideExtras
    {
        public ColorSpec? Color { get; set; }

        public List<(string Prefix, string LocalName, string NamespaceUri, string Value)> Attributes { get; } = [];

        public List<string> Elements { get; } = [];

        public bool IsEmpty => Color is null && Attributes.Count == 0 && Elements.Count == 0;
    }
}
