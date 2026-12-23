// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Globalization;
using System.Xml.Linq;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Ppt.Document;
using PowerSharp.Formats.Ppt.Media;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.Slides;
using PowerSharp.Formats.Ppt.Tables;
using PowerSharp.Formats.Pptx.Animation;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Transitions;

namespace PowerSharp.Formats.Ppt.Timing;

/// <summary>Reads the <c>SlideShowSlideInfoAtom</c> of a slide or master into its transition (FR-PPT-205 to FR-PPT-208, T22.14.05).</summary>
/// <remarks>
/// The records are the whole story: [MS-PPT] defines no other place for a transition. PowerPoint stores the transitions that came after PowerPoint 2003 as a fade and
/// forgets them, also for itself.
/// </remarks>
internal static class TransitionReader
{
    private const int AtomLength = 13;
    private const uint ManualAdvance = 1;
    private const uint HasSound = 1 << 4;
    private const uint LoopSound = 1 << 6;
    private const uint StopSound = 1 << 8;
    private const uint AutoAdvance = 1 << 10;

    private static readonly string?[] s_speeds = ["slow", "med", null];

    /// <summary>Reads the transition of a page.</summary>
    /// <param name="reader">The reader of the container.</param>
    /// <param name="container">The container of the page.</param>
    /// <param name="page">The page.</param>
    /// <param name="sounds">The sounds of the document.</param>
    /// <param name="reporter">Receives <c>PS2206</c>.</param>
    /// <param name="inherited">The atom of the slide master, or <see langword="null"/>. The records of a layout repeat it, which gives the layout nothing of its own.</param>
    /// <returns>The content of the atom, or <see langword="null"/>.</returns>
    internal static byte[]? Read(
        RecordReader reader, in RecordEntry container, SlideBase page, PptSounds? sounds, DiagnosticsReporter reporter, byte[]? inherited = null)
    {
        if (!DocumentReports.TryFindAtom(reader, container, (ushort)RecordType.SlideShowSlideInfoAtom, AtomLength, out RecordEntry record, out ReadOnlySequence<byte> body))
        {
            return null;
        }

        byte[] atom = body.ToArray();
        if (inherited is not null && atom.AsSpan().SequenceEqual(inherited))
        {
            return atom;
        }

        uint word = DocumentReports.ReadUInt32(body, 8);
        uint flags = word >> 16;
        if (!TransitionMap.TryCreate((byte)(word >> 8), (byte)word, out XElement? effect))
        {
            PageRecords.Preserve(reader, record, page);
            DocumentReports.Report(reporter, DiagnosticDescriptors.UnexpectedRecordVersionInstanceOrDuplicate, record.Offset, "effectType");
            return atom;
        }

        // A time is in the file also when it does not count. One beyond the range of the model is shortened.
        int time = (int)DocumentReports.ReadUInt32(body, 0);
        byte speed = atom[AtomLength - 1];
        uint soundIdRef = DocumentReports.ReadUInt32(body, 4);
        XElement element = TimingXml.Element(
            "transition",
            TimingXml.Attribute("spd", speed < s_speeds.Length ? s_speeds[speed] : null),
            TimingXml.Attribute("advClick", (flags & ManualAdvance) == 0 ? "0" : null),
            (flags & AutoAdvance) == 0 ? null : TimingXml.Attribute("advTm", Math.Clamp(time, 0, (int)SlideTransition.MaxAdvanceAfter.TotalMilliseconds)),
            effect,
            CreateSound(flags, soundIdRef, sounds));
        var transition = new SlideTransition();
        transition.SetState(Pptx.Animation.TransitionReader.ReadElement(element, _ => sounds?.GetBlob(soundIdRef), null));
        PageAnimationMapper.SetTransition(page, transition);
        return atom;
    }

    private static XElement? CreateSound(uint flags, uint soundIdRef, PptSounds? sounds)
    {
        if ((flags & HasSound) != 0 && sounds?.GetBlob(soundIdRef) is not null)
        {
            return TimingXml.Element(
                "sndAc",
                TimingXml.Element(
                    "stSnd",
                    TimingXml.Attribute("loop", (flags & LoopSound) != 0 ? "1" : null),
                    TimingXml.Element(
                        "snd",
                        new XAttribute(TimingXml.Embed, soundIdRef.ToString(CultureInfo.InvariantCulture)),
                        TimingXml.Attribute("name", sounds.GetName(soundIdRef)))));
        }

        return (flags & StopSound) != 0 ? TimingXml.Element("sndAc", TimingXml.Element("endSnd")) : null;
    }
}
