// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Xml;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Odf.Xml;

namespace PowerSharp.Formats.Odf.Writer;

/// <summary>
/// What an ODP save writes and what it leaves out for its target (spec 23 FR-ODP-023, FR-ODP-392, FR-ODP-393): the edition of ODF, the producer
/// extensions, the media type of a presentation or a template, and the report of everything that the edition or the extensions setting kept out.
/// </summary>
/// <remarks>
/// <para>
/// <b>Version.</b> With <see cref="OdfVersion.Odf12"/> the constructs that a later edition introduced are not written (<c>meta:creator-initials</c>, the
/// only one the spec names; the table in this type is where the others go as the writers use them), each one reported once per feature with its count.
/// </para>
/// <para>
/// <b>Extensions.</b> The namespaces that belong to LibreOffice (<c>loext:</c>, <c>officeooo:</c>, <c>drawooo:</c>, <c>tableooo:</c>,
/// <c>calcext:</c>, <c>ooo:</c>, <c>ooow:</c>, <c>oooc:</c>) are written only with <see cref="OdfExtensions.LibreOffice"/>; the round-trip markers
/// (<c>ps:</c>) only with <see cref="OdfExtensions.PowerSharpRoundTrip"/>; elements and attributes of any other namespace, which are preserved
/// content of the loaded document (FR-ODP-393), with either of the two. With <see cref="OdfExtensions.None"/> the output has no foreign element,
/// attribute or namespace declaration at all, which is the strict conformance of FR-ODP-430. The OpenOffice.org 1.x namespaces are never written.
/// </para>
/// <para>
/// <b>Where it applies.</b> A writer of a part passes its callback through <see cref="Filter"/> (or wraps its writer with <see cref="Wrap"/>), and
/// the content that the profile does not allow is not written, whatever mapper produced it: a dropped element takes everything inside it with it.
/// <see cref="FlatOdfWriter"/> filters the parts it is given the same way. Preserved ODF payloads are re-emitted by the mappers at their anchors
/// through the same writers, so the profile decides what of them is written.
/// </para>
/// <para>
/// <b>Report.</b> What was left out is collected as losses of kind <see cref="ConversionLossKind.Dropped"/>, severity
/// <see cref="LossSeverity.Minor"/>, one per code and feature, and added to a report with <see cref="AddOmissionsTo"/>. A feature that FR-ODP-401
/// names has its code (the glow, soft edge and blur of <c>loext:</c> are <c>effect.glow</c>, <c>effect.softEdge</c> and <c>effect.shadowBlur</c> with
/// PS2342); the rest are <see cref="OmissionCode"/> with the key <c>odf.extension.&lt;prefix&gt;.&lt;name&gt;</c>, <c>odf.extension.ps</c>,
/// <c>odf.foreign</c> or the feature of the version table. The keys hold no text of the document except the local name of a LibreOffice extension
/// construct. The profile is not thread-safe: it belongs to one save.
/// </para>
/// </remarks>
internal sealed class OdfTargetProfile
{
    /// <summary>
    /// The code of an omission that no requirement gives a code of its own: the closest registered code, "foreign or unmapped content", which names
    /// the case (spec gap: FR-ODP-392 asks to report what is omitted and the catalog has no code for it).
    /// </summary>
    public const string OmissionCode = "PS2305";

    private const string EffectCode = "PS2342";
    private const string OmittedAction = "omitted";

    private static readonly LaterConstruct[] s_later =
    [
        new(OdfNamespace.Meta, "creator-initials", IsElement: true, OdfVersion.Odf13, "comment.creatorInitials"),
    ];

    private static readonly (string LocalName, string Feature)[] s_effects =
    [
        ("glow-radius", "effect.glow"),
        ("glow-color", "effect.glow"),
        ("glow-transparency", "effect.glow"),
        ("softedge-radius", "effect.softEdge"),
        ("shadow-blur", "effect.shadowBlur"),
    ];

    private readonly SortedDictionary<(string Code, string Feature), int> _omitted = new(OmissionComparer.Instance);

    /// <summary>Initializes a profile.</summary>
    /// <param name="version">The edition of ODF to write.</param>
    /// <param name="extensions">The producer extensions to write.</param>
    /// <param name="template">Whether a template (OTP) is written.</param>
    /// <param name="flat">Whether a flat document (FODP) is written.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="version"/> is not a member of <see cref="OdfVersion"/>, or <paramref name="extensions"/> has a bit that no extension has.</exception>
    public OdfTargetProfile(OdfVersion version, OdfExtensions extensions, bool template = false, bool flat = false)
    {
        VersionText = OdfXmlPartWriter.VersionText(version);
        if (((int)extensions & ~(int)(OdfExtensions.LibreOffice | OdfExtensions.PowerSharpRoundTrip)) != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(extensions), extensions, "The extensions combine LibreOffice and PowerSharpRoundTrip only.");
        }

