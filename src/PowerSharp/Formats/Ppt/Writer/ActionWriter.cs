// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.Tables;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Formats.Ppt.Writer;

/// <summary>
/// Writes the actions of shapes and texts as <c>InteractiveInfo</c> containers and the external hyperlinks that they name: the inverse of <c>InteractiveInfoMapper</c> and
/// <c>ExHyperlinkMapper</c> (spec 22, section 5.6, FR-PPT-326).
/// </summary>
/// <remarks>
/// <para>
/// <b>Links</b> to addresses, files, slides and slides of other presentations are external hyperlinks with an identifier; equal links share one. The jumps of a show, macros, programs, OLE
/// verbs, media and custom shows need none.
/// </para>
/// <para>
/// <b>What is lost:</b> the target frame, the history flag and the color source of a link, and the screen tip of an action that is no external hyperlink. An action that the model does not know
/// is reported with <c>PS0102</c>.
/// </para>
/// </remarks>
/// <param name="objects">Gives the identifiers of external hyperlinks and sounds.</param>
/// <param name="losses">Receives what the format has no action for.</param>
internal sealed class ActionWriter(ExternalObjectWriter objects, PptWriteLosses losses)
{
    private const ushort FriendlyNameInstance = 0;
    private const ushort TargetInstance = 1;
    private const ushort NameInstance = 2;
    private const ushort LocationInstance = 3;
    private const ushort ScreenTipInstance = 1;
    private const byte AnimatedFlag = 1;
    private const byte StopSoundFlag = 2;
    private const byte ShowReturnFlag = 4;
    private const string FileScheme = "file:///";

    private readonly Dictionary<ExternalLink, uint> _ids = [];
    private readonly List<(uint Id, string ScreenTip)> _screenTips = [];

    /// <summary>Gets or sets the pages of the file, which give the identifiers of slides.</summary>
    internal PptWriteContext? Context { get; set; }

    /// <summary>Writes the container of an action.</summary>
    /// <param name="writer">The writer, in the client data of a shape or the client text box.</param>
    /// <param name="link">The action.</param>
    /// <param name="isHover">Whether it acts when the pointer is over the object, and not at a click.</param>
    /// <returns><see langword="false"/> when the action does nothing or the format does not have it, and nothing was written.</returns>
    internal bool Write(RecordWriter writer, Hyperlink link, bool isHover)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(link);
        bool hasEffect = link.Sound is not null || link.EndSounds || link.HighlightClick;
        if (ToAction(link) is not { } action)
        {
            if (link.ActionType != HyperlinkActionType.NoAction)
            {
                _ = losses.Report(
                    DiagnosticDescriptors.ContentNotConvertible,
                    ConversionLossKind.Dropped,
                    LossSeverity.Major,
                    "action." + link.ActionType.ToString(),
                    "omitted: the format has no such action, or its target is not in the presentation",
                    arguments: [new KeyValuePair<string, string>("kind", "action"), new KeyValuePair<string, string>("name", MessageText.Sanitize(link.RawAction ?? link.ActionType.ToString()))],
                    key: "action");
            }

            if (!hasEffect)
            {
                return false;
            }

            action = new Action(PptAction.None);
        }

        writer.BeginContainer((ushort)RecordType.InteractiveInfo, isHover ? (ushort)1 : (ushort)0);
        writer.BeginAtom((ushort)RecordType.InteractiveInfoAtom);
        writer.WriteUInt32(link.Sound is { } sound ? objects.AddSound(sound.Name, sound.Data) : 0);
        writer.WriteUInt32(action.External is { } external ? AddLink(external) : 0);
        writer.WriteByte((byte)action.Kind);
        writer.WriteByte(action.Verb);
        writer.WriteByte(action.Jump);
        writer.WriteByte((byte)((link.HighlightClick ? AnimatedFlag : 0) | (link.EndSounds ? StopSoundFlag : 0) | (action.Returns ? ShowReturnFlag : 0)));
        writer.WriteByte((byte)action.LinkKind);
        writer.WriteByte(0);
        writer.WriteByte(0);
        writer.WriteByte(0);
        writer.EndAtom();
        if (action.Name is { } name)
        {
            ProgTagWriter.WriteString(writer, NameInstance, name);
        }

