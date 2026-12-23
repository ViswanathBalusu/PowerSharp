// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Text;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Packaging.Opc;
using PowerSharp.Vba;

namespace PowerSharp.Formats.Pptx.Mapping;

/// <summary>
/// Reads and writes the hyperlink elements of DrawingML, <c>a:hlinkClick</c>, <c>a:hlinkHover</c> and <c>a:hlinkMouseOver</c>
/// (<c>CT_Hyperlink</c>, ECMA-376 Part 1 section 20.1.2.2.23), as <see cref="Hyperlink"/> values (spec 07 section 6.11, SR-DOM-080 to SR-DOM-084,
/// FR-DOM-227). The shape mapper calls it for the two links of <c>p:cNvPr</c> and the text mapper for the two links of <c>a:rPr</c>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Reading.</b> <see cref="Read"/> is called with the reader on the start tag of the element and leaves it on the end tag, or on the start tag when the
/// element is empty, as the readers of the other mappers do. The <c>action</c> attribute is parsed by <c>PpActionUri</c> and decides what the relationship
/// <c>r:id</c> means:
/// </para>
/// <list type="table">
/// <listheader><term>Element</term><description>Result</description></listheader>
/// <item><term>no <c>action</c>, <c>r:id</c> of an external relationship</term><description>A <see cref="HyperlinkActionType.Url"/> link with the target exactly as the relationship holds it (FR-DOM-223).</description></item>
/// <item><term>no <c>action</c>, no <c>r:id</c>, <c>invalidUrl</c></term><description>A URL link with the <c>invalidUrl</c> text, whose <see cref="Hyperlink.IsValidUri"/> is <see langword="false"/> when it is not a URI reference.</description></item>
/// <item><term>no <c>action</c>, no <c>r:id</c>, no <c>invalidUrl</c></term><description><see cref="Hyperlink.None"/> (SR-DOM-084).</description></item>
/// <item><term><c>ppaction://noaction</c></term><description><see cref="Hyperlink.None"/>, with the other attributes.</description></item>
/// <item><term><c>hlinkshowjump</c>, <c>media</c>, <c>macro</c>, <c>ole</c></term><description>The jump, media, macro or OLE verb action; no relationship is used.</description></item>
/// <item><term><c>hlinksldjump</c></term><description>A slide link: the relationship leads to the part of a slide of the presentation. When it does not, the link becomes <see cref="Hyperlink.None"/> with PS0703 (FR-DOM-225).</description></item>
/// <item><term><c>customshow?id=N&amp;return=B</c></term><description>A custom-show link; an identifier that no custom show has gives <see cref="Hyperlink.None"/> with PS0703.</description></item>
/// <item><term><c>hlinkfile</c>, <c>hlinkpres</c>, <c>program</c></term><description>A file, presentation or program link whose path is the target of the external relationship.</description></item>
/// <item><term>any other value</term><description>An <see cref="HyperlinkActionType.Unknown"/> link that keeps the raw action and the target of the relationship, so that it is written back as it was (AP2). So does a known action whose string has parameters that the action does not use.</description></item>
/// </list>
/// <para>
/// The attributes <c>tgtFrame</c>, <c>tooltip</c>, <c>history</c>, <c>highlightClick</c> and <c>endSnd</c> map to their members, an empty <c>tgtFrame</c> or
/// <c>tooltip</c> to <see langword="null"/>. The strings are <c>xsd:string</c> and are not decoded. <c>a:snd</c> maps to <see cref="Hyperlink.Sound"/> through the
/// relationship of its <c>r:embed</c> (SR-DOM-083); a sound whose relationship is missing or has no data is dropped with PS2012. The extension of
/// <c>ahyp:hlinkClr</c> maps to <see cref="Hyperlink.ColorSource"/>, found through the extension table of chapter 21 (SR-DOM-082, FR-DOM-227); every other
/// extension is returned as raw XML in <see cref="HyperlinkRead.Extensions"/>.
/// </para>
/// <para>
/// <b>Writing.</b> <see cref="Write"/> writes the element with the attributes in schema order and <c>r:id</c> always present, the way PowerPoint writes it. A URL
/// and a file, presentation or program path go through an external relationship, a slide through an internal one, a sound through an audio relationship;
/// <see cref="IHyperlinkWriteHost"/> adds them. A URL that is not a valid URI reference has no relationship: it is written as <c>invalidUrl</c> with an empty
/// <c>r:id</c> (FR-DOM-223). A <c>noaction</c> link that was read is written back as it was. <see cref="Hyperlink.None"/> is written as <c>r:id=""</c> and <c>action="ppaction://noaction"</c> only when it has attributes, a sound or
/// extensions that must be kept, and is otherwise left out (SR-DOM-084). A slide or custom show that the save does not write makes the link no action
/// (FR-PPTX-009). A character that XML 1.0 forbids in a string is written as U+FFFD, since <c>xsd:string</c> has no escape for it.
/// </para>
/// <para>
/// <b>Macro links.</b> A save that drops the VBA project passes the plan of <see cref="MacroHyperlinkCleanup"/> and the node that holds the slot: the link
/// is then written as <see cref="MacroHyperlinkCleanup.Effective"/> returns it, so that no macro action reaches a macro-free file and nothing of the macro,
/// its tooltip or its sound stays (FR-VBA-101, spec 33 open question 9). The model is not changed.
/// </para>
/// <para>
/// <b>Namespaces.</b> The part writer calls <see cref="RegisterNamespaces"/> for each link before it starts the root, so that <c>r</c> and, for the text color
/// extension, <c>ahyp</c> are declared there (FR-PPTX-061).
/// </para>
/// </remarks>
internal static class HyperlinkMapper
{
    /// <summary>The relationship type of an external hyperlink, a file, a presentation or a program (ECMA-376 Part 1 section 15.2.3, Transitional form).</summary>
    public const string HyperlinkRelationshipType = OoxmlNamespaces.TransitionalRelationshipTypePrefix + "hyperlink";

