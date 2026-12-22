// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Formats.Pptx.Drawing;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formatting;
using PowerSharp.Packaging.Mce;
using PowerSharp.Packaging.Opc;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Formats.Pptx.PresentationML;

/// <summary>
/// Reads the background of a page, <c>p:bg</c> (spec 10 section 5.5, FR-FMT-072, FR-FMT-074, SR-FMT-040 to SR-FMT-042), into a <see cref="SlideBackground"/>: <c>bwMode</c> and the
/// choice of <c>p:bgPr</c> (the fill, the effect properties and <c>shadeToTitle</c>) or <c>p:bgRef</c> (<c>idx</c> and the color). The page mappers call it for the six page
/// kinds through <see cref="Parts.CommonSlideDataMapper"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Mapping.</b> <c>bwMode</c> maps to <see cref="SlideBackground.BlackWhiteMode"/> (absent stays <see langword="null"/>, a token outside the schema is kept). The first of <c>p:bgPr</c>
/// and <c>p:bgRef</c> is mapped, so that <see cref="SlideBackground.Properties"/> and <see cref="SlideBackground.StyleReference"/> exclude each other; a second choice, which the
/// schema does not allow, and any other element of <c>p:bg</c> are preserved on the background in the order of the file, as are its attributes that the reader does not know
/// (SR-FMT-111). <c>p:bgPr</c> maps <c>shadeToTitle</c> (absent: <see langword="false"/>), the fill through <see cref="FillReader"/> (SR-FMT-003) and the effect properties,
/// <c>a:effectLst</c> through <see cref="EffectListReader"/> or <c>a:effectDag</c> through <see cref="EffectDagMapping"/>, to <see cref="BackgroundProperties.Effects"/> (SR-FMT-041, SR-FMT-060; an empty list is <see cref="EffectList.Empty"/>, an absent one
/// <see langword="null"/>); a <c>p:bgPr</c> without a fill, which the schema requires, reads as <see cref="Fill.None"/> with PS0410. <c>p:bgRef</c> maps <c>idx</c> (required; a
/// missing value is 0 with PS0410, one beyond <see cref="int.MaxValue"/> is clamped with PS1007) and the first color choice.
/// </para>
/// <para>
/// <b>What is kept beside the records.</b> The first of <c>a:effectLst</c> and <c>a:effectDag</c> is the effect properties; a second one is kept with the other children of <c>p:bgPr</c> (<c>p:extLst</c>), and so are the elements of <c>p:bgRef</c> that are not its color. They are in
/// <see cref="BackgroundReadDetails"/> on the background, together with the details of the fill and of the effect list and whether the file wrote <c>shadeToTitle</c>. Content of <c>p:bgPr</c> in an
/// ignorable namespace is left out of the processed view and goes to the preserved content of the background, in <c>p:bg</c> rather than in <c>p:bgPr</c>.
/// </para>
/// <para>
/// <b>Relationships.</b> A picture background resolves its images through the <see cref="IBlipReadHost"/> of the part. Without one, the relationships of the blip lead nowhere
/// (PS1003) and the identifiers are kept as read.
/// </para>
/// </remarks>
internal static class BackgroundReader
{
    private const string BackgroundName = "bg";
    private const string PropertiesName = "bgPr";
    private const string ReferenceName = "bgRef";
    private const string BlackWhiteModeAttribute = "bwMode";
    private const string ShadeToTitleAttribute = "shadeToTitle";
    private const string IndexAttribute = "idx";

    // PS0410 is owned by chapter 04 and is not among the generated descriptors of this assembly; the value reader declares it the same way.
    private static readonly DiagnosticDescriptor s_missingValue = new(
        DiagnosticCode.Parse("PS0410", CultureInfo.InvariantCulture),
        "InvalidValue",
        DiagnosticSeverity.Warning,
        DiagnosticCategory.SourceCorruption,
        CompositeFormatTemplate.Parse("A value could not be parsed for its type, or a required value is missing; the default is used."),
        "ps0410");

    // The children of p:bg are all dispatched through the callback, which maps the first choice and gives the others to the recorder.
    private static readonly PptxElementHandlerTable s_noRows = new([]);

    /// <summary>Reads the <c>p:bg</c> element that the reader is on into a background (SR-FMT-040).</summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="reader">The reader, on the start tag of <c>p:bg</c>. On return it is on the end tag of the element, or on its start tag when it is empty.</param>
    /// <param name="background">The background of the page, which declares nothing yet.</param>
    /// <param name="kind">The kind of the part, which selects the rows of the element hand-off table.</param>
    /// <param name="recorder">The recorder of the part, which keeps what the background holds that the model does not.</param>
    /// <param name="host">The part that holds the element, for the image relationships of a picture fill, or <see langword="null"/> when the caller has none.</param>
    /// <exception cref="ArgumentNullException">An argument other than <paramref name="host"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The reader is not on the start tag of <c>p:bg</c>.</exception>
    public static void Read(
        PptxReadContext context,
        PptxPartReader reader,
        SlideBackground background,
        PartKind kind,
        PreservedXmlRecorder recorder,
        IBlipReadHost? host)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(background);
        ArgumentNullException.ThrowIfNull(recorder);
        _ = reader.MoveToElement();
        if (!IsPresentationMl(reader, BackgroundName))
        {
            throw new ArgumentException("The reader must be on the start tag of p:bg.", nameof(reader));
        }

        if (reader.GetAttribute(BlackWhiteModeAttribute) is { } token)
        {
            background.SetBlackWhiteModeFromToken(token);
        }