        writer.EndContainer();
        return true;
    }

    /// <summary>Writes the <c>ExHyperlink9Container</c> of each link that has a screen tip.</summary>
    /// <param name="writer">The writer, in the data of the <c>___PPT9</c> tag of the document.</param>
    internal void WriteScreenTips(RecordWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        foreach ((uint id, string screenTip) in _screenTips)
        {
            writer.BeginContainer((ushort)RecordType.ExternalHyperlink9);
            WriteId(writer, id);
            ProgTagWriter.WriteString(writer, ScreenTipInstance, screenTip);
            writer.EndContainer();
        }
    }

    /// <summary>Gives the path that PowerPoint writes for a <c>file</c> address with a drive or a server, which the reader makes such an address of.</summary>
    /// <param name="address">The address or path.</param>
    /// <returns>The path; another address as it is.</returns>
    internal static string ToPath(string address)
    {
        ArgumentNullException.ThrowIfNull(address);
        if (!address.StartsWith(FileScheme, StringComparison.OrdinalIgnoreCase))
        {
            return address;
        }

        string path = address[FileScheme.Length..];
        bool isDrive = path.Length > 2 && char.IsAsciiLetter(path[0]) && path[1] == ':' && path[2] is '\\' or '/';
        return isDrive || path.StartsWith(@"\\", StringComparison.Ordinal) ? path : address;
    }

    private static void WriteId(RecordWriter writer, uint id)
    {
        writer.BeginAtom((ushort)RecordType.ExternalHyperlinkAtom);
        writer.WriteUInt32(id);
        writer.EndAtom();
    }

    private static void WriteLink(RecordWriter writer, uint id, ExternalLink link)
    {
        writer.BeginContainer((ushort)RecordType.ExternalHyperlink);
        WriteId(writer, id);
        ProgTagWriter.WriteString(writer, FriendlyNameInstance, link.FriendlyName);
        if (link.Target is { } target)
        {
            ProgTagWriter.WriteString(writer, TargetInstance, target);
        }

        if (link.Location is { } location)
        {
            ProgTagWriter.WriteString(writer, LocationInstance, location);
        }

        writer.EndContainer();
    }

    private uint AddLink(ExternalLink link)
    {
        if (!_ids.TryGetValue(link, out uint id))
        {
            id = objects.Add((writer, own) => WriteLink(writer, own, link));
            _ids.Add(link, id);
            if (link.ScreenTip is { Length: > 0 } tip)
            {
                _screenTips.Add((id, tip));
            }
        }

        return id;
    }

    // The table of section 5.6 from the model to the file.
    private Action? ToAction(Hyperlink link)
    {
        switch (link.ActionType)
        {
            case HyperlinkActionType.NextSlide:
                return Jump(1);
            case HyperlinkActionType.PreviousSlide:
                return Jump(2);
            case HyperlinkActionType.FirstSlide:
                return Jump(3);
            case HyperlinkActionType.LastSlide:
                return Jump(4);
            case HyperlinkActionType.LastViewedSlide:
                return Jump(5);
            case HyperlinkActionType.EndShow:
                return Jump(6);
            case HyperlinkActionType.Url when link.Url is { Length: > 0 } url:
                return External(PptLinkKind.Url, url, url, link.Tooltip);
            case HyperlinkActionType.OpenFile when link.Path is { Length: > 0 } file:
                return External(PptLinkKind.File, ToPath(file), ToPath(file), link.Tooltip);
            case HyperlinkActionType.OpenPresentation when link.Path is { Length: > 0 } path:
                return ToPresentation(link, ToPath(path));
            case HyperlinkActionType.Slide when link.TargetSlide is { } slide && Context?.Plan.Find(slide) is { } page:
                string title = CleanTitle(slide.GetTitle()) is { Length: > 0 } text ? text : FormattableString.Invariant($"Slide {slide.Number}");
                return new Action(PptAction.Hyperlink)
                {
                    LinkKind = PptLinkKind.Slide,
                    External = new ExternalLink(title, null, FormattableString.Invariant($"{page.RecordId},{slide.Number},{title}"), link.Tooltip),
                };
            case HyperlinkActionType.CustomShow when link.TargetCustomShow is { Name: { Length: > 0 } show }:
                return new Action(PptAction.CustomShow) { LinkKind = PptLinkKind.CustomShow, Name = show, Returns = link.ReturnAfterCustomShow };
            case HyperlinkActionType.StartStopMedia:
                return new Action(PptAction.Media);
            case HyperlinkActionType.Macro when link.MacroName is { Length: > 0 } macro:
                return new Action(PptAction.Macro) { Name = macro };
            case HyperlinkActionType.Program when link.Path is { Length: > 0 } program:
                return new Action(PptAction.Program) { Name = ToPath(program) };
            case HyperlinkActionType.OleVerb when link.OleVerb is >= 0 and <= byte.MaxValue:
                return new Action(PptAction.Ole) { Verb = (byte)link.OleVerb.Value };
            default:
                return null;
        }
    }

    private static Action Jump(byte jump)
    {
        return new Action(PptAction.Jump) { Jump = jump };
    }

    // The file has the part behind the number sign by itself, and an address of this document has no other part.
    private static Action External(PptLinkKind kind, string address, string name, string? screenTip)
    {
        int mark = address.IndexOf('#', StringComparison.Ordinal);
        string? target = mark < 0 ? address : mark == 0 ? null : address[..mark];
        string? location = mark < 0 || mark == address.Length - 1 ? null : address[(mark + 1)..];
        return new Action(PptAction.Hyperlink) { LinkKind = kind, External = new ExternalLink(name, target ?? (location is null ? address : null), location, screenTip) };
    }

    private static Action ToPresentation(Hyperlink link, string path)
    {
        Action action = External(PptLinkKind.Presentation, path, path, link.Tooltip);

        // A link without a slide opens the first one, which the reader states as a number.
        if (action.External is { Location: null } external && link.SlideIndexInTarget is { } number && (number != 1 || !string.IsNullOrEmpty(link.SlideTitleInTarget)))
        {
            // Nobody knows the identifier of the slide, so the number counts.
            string title = CleanTitle(link.SlideTitleInTarget) is { Length: > 0 } text ? text : FormattableString.Invariant($"Slide {number}");
            return action with { External = external with { Location = FormattableString.Invariant($"-1,{number},{title}") } };
        }

        return action;
    }

    private static string CleanTitle(string? title)
    {
        return title is null ? string.Empty : MessageText.Sanitize(title).Trim();
    }

    private readonly record struct Action(PptAction Kind)
    {
        internal PptLinkKind LinkKind { get; init; } = PptLinkKind.Nil;

        internal byte Jump { get; init; }

        internal byte Verb { get; init; }

        internal bool Returns { get; init; }

        internal string? Name { get; init; }

        internal ExternalLink? External { get; init; }
    }

    private sealed record ExternalLink(string FriendlyName, string? Target, string? Location, string? ScreenTip);
}
