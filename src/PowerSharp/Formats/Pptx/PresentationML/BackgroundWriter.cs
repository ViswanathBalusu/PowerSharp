// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx.Drawing;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Formats.Pptx.PresentationML;

/// <summary>
/// Writes the background of a page as <c>p:bg</c>, the inverse of <see cref="BackgroundReader"/> (spec 10 section 5.5, FR-FMT-072, FR-FMT-074, SR-FMT-040 to SR-FMT-042). The page
/// mappers call it, through <see cref="CommonSlideDataMapper"/>, at the position of <c>p:bg</c> in <c>p:cSld</c>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Content.</b> A background that declares neither <see cref="SlideBackground.Properties"/> nor <see cref="SlideBackground.StyleReference"/> writes nothing, so that the page
/// inherits its background. Otherwise <c>p:bg</c> is written with <c>bwMode</c> when the background declares a mode (an unknown mode as the token that the file had), the content that
/// the page kept at the anchors of <c>p:bg</c>, and one of <c>p:bgPr</c> and <c>p:bgRef</c>. <c>p:bgPr</c> writes <c>shadeToTitle</c> (left out at <see langword="false"/> unless the file wrote
/// it), the fill through <see cref="FillWriter"/>, the effect list through <see cref="EffectListWriter"/> or the effect DAG through <see cref="EffectDagMapping"/>, and the other children that the reader kept. When the background declares no effects the writer emits an empty <c>a:effectLst</c>, as PowerPoint does
/// (SR-FMT-041). <c>p:bgRef</c> writes <c>idx</c>, its color and the elements that the reader kept.
/// </para>
/// <para>
/// <b>Relationships.</b> A picture background needs the <see cref="IBlipWriteHost"/> of the part that is written, which creates its image relationships; a background that has an
/// image or a link and no host cannot be written (<see cref="InvalidOperationException"/>).
/// </para>
/// </remarks>
internal static class BackgroundWriter
{
    private const string P = "p";
    private const string A = DrawingColorWriter.DefaultPrefix;

    private static readonly PptxAttributeOrder s_backgroundOrder = new("bwMode");
    private static readonly PptxAttributeOrder s_propertiesOrder = new("shadeToTitle");
    private static readonly PptxAttributeOrder s_referenceOrder = new("idx");