        Version = version;
        Extensions = extensions;
        IsTemplate = template;
        IsFlat = flat;
        MediaType = template ? OdfFormatDetection.PresentationTemplateMediaType : OdfFormatDetection.PresentationMediaType;
    }

    /// <summary>Gets the edition of ODF that is written.</summary>
    public OdfVersion Version { get; }

    /// <summary>Gets the text of <c>office:version</c> for the edition: <c>1.2</c>, <c>1.3</c> or <c>1.4</c>.</summary>
    public string VersionText { get; }

    /// <summary>Gets the producer extensions that are written.</summary>
    public OdfExtensions Extensions { get; }

    /// <summary>Gets a value indicating whether a template is written: the media type is that of a presentation template (OTP).</summary>
    public bool IsTemplate { get; }

    /// <summary>Gets a value indicating whether a flat document is written.</summary>
    public bool IsFlat { get; }

    /// <summary>Gets the media type of the document: that of a presentation, or of a presentation template when <see cref="IsTemplate"/> is set.</summary>
    public string MediaType { get; }

    /// <summary>Gets the format that the profile writes: <see cref="DocumentFormat.Fodp"/> for a flat document, otherwise <see cref="DocumentFormat.Otp"/> or <see cref="DocumentFormat.Odp"/>.</summary>
    public DocumentFormat Format => IsFlat ? DocumentFormat.Fodp : IsTemplate ? DocumentFormat.Otp : DocumentFormat.Odp;

    /// <summary>Gets a value indicating whether the namespaces of LibreOffice are written.</summary>
    public bool WritesLibreOfficeExtensions => (Extensions & OdfExtensions.LibreOffice) != 0;

    /// <summary>Gets a value indicating whether the round-trip markers are written.</summary>
    public bool WritesRoundTripMarkers => (Extensions & OdfExtensions.PowerSharpRoundTrip) != 0;

    /// <summary>Gets a value indicating whether the output has no foreign element or attribute (<see cref="OdfExtensions.None"/>).</summary>
    public bool IsStrict => Extensions == OdfExtensions.None;

    /// <summary>Gets the number of constructs that were left out so far, counted per element or attribute (not per feature).</summary>
    public int OmittedCount { get; private set; }

    /// <summary>Creates the profile that the options of a save ask for.</summary>
    /// <param name="options">The options.</param>
    /// <returns>The profile.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The options are not valid (<see cref="OdpSaveOptions.Validate"/>).</exception>
    public static OdfTargetProfile From(OdpSaveOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        return new OdfTargetProfile(options.Version, options.Extensions, options.Template, options.Flat);
    }

    /// <summary>Tells whether a namespace is written at all with this profile; nothing is reported.</summary>
    /// <param name="namespaceUri">The namespace name; <see langword="null"/> or empty is no namespace and is written.</param>
    /// <returns><see langword="true"/> when elements, attributes and declarations of the namespace are written.</returns>
    public bool AllowsNamespace(string? namespaceUri)
    {
        if (string.IsNullOrEmpty(namespaceUri))
        {
            return true;
        }

        return OdfNamespaces.Identify(namespaceUri) switch
        {
            OdfNamespace.LegacyOpenOffice => false,
            OdfNamespace.Unknown => Extensions != OdfExtensions.None,
            OdfNamespace.PowerSharp => WritesRoundTripMarkers,
            OdfNamespace.Loext or OdfNamespace.Officeooo or OdfNamespace.Drawooo or OdfNamespace.Tableooo or OdfNamespace.Calcext
                or OdfNamespace.Ooo or OdfNamespace.Ooow or OdfNamespace.Oooc => WritesLibreOfficeExtensions,
            _ => true,
        };
    }

    /// <summary>Tells whether an element or attribute is written with this profile and records the omission when it is not.</summary>
    /// <param name="namespaceUri">The namespace name of the element or attribute; <see langword="null"/> or empty for none.</param>
    /// <param name="localName">The local name.</param>
    /// <param name="isElement"><see langword="true"/> for an element, <see langword="false"/> for an attribute.</param>
    /// <returns><see langword="true"/> when it is written; <see langword="false"/> when the namespace is not allowed or a later edition introduced it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="localName"/> is <see langword="null"/>.</exception>
    public bool Allows(string? namespaceUri, string localName, bool isElement)
    {
        ArgumentNullException.ThrowIfNull(localName);
        OdfNamespace ns = OdfNamespaces.Identify(namespaceUri);
        if (!AllowsNamespace(namespaceUri))
        {
            RecordNamespaceOmission(ns, localName);
            return false;
        }

        if (Version < OdfVersion.Odf14 && ns != OdfNamespace.Unknown)
        {
            foreach (LaterConstruct later in s_later)
            {
                if (later.Namespace == ns && later.IsElement == isElement && later.Since > Version && string.Equals(later.LocalName, localName, StringComparison.Ordinal))
                {
                    Omit(OmissionCode, later.Feature);
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>Records one construct that the save left out, for a writer that decides itself what it writes (for example a comment reply flattened without LibreOffice).</summary>
    /// <param name="code">The diagnostic code of the loss, for example <c>PS2353</c>.</param>
    /// <param name="feature">The stable feature key.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The feature is empty, or the code is not a diagnostic code.</exception>
    public void Omit(string code, string feature)
    {
        ArgumentNullException.ThrowIfNull(code);
        ArgumentException.ThrowIfNullOrEmpty(feature);
        _ = new ConversionLoss(code, ConversionLossKind.Dropped, LossSeverity.Minor, feature, null, 1, OmittedAction);
        _omitted.TryGetValue((code, feature), out int count);
        _omitted[(code, feature)] = count == int.MaxValue ? count : count + 1;
        OmittedCount = OmittedCount == int.MaxValue ? OmittedCount : OmittedCount + 1;
    }

    /// <summary>Gets the omissions as losses, one per code and feature in ordinal order, each with the number of constructs it stands for.</summary>
    /// <returns>The losses.</returns>
    public IReadOnlyList<ConversionLoss> GetOmissions()
    {
        var losses = new List<ConversionLoss>(_omitted.Count);
        foreach (KeyValuePair<(string Code, string Feature), int> pair in _omitted)
        {
            losses.Add(new ConversionLoss(pair.Key.Code, ConversionLossKind.Dropped, LossSeverity.Minor, pair.Key.Feature, null, pair.Value, OmittedAction));
        }

        return losses;
    }

    /// <summary>Adds the omissions to the report of the save.</summary>
    /// <param name="builder">The builder of the report.</param>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
    public void AddOmissionsTo(ConversionReportBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        foreach (ConversionLoss loss in GetOmissions())
        {
            builder.Add(loss);
        }
    }

    /// <summary>Wraps a callback that writes the children of the root of a part, so that what it writes is filtered by this profile.</summary>
    /// <param name="writeChildren">The callback, as <see cref="OdfPackageWriter.SetPart"/> takes it.</param>
    /// <returns>A callback to give to the writer in its place.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="writeChildren"/> is <see langword="null"/>.</exception>
    public Action<XmlWriter> Filter(Action<XmlWriter> writeChildren)
    {
        ArgumentNullException.ThrowIfNull(writeChildren);
        return xml =>
        {
            using var filtered = new OdfProfileXmlWriter(xml, this);
            writeChildren(filtered);
        };
    }

    /// <summary>Wraps a writer so that what is written through it is filtered by this profile.</summary>
    /// <param name="inner">The writer. Disposing the wrapper does not close it.</param>
    /// <returns>The wrapper.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="inner"/> is <see langword="null"/>.</exception>
    public XmlWriter Wrap(XmlWriter inner)
    {
        ArgumentNullException.ThrowIfNull(inner);
        return new OdfProfileXmlWriter(inner, this);
    }

    private void RecordNamespaceOmission(OdfNamespace ns, string localName)
    {
        switch (ns)
        {
            case OdfNamespace.Loext:
                foreach ((string effectName, string feature) in s_effects)
                {
                    if (string.Equals(effectName, localName, StringComparison.Ordinal))
                    {
                        Omit(EffectCode, feature);
                        return;
                    }
                }

                Omit(OmissionCode, "odf.extension.loext." + localName);
                break;
            case OdfNamespace.PowerSharp:
                Omit(OmissionCode, "odf.extension.ps");
                break;
            case OdfNamespace.Officeooo or OdfNamespace.Drawooo or OdfNamespace.Tableooo or OdfNamespace.Calcext or OdfNamespace.Ooo or OdfNamespace.Ooow or OdfNamespace.Oooc:
                Omit(OmissionCode, "odf.extension." + OdfNamespaces.PrefixOf(ns) + "." + localName);
                break;
            default:
                Omit(OmissionCode, "odf.foreign");
                break;
        }
    }

    private readonly record struct LaterConstruct(OdfNamespace Namespace, string LocalName, bool IsElement, OdfVersion Since, string Feature);

    private sealed class OmissionComparer : IComparer<(string Code, string Feature)>
    {
        public static OmissionComparer Instance { get; } = new();

        public int Compare((string Code, string Feature) x, (string Code, string Feature) y)
        {
            int byCode = string.CompareOrdinal(x.Code, y.Code);
            return byCode != 0 ? byCode : string.CompareOrdinal(x.Feature, y.Feature);
        }
    }
}