        var part = new KeptImageReadHost(host ?? NoImagesHost.Instance);
        var reading = new Reading(context, background, recorder, part);
        using (recorder.Enter(background))
        {
            _ = recorder.RecordUnknownAttributes(static (namespaceUri, localName) => namespaceUri.Length == 0 && string.Equals(localName, BlackWhiteModeAttribute, StringComparison.Ordinal));
            _ = s_noRows.ReadChildren(context, reader, kind, background, reading.OnChild);
        }

        part.RecordFor(background);
    }

    private static bool IsPresentationMl(PptxPartReader reader, string localName)
    {
        return reader.NodeType == System.Xml.XmlNodeType.Element
            && string.Equals(reader.NamespaceURI, PptxNames.PresentationMl, StringComparison.Ordinal)
            && string.Equals(reader.LocalName, localName, StringComparison.Ordinal);
    }

    // The blip host of a read that has no part: no relationship leads anywhere.
    private sealed class NoImagesHost : IBlipReadHost
    {
        public static NoImagesHost Instance { get; } = new();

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

    // Collects the elements of p:bgRef after the color as raw XML; DrawingColorReader hands them over as ignored elements.
    private sealed class ExtraElementCollector : IMcePreservationSink
    {
        public List<FillPreservedElement> Elements { get; } = [];

        public void OnIgnoredElement(string rawXml, int childIndex)
        {
            Elements.Add(new FillPreservedElement(ReferenceName, rawXml));
        }

        // The color reader hands over elements only.
        public void OnIgnoredAttribute(string namespaceUri, string localName, string prefix, string value)
        {
        }

        public void OnAlternateContent(AlternateContentRecord record, int childIndex)
        {
        }

        public void OnProcessContentWrapper(string rawStartTag, int childIndex)
        {
        }
    }

    // The read of one p:bg.
    private sealed class Reading
    {
        private readonly PptxReadContext _context;
        private readonly SlideBackground _background;
        private readonly PreservedXmlRecorder _recorder;
        private readonly IBlipReadHost _host;
        private bool _choiceSeen;

        public Reading(PptxReadContext context, SlideBackground background, PreservedXmlRecorder recorder, IBlipReadHost host)
        {
            _context = context;
            _background = background;
            _recorder = recorder;
            _host = host;
        }

        public void OnChild(in PptxUnhandledChild child, PptxPartReader reader)
        {
            if (!_choiceSeen && string.Equals(child.Namespace, PptxNames.PresentationMl, StringComparison.Ordinal))
            {
                if (string.Equals(child.LocalName, PropertiesName, StringComparison.Ordinal))
                {
                    _choiceSeen = true;
                    ReadProperties(reader);
                    return;
                }

                if (string.Equals(child.LocalName, ReferenceName, StringComparison.Ordinal))
                {
                    _choiceSeen = true;
                    ReadReference(reader);
                    return;
                }
            }

            // A second choice, which the schema does not allow, and elements that the schema does not have.
            _recorder.UnhandledChild(in child, reader);
        }

        // CT_BackgroundProperties: the fill (EG_FillProperties), the effect properties (EG_EffectProperties), p:extLst; attribute shadeToTitle (SR-FMT-041).
        private void ReadProperties(PptxPartReader reader)
        {
            var values = new PptxValueReader(_context, reader);
            bool shadeDeclared = reader.GetAttribute(ShadeToTitleAttribute) is not null;
            bool shadeToTitle = values.TryReadBoolean(ShadeToTitleAttribute, out bool shade) && shade;
            FillReadResult? fill = null;
            bool hasEffects = false;
            EffectProperties? effects = null;
            EffectListReadDetails? effectDetails = null;
            List<FillPreservedElement>? extras = null;
            DiagnosticLocation location = reader.CurrentLocation();
            if (!reader.IsEmptyElement)
            {
                int depth = reader.Depth;
                while (FillReader.NextChild(reader, depth))
                {
                    if (fill is null && FillReader.IsFillChoice(reader))
                    {
                        fill = FillReader.Read(_context, reader, _host);
                    }
                    else if (!hasEffects && EffectListReader.IsEffectList(reader))
                    {
                        hasEffects = true;
                        (effects, effectDetails) = EffectListReader.Read(_context, reader, _host);
                    }
                    else if (!hasEffects && EffectDagMapping.IsEffectDag(reader))
                    {
                        hasEffects = true;
                        effects = EffectDagMapping.Read(_context, reader, _host);
                    }
                    else
                    {
                        (extras ??= []).Add(new FillPreservedElement(PropertiesName, reader.ReadRawElement(out _)));
                    }
                }
            }

            if (fill is null)
            {
                _context.Scope.Diagnostics.Report(s_missingValue, location, default, "bgPr:fill");
            }

            _background.Properties = new BackgroundProperties(fill?.Fill ?? Fill.None, effects, shadeToTitle);
            _background.SetReadDetails(new BackgroundReadDetails(
                fill?.Details ?? FillReadDetails.Empty,
                shadeDeclared,
                effectDetails,
                KeptElements.Capture(extras, _host),
                [])
            {
                EffectGraph = EffectDagMapping.GetReplaceableSource(effects),
            });
        }

        // CT_BackgroundFillStyleReference: an optional color choice; attribute idx (required) (SR-FMT-042).
        private void ReadReference(PptxPartReader reader)
        {
            var values = new PptxValueReader(_context, reader);
            int index = values.TryReadInteger(IndexAttribute, 0, int.MaxValue, out long idx, required: true) ? (int)idx : 0;
            var extras = new ExtraElementCollector();
            ColorSpec? color = DrawingColorReader.ReadChoice(reader, values, extras);
            _background.StyleReference = new BackgroundStyleReference(index, color);
            if (extras.Elements.Count > 0)
            {
                _background.SetReadDetails(new BackgroundReadDetails(null, shadeToTitleDeclared: false, null, [], KeptElements.Capture(extras.Elements, _host)));
            }
        }

    }
}