    /// <summary>Plans the preserved content of a background, before the root of the part is written (<see cref="Preservation.PreservedXmlEmitter.Plan(ModelNode)"/>).</summary>
    /// <param name="session">The write of the part.</param>
    /// <param name="background">The background of the page, or <see langword="null"/> when the page never created one.</param>
    /// <exception cref="ArgumentNullException"><paramref name="session"/> is <see langword="null"/>.</exception>
    public static void Plan(PageWriteSession session, SlideBackground? background)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (background is { HasContent: true })
        {
            _ = session.Save.Plan(session.Emitter, background);
        }
    }

    /// <summary>Registers on the root of the part the namespaces that <see cref="Write"/> uses (FR-PPTX-061).</summary>
    /// <param name="namespaces">The namespace set of the part.</param>
    /// <param name="background">The background of the page, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="namespaces"/> is <see langword="null"/>.</exception>
    public static void RegisterNamespaces(NamespaceOrder namespaces, SlideBackground? background)
    {
        ArgumentNullException.ThrowIfNull(namespaces);
        if (background is { Properties: { } properties })
        {
            FillWriter.RegisterNamespaces(namespaces, properties.Fill, background.ReadDetails?.Fill);
            EffectListWriter.RegisterNamespaces(namespaces, properties.Effects as EffectList ?? EffectList.Empty, background.ReadDetails?.Effects);
        }

        if (background is { StyleReference: not null })
        {
            _ = namespaces.UseKnown(A);
        }
    }

    /// <summary>
    /// Writes a background as <c>p:bg</c>, or nothing when it declares none (SR-FMT-040). A black-and-white mode without a fill or a style cannot be written and is reported (<c>PS0102</c>).
    /// </summary>
    /// <param name="session">The write of the part, positioned in the content of <c>p:cSld</c>, after the payloads of the gap in front of <c>p:bg</c>.</param>
    /// <param name="background">The background of the page, or <see langword="null"/> when the page never created one.</param>
    /// <param name="host">The part that is written, where the image relationships of a picture fill are created, or <see langword="null"/> when the caller has none.</param>
    /// <returns><see langword="true"/> when <c>p:bg</c> was written.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="session"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The background has a picture fill with an image or a link and <paramref name="host"/> is <see langword="null"/>.</exception>
    public static bool Write(PageWriteSession session, SlideBackground? background, IBlipWriteHost? host)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (background is not { HasContent: true })
        {
            if (background?.BlackWhiteModeToken is not null)
            {
                // The schema requires a fill or a style in p:bg, so a black-and-white mode alone has no valid form.
                session.Writer.Scope.Diagnostics.Report(
                    DiagnosticDescriptors.ContentNotConvertible,
                    new DiagnosticLocation(PartName: session.Writer.PartName),
                    [new("kind", "Attribute"), new("name", "bwMode")],
                    deduplicationKey: "PS0102:bwMode:" + session.Writer.PartName);
            }

            return false;
        }

        PptxXmlWriter writer = session.Writer;
        writer.StartElement(P, PptxNames.Bg, s_backgroundOrder);
        if (background.BlackWhiteModeToken is { } mode)
        {
            writer.WriteAttribute("bwMode", mode);
        }

        _ = session.Emitter.WriteAttributes(writer.Writer, background);
        _ = session.WriteGap(background, 0);
        IBlipWriteHost part = KeptImageWriteHost.For(host ?? MissingWriteHost.Instance, background);
        if (background.Properties is { } properties)
        {
            WriteProperties(writer, properties, background.ReadDetails, part);
        }
        else
        {
            WriteReference(writer, background.StyleReference!, background.ReadDetails, part);
        }

        EffectDagMapping.ReportReplaced(writer, background.ReadDetails?.EffectGraph, background.Properties?.Effects);
        _ = session.WriteGap(background, 1);
        writer.EndElement();
        return true;
    }

    // CT_BackgroundProperties: the fill, the effect properties, p:extLst.
    private static void WriteProperties(PptxXmlWriter writer, BackgroundProperties properties, BackgroundReadDetails? details, IBlipWriteHost host)
    {
        writer.StartElement(P, "bgPr", s_propertiesOrder);
        writer.WriteBoolean("shadeToTitle", properties.ShadeToTitle, details is { ShadeToTitleDeclared: true } ? null : false);
        _ = FillWriter.Write(writer, properties.Fill, host, details?.Fill, A);
        if (properties.Effects is EffectList list)
        {
            _ = EffectListWriter.Write(writer, list, host, details?.Effects, A);
        }
        else if (properties.Effects is EffectDag dag)
        {
            _ = EffectDagMapping.Write(writer, dag, host);
        }
        else
        {
            // PowerPoint always writes the effect list, empty when the background has no effects (SR-FMT-041).
            _ = EffectListWriter.Write(writer, EffectList.Empty, host, null, A);
        }

        if (details is not null)
        {
            foreach (FillPreservedElement extra in KeptElements.Bind(details.PropertiesExtras, host))
            {
                extra.Write(writer);
            }
        }

        writer.EndElement();
    }

    // CT_BackgroundFillStyleReference: the color, then what the reader kept.
    private static void WriteReference(PptxXmlWriter writer, BackgroundStyleReference reference, BackgroundReadDetails? details, IBlipWriteHost host)
    {
        writer.StartElement(P, "bgRef", s_referenceOrder);
        writer.WriteInt32("idx", reference.Index);
        if (reference.Color is { } color)
        {
            DrawingColorWriter.WriteChoice(writer, color, A);
        }

        if (details is not null)
        {
            foreach (FillPreservedElement extra in KeptElements.Bind(details.ReferenceExtras, host))
            {
                extra.Write(writer);
            }
        }

        writer.EndElement();
    }

    // The blip host of a write that has no part: only a picture fill asks it for a relationship, which it cannot give.
    private sealed class MissingWriteHost : IBlipWriteHost
    {
        public static MissingWriteHost Instance { get; } = new();

        public string? AddImageRelationship(ImageReference image, BlipImageRole role)
        {
            throw NoHost();
        }

        public string AddLinkRelationship(Uri link)
        {
            throw NoHost();
        }

        // A relationship that led nowhere on read has no part to be kept in.
        public string? KeepUnresolvedRelationship(string id)
        {
            return null;
        }

        private static InvalidOperationException NoHost()
        {
            return new InvalidOperationException("A background with a picture fill needs PageWriteOptions.BlipHost to create the relationships of its images.");
        }
    }
}