    /// <summary>The relationship type of a slide (Transitional form).</summary>
    public const string SlideRelationshipType = OoxmlNamespaces.TransitionalRelationshipTypePrefix + "slide";

    /// <summary>The relationship type of an audio part (Transitional form).</summary>
    public const string AudioRelationshipType = OoxmlNamespaces.TransitionalRelationshipTypePrefix + "audio";

    /// <summary>The namespace of <c>ahyp:hlinkClr</c> ([MS-ODRAWXML] 2.35).</summary>
    public const string ColorExtensionNamespace = "http://schemas.microsoft.com/office/drawing/2018/hyperlinkcolor";

    private const string A = PptxNames.DrawingMl;
    private const string ColorElement = "ahyp:hlinkClr";
    private const string ThemeColorToken = "hlink";
    private const string TextColorToken = "tx";

    private static readonly PptxAttributeOrder s_linkOrder = new("r:id", "invalidUrl", "action", "tgtFrame", "tooltip", "history", "highlightClick", "endSnd");
    private static readonly PptxAttributeOrder s_soundOrder = new("r:embed", "name", "builtIn");
    private static readonly PptxAttributeOrder s_extensionOrder = new("uri");
    private static readonly PptxAttributeOrder s_colorOrder = new("val");

    // The raw XML of an extension is well-formed, was read under the limits of the part and has no document type declaration.
    private static readonly XmlReaderSettings s_rawSettings = new()
    {
        ConformanceLevel = ConformanceLevel.Fragment,
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
        IgnoreComments = true,
        IgnoreProcessingInstructions = true,
        IgnoreWhitespace = true,
    };

    /// <summary>Gets the name of the element that holds the link of a trigger (SR-DOM-080).</summary>
    /// <param name="trigger">The trigger.</param>
    /// <param name="owner">The kind of element that holds the link.</param>
    /// <returns><c>hlinkClick</c>; for a hover, <c>hlinkHover</c> of a shape and <c>hlinkMouseOver</c> of text.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="trigger"/> or <paramref name="owner"/> is not a member of its enumeration.</exception>
    public static string GetElementName(HyperlinkTrigger trigger, HyperlinkOwnerKind owner)
    {
        if (!Enum.IsDefined(owner))
        {
            throw new ArgumentOutOfRangeException(nameof(owner), owner, "The owner kind is not defined.");
        }

        return trigger switch
        {
            HyperlinkTrigger.Click => "hlinkClick",
            HyperlinkTrigger.Hover => owner == HyperlinkOwnerKind.Shape ? "hlinkHover" : "hlinkMouseOver",
            _ => throw new ArgumentOutOfRangeException(nameof(trigger), trigger, "The trigger is not defined."),
        };
    }

    /// <summary>Registers the namespaces that <see cref="Write"/> uses for a link on the root of the part (FR-PPTX-061).</summary>
    /// <param name="namespaces">The namespace set of the part.</param>
    /// <param name="link">The link the part holds, or <see langword="null"/> for a slot without one.</param>
    /// <exception cref="ArgumentNullException"><paramref name="namespaces"/> is <see langword="null"/>.</exception>
    public static void RegisterNamespaces(NamespaceOrder namespaces, Hyperlink? link)
    {
        ArgumentNullException.ThrowIfNull(namespaces);
        if (link is null || ReferenceEquals(link, Hyperlink.None))
        {
            return;
        }

        _ = namespaces.UseKnown("a");
        _ = namespaces.UseKnown("r");
        if (link.ColorSource == HyperlinkColorSource.Text)
        {
            _ = namespaces.UseKnown("ahyp");
        }
    }

    // ---- reading -----------------------------------------------------------------------------------------------------------------------

    /// <summary>Reads the hyperlink element that the reader is on.</summary>
    /// <param name="context">The read context of the load, which gives the limits.</param>
    /// <param name="reader">The reader, on the start tag of <c>a:hlinkClick</c>, <c>a:hlinkHover</c> or <c>a:hlinkMouseOver</c>. On return it is on the end tag of the element, or on its start tag when it is empty.</param>
    /// <param name="values">The value reader of <paramref name="reader"/>.</param>
    /// <param name="host">The part that holds the element: its relationships and what they lead to.</param>
    /// <returns>The link, and the extensions that the mapper keeps as raw XML.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The reader is not on the start tag of an element.</exception>
    public static HyperlinkRead Read(PptxReadContext context, PptxPartReader reader, PptxValueReader values, IHyperlinkReadHost host)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(host);
        _ = reader.MoveToElement();
        if (reader.NodeType != XmlNodeType.Element)
        {
            throw new ArgumentException("The reader must be on the start tag of the hyperlink element.", nameof(reader));
        }

        string parentName = reader.LocalName;
        string? relationshipId = reader.GetAttribute("id", PptxNames.Relationships);
        string? invalidUrl = reader.GetAttribute("invalidUrl");
        string? action = reader.GetAttribute("action");
        string? targetFrame = reader.GetAttribute("tgtFrame");
        string? tooltip = reader.GetAttribute("tooltip");
        bool history = true;
        if (values.TryReadBoolean("history", out bool historyValue))
        {
            history = historyValue;
        }

        _ = values.TryReadBoolean("highlightClick", out bool highlightClick);
        _ = values.TryReadBoolean("endSnd", out bool endSounds);

        Hyperlink link = ResolveTarget(reader, host, relationshipId, action, invalidUrl);
        var content = new ChildContent();
        ReadChildren(context, reader, values, host, parentName, content);

        string? tooltipText = string.IsNullOrEmpty(tooltip) ? null : tooltip;
        string? frameText = string.IsNullOrEmpty(targetFrame) ? null : targetFrame;
        if (tooltipText is not null || frameText is not null || !history || highlightClick || endSounds || content.Sound is not null
            || content.Color != HyperlinkColorSource.Theme)
        {
            link = link with
            {
                Tooltip = tooltipText,
                TargetFrame = frameText,
                History = history,
                HighlightClick = highlightClick,
                EndSounds = endSounds,
                Sound = content.Sound,
                ColorSource = content.Color,
            };
        }

        return new HyperlinkRead(link, content.Extensions is null ? [] : [.. content.Extensions]);
    }

    private static Hyperlink ResolveTarget(PptxPartReader reader, IHyperlinkReadHost host, string? relationshipId, string? action, string? invalidUrl)
    {
        bool hasId = !string.IsNullOrEmpty(relationshipId);
        Relationship? relationship = hasId ? host.GetRelationship(relationshipId!) : null;
        if (hasId && relationship is null)
        {
            reader.Report(DiagnosticDescriptors.RelationshipTargetMissing, default, "hlink:" + relationshipId);
        }

        if (string.IsNullOrEmpty(action))
        {
            return ResolveWithoutAction(host, relationship, invalidUrl);
        }

        PpAction parsed = PpActionUri.Parse(action);
        if (parsed.ActionType == HyperlinkActionType.Unknown || parsed.HasExtraContent)
        {
            return Hyperlink.Unknown(action, relationship?.Target);
        }

        switch (parsed.ActionType)
        {
            case HyperlinkActionType.NoAction:
                // Its own instance, unlike Hyperlink.None: the writer keeps the element that a file holds, also one with nothing in it.
                return Hyperlink.None with { };
            case HyperlinkActionType.NextSlide:
                return Hyperlink.NextSlide;
            case HyperlinkActionType.PreviousSlide:
                return Hyperlink.PreviousSlide;
            case HyperlinkActionType.FirstSlide:
                return Hyperlink.FirstSlide;
            case HyperlinkActionType.LastSlide:
                return Hyperlink.LastSlide;
            case HyperlinkActionType.LastViewedSlide:
                return Hyperlink.LastViewedSlide;
            case HyperlinkActionType.EndShow:
                return Hyperlink.EndShow;
            case HyperlinkActionType.StartStopMedia:
                return Hyperlink.StartStopMedia;
            case HyperlinkActionType.Macro:
                return Hyperlink.RunMacro(parsed.MacroName!) with { ReadAction = new Hyperlink.SourceText(action) };
            case HyperlinkActionType.OleVerb:
                return Hyperlink.InvokeOleVerb(parsed.OleVerb!.Value);
            case HyperlinkActionType.Slide:
                if (relationship is { TargetMode: TargetMode.Internal, ResolvedTarget: { } slidePart } && host.FindSlide(slidePart) is { } slide)
                {
                    return Hyperlink.ToSlide(slide);
                }

                ReportTargetRemoved(reader, "slide:" + relationshipId);
                return Hyperlink.None;
            case HyperlinkActionType.CustomShow:
                uint showId = parsed.CustomShowId!.Value;
                if (host.FindCustomShow(showId) is { } show)
                {
                    return Hyperlink.ToCustomShow(show, parsed.ReturnAfterCustomShow) with { ReadAction = new Hyperlink.SourceText(action) };
                }

                ReportTargetRemoved(reader, "customshow:" + showId.ToString(System.Globalization.CultureInfo.InvariantCulture));
                return Hyperlink.None;
            default:
                // The file, presentation and program actions, whose path is the target of the relationship; without one there is no link to build.
                if (relationship is null || relationship.Target.Length == 0)
                {
                    return Hyperlink.Unknown(action, null);
                }

                return parsed.ActionType switch
                {
                    HyperlinkActionType.OpenFile => Hyperlink.OpenFile(relationship.Target),
                    HyperlinkActionType.Program => Hyperlink.RunProgram(relationship.Target),
                    _ => Hyperlink.OpenPresentation(relationship.Target, parsed.SlideIndex) with { SlideTitleInTarget = parsed is { SlideIndex: not null, SlideTitle: "" } ? null : parsed.SlideTitle, ReadAction = new Hyperlink.SourceText(action) },
                };
        }
    }

    private static Hyperlink ResolveWithoutAction(IHyperlinkReadHost host, Relationship? relationship, string? invalidUrl)
    {
        if (relationship is not null)
        {
            if (relationship.TargetMode == TargetMode.External)
            {
                if (relationship.Target.Length > 0)
                {
                    return Hyperlink.ToUrl(relationship.Target, allowUnsafeScheme: true);
                }
            }
            else if (relationship.ResolvedTarget is { } part && host.FindSlide(part) is { } slide)
            {
                return Hyperlink.ToSlide(slide);
            }
            else
            {
                return Hyperlink.Unknown(null, relationship.Target);
            }
        }

        return string.IsNullOrEmpty(invalidUrl) ? Hyperlink.None : Hyperlink.ToUrl(invalidUrl, allowUnsafeScheme: true);
    }

    private static void ReportTargetRemoved(PptxPartReader reader, string key)
    {
        reader.Report(DiagnosticDescriptors.HyperlinkTargetRemoved, default, key);
    }

    private static void ReadChildren(PptxReadContext context, PptxPartReader reader, PptxValueReader values, IHyperlinkReadHost host, string parentName, ChildContent content)
    {
        if (reader.IsEmptyElement)
        {
            return;
        }

        int depth = reader.Depth;
        bool onNextNode = false;
        while (onNextNode || reader.Read())
        {
            onNextNode = false;
            if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth)
            {
                break;
            }

            if (reader.NodeType != XmlNodeType.Element)
            {
                continue;
            }

            if (IsDrawingElement(reader, "snd"))
            {
                ReadSound(reader, values, host, content);
                reader.Skip();
                onNextNode = true;
            }
            else if (IsDrawingElement(reader, "extLst"))
            {
                ReadExtensionList(context, reader, parentName, content);
            }
            else
            {
                // The schema has no other child; whatever else is here is not content of a hyperlink.
                reader.Skip();
                onNextNode = true;
            }
        }
    }

    private static void ReadSound(PptxPartReader reader, PptxValueReader values, IHyperlinkReadHost host, ChildContent content)
    {
        string? embed = reader.GetAttribute("embed", PptxNames.Relationships);
        string name = reader.GetAttribute("name") ?? string.Empty;
        _ = values.TryReadBoolean("builtIn", out bool builtIn);
        Relationship? relationship = string.IsNullOrEmpty(embed) ? null : host.GetRelationship(embed);
        if (relationship is not null && host.TryReadAudio(relationship, out ReadOnlyMemory<byte> wav) && !wav.IsEmpty)
        {
            content.Sound = HyperlinkSound.FromWav(name, wav, builtIn);
        }
        else
        {
            reader.Report(DiagnosticDescriptors.SoundOrMediaRelationshipMissing, default, "hlink-sound:" + embed);
        }
    }

    private static void ReadExtensionList(PptxReadContext context, PptxPartReader reader, string parentName, ChildContent content)
    {
        if (reader.IsEmptyElement)
        {
            return;
        }

        int depth = reader.Depth;
        bool onNextNode = false;
        while (onNextNode || reader.Read())
        {
            onNextNode = false;
            if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth)
            {
                break;
            }

            if (reader.NodeType != XmlNodeType.Element)
            {
                continue;
            }

            if (IsDrawingElement(reader, "ext"))
            {
                onNextNode = ReadExtension(context, reader, parentName, content);
            }
            else
            {
                reader.Skip();
                onNextNode = true;
            }
        }
    }

    // Returns whether the reader is already on the node after the extension.
    private static bool ReadExtension(PptxReadContext context, PptxPartReader reader, string parentName, ChildContent content)
    {
        string? uri = reader.GetAttribute("uri");
        if (!content.HasColor && uri is not null && IsColorExtension(parentName, uri))
        {
            ReadColorExtension(reader, content);
            return false;
        }

        if (content.Extensions is { } kept && kept.Count >= context.Scope.Limits.MaxExtensionsPerList)
        {
            reader.Skip();
            return true;
        }

        string xml = reader.ReadRawElement(out _);
        content.Extensions ??= [];
        content.Extensions.Add(xml);
        return false;
    }

    private static bool IsColorExtension(string parentName, string uri)
    {
        return PptxExtensions.Default.TryGet(A, parentName, uri, out PptxExtensionRow? row)
            && string.Equals(row.Element, ColorElement, StringComparison.Ordinal);
    }

    // The extension is read as raw XML, not through the processed view: the markup-compatibility reader reports an element of a namespace that the part does not
    // declare ignorable (PS0653) when it moves to one, and ahyp is neither, although PowerPoint writes it. The raw text is the ext element alone.
    private static void ReadColorExtension(PptxPartReader reader, ChildContent content)
    {
        string xml = reader.ReadRawElement(out _);
        using var text = new StringReader(xml);
        using var parsed = XmlReader.Create(text, s_rawSettings);
        while (parsed.Read())
        {
            if (parsed.NodeType != XmlNodeType.Element
                || !string.Equals(parsed.NamespaceURI, ColorExtensionNamespace, StringComparison.Ordinal)
                || !string.Equals(parsed.LocalName, "hlinkClr", StringComparison.Ordinal))
            {
                continue;
            }

            string? token = parsed.GetAttribute("val");
            if (string.Equals(token, ThemeColorToken, StringComparison.Ordinal))
            {
                content.HasColor = true;
            }
            else if (string.Equals(token, TextColorToken, StringComparison.Ordinal))
            {
                content.HasColor = true;
                content.Color = HyperlinkColorSource.Text;
            }
            else
            {
                reader.Report(DiagnosticDescriptors.InvalidAttributeValueIgnored, default, "hlink-color:" + token);
            }

            break;
        }
    }
    private static bool IsDrawingElement(PptxPartReader reader, string localName)
    {
        return string.Equals(reader.LocalName, localName, StringComparison.Ordinal)
            && string.Equals(reader.NamespaceURI, A, StringComparison.Ordinal);
    }

    // ---- writing -----------------------------------------------------------------------------------------------------------------------

    /// <summary>Writes the hyperlink element of one slot.</summary>
    /// <param name="writer">The writer, in the content of <c>p:cNvPr</c> or <c>a:rPr</c>, where the element belongs.</param>
    /// <param name="stored">The link the model holds in the slot, or <see langword="null"/> for none, which writes nothing.</param>
    /// <param name="container">The node that holds the slot, as <see cref="HyperlinkUse.Container"/> gives it; required with <paramref name="cleanup"/>, otherwise it is not used.</param>
    /// <param name="trigger">The trigger of the slot.</param>
    /// <param name="owner">The kind of element that holds the slot.</param>
    /// <param name="host">The part that is written: where relationships are added.</param>
    /// <param name="cleanup">The plan of a save that drops the VBA project, or <see langword="null"/> when the save keeps macros.</param>
    /// <param name="extensions">The raw extensions that <see cref="Read"/> returned for the slot, or default for none.</param>
    /// <returns><see langword="true"/> when an element was written.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> or <paramref name="host"/> is <see langword="null"/>, or <paramref name="container"/> is when <paramref name="cleanup"/> is given.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="trigger"/> or <paramref name="owner"/> is not a member of its enumeration.</exception>
    public static bool Write(
        PptxXmlWriter writer,
        Hyperlink? stored,
        ModelNode? container,
        HyperlinkTrigger trigger,
        HyperlinkOwnerKind owner,
        IHyperlinkWriteHost host,
        MacroHyperlinkCleanup? cleanup = null,
        ImmutableArray<string> extensions = default)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(host);
        string elementName = GetElementName(trigger, owner);
        Hyperlink? link = stored;
        cleanup ??= container is null ? null : host.MacroCleanup;
        if (cleanup is not null)
        {
            ArgumentNullException.ThrowIfNull(container);
            link = cleanup.Effective(container, trigger, stored);
            if (!ReferenceEquals(link, stored))
            {
                extensions = default;
            }
        }

        if (link is null)
        {
            return false;
        }

        string relationshipId = string.Empty;
        string? invalidUrl = null;
        string? action;
        switch (link.ActionType)
        {
            case HyperlinkActionType.Url:
                action = null;
                if (link.IsValidUri)
                {
                    relationshipId = host.AddExternalRelationship(link.Url!);
                }
                else
                {
                    invalidUrl = link.Url;
                }

                break;
            case HyperlinkActionType.Slide:
                string? slideId = host.AddSlideRelationship(link.TargetSlide!);
                if (slideId is null)
                {
                    action = PpActionUri.NoActionValue;
                }
                else
                {
                    relationshipId = slideId;
                    action = PpActionUri.SlideJumpValue;
                }

                break;
            case HyperlinkActionType.CustomShow:
                uint? showId = host.GetCustomShowId(link.TargetCustomShow!);
                action = showId is null ? PpActionUri.NoActionValue : PpActionUri.Format(link, showId);
                break;
            case HyperlinkActionType.OpenFile:
            case HyperlinkActionType.Program:
                relationshipId = host.AddExternalRelationship(link.Path!);
                action = PpActionUri.Format(link);
                break;
            case HyperlinkActionType.OpenPresentation:
                relationshipId = host.AddExternalRelationship(link.Path!);

                // PowerPoint always writes the title next to the index; a link that was not read from a file has none, so it is written empty.
                action = PpActionUri.Format(new PpAction(
                    HyperlinkActionType.OpenPresentation,
                    SlideIndex: link.SlideIndexInTarget,
                    SlideTitle: link.SlideTitleInTarget ?? (link.SlideIndexInTarget is null ? null : string.Empty)));
                break;
            case HyperlinkActionType.Unknown:
                action = link.RawAction;
                if (link.RawTarget is not null)
                {
                    relationshipId = host.AddExternalRelationship(link.RawTarget);
                }

                break;
            default:
                action = PpActionUri.Format(link);
                break;
        }

        // The form of the file stays, for example a custom show without its return parameter, while it still means the same.
        if (link.ReadAction.Value is { } read && action is not null && !string.Equals(read, action, StringComparison.Ordinal) && PpActionUri.Parse(read) == PpActionUri.Parse(action))
        {
            action = read;
        }

        bool isNoAction = action is not null && string.Equals(action, PpActionUri.NoActionValue, StringComparison.Ordinal);
        // A link that does nothing and was read from a file, which is not the Hyperlink.None that a caller assigns, stays in the file.
        bool wasRead = link.ActionType == HyperlinkActionType.NoAction && !ReferenceEquals(link, Hyperlink.None);
        if (isNoAction && !wasRead && !HasContentToKeep(link, extensions))
        {
            return false;
        }

        WriteElement(writer, elementName, link, relationshipId, invalidUrl, action, host, extensions);
        return true;
    }

    private static void WriteElement(
        PptxXmlWriter writer,
        string elementName,
        Hyperlink link,
        string relationshipId,
        string? invalidUrl,
        string? action,
        IHyperlinkWriteHost host,
        ImmutableArray<string> extensions)
    {
        writer.StartElement("a", elementName, s_linkOrder);
        writer.WriteAttribute("r:id", relationshipId);
        if (!string.IsNullOrEmpty(invalidUrl))
        {
            writer.WriteAttribute("invalidUrl", XmlSafe(invalidUrl));
        }

        if (!string.IsNullOrEmpty(action))
        {
            writer.WriteAttribute("action", XmlSafe(action));
        }

        if (!string.IsNullOrEmpty(link.TargetFrame))
        {
            writer.WriteAttribute("tgtFrame", XmlSafe(link.TargetFrame));
        }

        if (!string.IsNullOrEmpty(link.Tooltip))
        {
            writer.WriteAttribute("tooltip", XmlSafe(link.Tooltip));
        }

        writer.WriteBoolean("history", link.History, omitWhen: true);
        writer.WriteBoolean("highlightClick", link.HighlightClick, omitWhen: false);
        writer.WriteBoolean("endSnd", link.EndSounds, omitWhen: false);

        if (link.Sound is { } sound)
        {
            string embed = host.AddAudioRelationship(sound);
            writer.StartElement("a", "snd", s_soundOrder);
            writer.WriteAttribute("r:embed", embed);
            writer.WriteAttribute("name", XmlSafe(sound.Name), omitWhen: string.Empty);
            writer.WriteBoolean("builtIn", sound.BuiltIn, omitWhen: false);
            writer.EndElement();
        }

        bool hasExtensions = !extensions.IsDefaultOrEmpty;
        if (link.ColorSource != HyperlinkColorSource.Theme || hasExtensions)
        {
            writer.StartElement("a", "extLst");
            if (link.ColorSource == HyperlinkColorSource.Text)
            {
                writer.StartElement("a", "ext", s_extensionOrder);
                writer.WriteAttribute("uri", GetColorExtensionUri(elementName));
                writer.StartElement("ahyp", "hlinkClr", s_colorOrder);
                writer.WriteAttribute("val", TextColorToken);
                writer.EndElement();
                writer.EndElement();
            }

            if (hasExtensions)
            {
                foreach (string xml in extensions)
                {
                    writer.Writer.WriteRaw(xml);
                }
            }

            writer.EndElement();
        }

        writer.EndElement();
    }

    private static string GetColorExtensionUri(string elementName)
    {
        foreach (PptxExtensionRow row in PptxExtensions.Default.GetRows(A, elementName))
        {
            if (string.Equals(row.Element, ColorElement, StringComparison.Ordinal))
            {
                return row.Uri;
            }
        }

        throw new InvalidOperationException("The extension table of chapter 21 has no row for " + ColorElement + " under " + elementName + ".");
    }

    // Whether a link that does nothing has something that a file must keep (SR-DOM-084).
    private static bool HasContentToKeep(Hyperlink link, ImmutableArray<string> extensions)
    {
        return !string.IsNullOrEmpty(link.Tooltip)
            || !string.IsNullOrEmpty(link.TargetFrame)
            || !link.History
            || link.HighlightClick
            || link.EndSounds
            || link.Sound is not null
            || link.ColorSource != HyperlinkColorSource.Theme
            || !extensions.IsDefaultOrEmpty;
    }

    // An xsd:string attribute has no escape for the characters that XML 1.0 forbids, which the writer refuses.
    internal static string XmlSafe(string text)
    {
        int first = -1;
        for (int i = 0; i < text.Length; i++)
        {
            if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                i++;
            }
            else if (!XmlConvert.IsXmlChar(text[i]))
            {
                first = i;
                break;
            }
        }

        if (first < 0)
        {
            return text;
        }

        var builder = new StringBuilder(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                _ = builder.Append(c).Append(text[i + 1]);
                i++;
            }
            else
            {
                _ = builder.Append(XmlConvert.IsXmlChar(c) ? c : '\uFFFD');
            }
        }

        return builder.ToString();
    }

    // What the children of one hyperlink element hold.
    private sealed class ChildContent
    {
        public HyperlinkSound? Sound { get; set; }

        public HyperlinkColorSource Color { get; set; }

        public bool HasColor { get; set; }

        public List<string>? Extensions { get; set; }
    }
}
