// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Formats.Pptx.Mapping;

/// <summary>
/// Maps the sections of a presentation (<see cref="Presentation.Sections"/>) to the extension of <c>p:presentation/p:extLst</c> with the URI
/// <c>{521415D9-36F7-43E2-AB2F-B90AF26B5E84}</c>, <c>p14:sectionLst</c>, and back ([MS-PPTX] 2.2.5; spec 07 section 3.4, SR-DOM-012, FR-DOM-141, section 6.5; spec 21
/// section 5.6).
/// </summary>
/// <remarks>
/// <para>
/// <b>Mapping.</b> Each <c>p14:section</c> becomes a <see cref="Section"/> in document order: <c>name</c> is <see cref="Section.Name"/> (an <c>xsd:string</c>, read as it
/// is) and <c>id</c>, an <c>ST_Guid</c>, is <see cref="Section.Id"/>. <c>p14:sldIdLst/p14:sldId@id</c> lists the slides of the section by the slide IDs of
/// <c>p:sldIdLst</c> (INV-DOM-2), in slide order. A section that is written has the braced upper-case GUID of SR-DOM-012, its name, and its slide IDs, an empty
/// <c>p14:sldIdLst</c> for an empty section. The element is written only for a presentation that has sections (or a save plan that has some): a presentation without
/// sections has no extension, and an extension that the file had is dropped once the sections are gone.
/// </para>
/// <para>
/// <b>Two steps.</b> The extension sits in the extension list at the end of <c>p:presentation</c>, behind <c>p:sldIdLst</c>, but the slides of the model are only made once
/// the whole part has been read (<see cref="Parts.PresentationPartReader"/>, which makes the pages after the last child). <see cref="ReadExtension"/> is the read delegate of the
/// extension table: it reads the element into a pending list that waits on the presentation, and <see cref="Resolve"/>, which the part reader calls after it attached the
/// slides, repairs the list against the slides and creates the sections. A pending list that is never resolved is not an error: the presentation has no sections.
/// </para>
/// <para>
/// <b>Load repair (spec 07 section 6.5, <c>PS0705</c>).</b> The listed slide IDs are looked up among the slides whose ID the file gave and kept (an ID that the part reader had
/// to repair, PS0701, is not the ID the section list means). Then, in this order: a slide ID that names no slide is dropped; a slide listed twice keeps its first section (first
/// in document order); the slides are walked in slide order and a slide that no section lists joins the section of its predecessor, or the first section when it is the first
/// slide; a slide whose section lies before the section of its predecessor in the list - which is what a section whose slides are not contiguous in slide order looks like
/// from its later slides on - joins the section of its predecessor too. The last rule also covers sections that appear in the file in another order than their slides, so that
/// the sections are the runs of the slide sequence in section order (INV-DOM-5); spec 07 names only the non-contiguous case, see the report of T07.03.04. Slide order is never
/// changed. One <c>PS0705</c> is reported for the part when any slide ID was dropped or any slide was moved to another section by these rules, and when a section's GUID was
/// not usable (empty, or the GUID of another section); a missing or invalid GUID is reported when it is read (PS0410, PS0415) and gets a deterministic new GUID without a
/// second report. Sections beyond <c>MaxSections</c> are left out (PS0510), which leaves their slides unlisted.
/// </para>
/// <para>
/// <b>Not through the public operations.</b> The sections of a load are created with <see cref="SectionCollection.CreateSection(Guid, string, out bool)"/> and attached with
/// the reader's attach (<c>AttachLastForRead</c>), whose runs are set from the repaired counts: nothing is recorded, journaled or counted as a change, and the ref numbers of
/// the sections follow document order (FR-DOM-174).
/// </para>
/// <para>
/// <b>Writing a subset.</b> The write delegates take either a <see cref="Presentation"/> or the <see cref="SlideSubsetPlan"/> of a save of selected slides
/// (FR-PPTX-009) as owner of the extension list; the plan holds the sections trimmed to the written slides, in the order of the presentation, and a section that had slides and
/// has none left is not written. <see cref="Write"/> takes any list of planned sections.
/// </para>
/// <para>
/// <b>Raw reading.</b> The extension is read as raw XML, as the creation ID is: through the processed view, the markup-compatibility reader would report the p14 elements as content of a
/// namespace that it neither understands nor finds ignorable (PS0653). The values are decoded here with the same codecs as the value reader (<see cref="OoxmlValues"/>); an
/// unbraced or non-canonical GUID is accepted without the PS0412 note, and the diagnostics of a value name the extension, as the raw text has no positions.
/// </para>
/// <para>
/// <b>Preservation.</b> Attributes and children of <c>p14:sectionLst</c>, <c>p14:section</c> and <c>p14:sldId</c> that the schema does not have, and any other content of the
/// extension element, are not kept: the model has no node to hold them. Other extensions of the list are preserved by the extension list handler, as always.
/// </para>
/// </remarks>
internal static class SectionListMapper
{
    /// <summary>The URI of the extension, upper case with braces (SR-PPTX-043).</summary>
    internal const string ExtensionUri = "{521415D9-36F7-43E2-AB2F-B90AF26B5E84}";

    private const string P14 = "http://schemas.microsoft.com/office/powerpoint/2010/main";
    private const string PrefixP14 = "p14";
    private const string SectionListName = "sectionLst";
    private const string SectionName = "section";
    private const string SlideIdListName = "sldIdLst";
    private const string SlideIdName = "sldId";
    private const string NameAttribute = "name";
    private const string IdAttribute = "id";

    private static readonly DiagnosticDescriptor s_invalidValue = new(
        DiagnosticCode.Parse("PS0410", CultureInfo.InvariantCulture),
        "InvalidValue",
        DiagnosticSeverity.Warning,
        DiagnosticCategory.SourceCorruption,
        CompositeFormatTemplate.Parse("A value could not be parsed for its type, or a required value is missing; the default is used."),
        "ps0410");

    private static readonly DiagnosticDescriptor s_invalidGuid = new(
        DiagnosticCode.Parse("PS0415", CultureInfo.InvariantCulture),
        "InvalidGuid",
        DiagnosticSeverity.Warning,
        DiagnosticCategory.SourceCorruption,
        CompositeFormatTemplate.Parse("Not an ST_Guid value."),
        "ps0415");

    private static readonly PptxAttributeOrder s_sectionOrder = new(NameAttribute, IdAttribute);
    private static readonly PptxAttributeOrder s_slideIdOrder = new(IdAttribute);

    // The lists that were read and wait for the slides of their presentation.
    private static readonly ConditionalWeakTable<Presentation, PendingSectionList> s_pending = new();

    /// <summary>Tells whether a presentation, or the plan of a save of selected slides, has sections to write.</summary>
    /// <param name="owner">The owner of the extension list: a <see cref="Presentation"/> or a <see cref="SlideSubsetPlan"/>; any other owner has no sections.</param>
    /// <returns><see langword="true"/> when at least one section is to be written.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="owner"/> is <see langword="null"/>.</exception>
    public static bool HasSections(object owner)
    {
        ArgumentNullException.ThrowIfNull(owner);
        return owner switch
        {
            SlideSubsetPlan plan => !plan.Sections.IsDefaultOrEmpty,
            Presentation presentation => presentation.SectionsOrNull is { Count: > 0 },
            _ => false,
        };
    }

    /// <summary>
    /// Lists the sections of a presentation as the sections of a save that writes every slide: each section with its slides, in section order. A presentation without
    /// sections gives an empty list.
    /// </summary>
    /// <param name="presentation">The presentation.</param>
    /// <returns>The planned sections.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    public static ImmutableArray<PlannedSection> PlanAll(Presentation presentation)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        if (presentation.SectionsOrNull is not { Count: > 0 } sections)
        {
            return [];
        }

        ImmutableArray<PlannedSection>.Builder planned = ImmutableArray.CreateBuilder<PlannedSection>(sections.Count);
        foreach (Section section in sections)
        {
            planned.Add(new PlannedSection(section, [.. section.Slides]));
        }

        return planned.MoveToImmutable();
    }

    // ---- writing ----------------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Writes the content of the <c>p:ext</c> of the section list, <c>p14:sectionLst</c>: the write delegate of the extension table (SR-DOM-012). The root of the part declares
    /// <c>p14</c>.
    /// </summary>
    /// <param name="writer">The writer, inside the <c>p:ext</c> element.</param>
    /// <param name="owner">The presentation, or the <see cref="SlideSubsetPlan"/> of the save.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static void WriteExtension(PptxXmlWriter writer, object owner)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(owner);
        switch (owner)
        {
            case SlideSubsetPlan plan:
                Write(writer, plan.Sections);
                break;
            case Presentation presentation:
                Write(writer, PlanAll(presentation));
                break;
            default:
                break;
        }
    }

    /// <summary>
    /// Writes <c>p14:sectionLst</c> for an explicit list of sections, each with the slides it holds in the list: the section name and GUID (braced, upper case), and the ID of
    /// each slide. Nothing is written for an empty list.
    /// </summary>
    /// <param name="writer">The writer, inside the <c>p:ext</c> element, with <c>p14</c> declared.</param>
    /// <param name="sections">The sections in section order; each one's slides in slide order.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> or <paramref name="sections"/> is <see langword="null"/>.</exception>
    public static void Write(PptxXmlWriter writer, IReadOnlyList<PlannedSection> sections)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(sections);
        if (sections.Count == 0)
        {
            return;
        }

        writer.StartElement(PrefixP14, SectionListName);
        for (int i = 0; i < sections.Count; i++)
        {
            PlannedSection planned = sections[i];
            writer.StartElement(PrefixP14, SectionName, s_sectionOrder);
            writer.WriteAttribute(NameAttribute, TagsMapper.EscapeUnrepresentable(planned.Section.Name));
            writer.WriteGuid(IdAttribute, planned.Section.Id);
            writer.StartElement(PrefixP14, SlideIdListName);
            if (!planned.Slides.IsDefault)
            {
                foreach (Slide slide in planned.Slides)
                {
                    writer.StartElement(PrefixP14, SlideIdName, s_slideIdOrder);
                    writer.WriteInt64(IdAttribute, slide.PageId);
                    writer.EndElement();
                }
            }

            writer.EndElement();
            writer.EndElement();
        }

        writer.EndElement();
    }

    // ---- reading ----------------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Reads the <c>p:ext</c> of the section list into a pending list of the presentation: the read delegate of the extension table. <see cref="Resolve"/> makes the sections once
    /// the slides exist. The first <c>p14:sectionLst</c> of the extension is read; the reader ends on the end tag of the <c>p:ext</c> element or on it when it is empty.
    /// </summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="reader">The reader, on the start tag of the <c>p:ext</c> element.</param>
    /// <param name="owner">The presentation; another owner is ignored.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">A limit that fails the load was exceeded.</exception>
    public static void ReadExtension(PptxReadContext context, PptxPartReader reader, object owner)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(owner);
        if (owner is not Presentation presentation)
        {
            return;
        }

        // The element is read as raw XML, not through the processed view: the markup-compatibility reader reports an element of a namespace that the part neither
        // understands nor declares ignorable (PS0653) when it moves to one, and p14 is neither, although PowerPoint writes it.
        DiagnosticLocation location = reader.CurrentLocation();
        string raw = reader.ReadRawElement(out _);
        PendingSectionList? list = new RawReader(context, location).Read(raw);
        if (list is not null)
        {
            s_pending.AddOrUpdate(presentation, list);
        }
    }

    /// <summary>
    /// Makes the sections of the list that <see cref="ReadExtension"/> found, once the slides are attached, with the repairs of spec 07 section 6.5 (PS0705); see the remarks of the
    /// class. A presentation whose part had no section list is not changed.
    /// </summary>
    /// <param name="context">The read context of the load, whose limits become the limits of the sections.</param>
    /// <param name="presentation">The presentation whose slides are attached.</param>
    /// <param name="slidesByFileId">The slides that kept the ID the file gave them, by that ID.</param>
    /// <param name="partName">The name of the presentation part, which PS0705 is reported for once.</param>
    /// <returns>The number of sections that were created.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static int Resolve(PptxReadContext context, Presentation presentation, IReadOnlyDictionary<uint, Slide> slidesByFileId, string partName)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(slidesByFileId);
        ArgumentNullException.ThrowIfNull(partName);
        if (!s_pending.TryGetValue(presentation, out PendingSectionList? pending))
        {
            return 0;
        }

        _ = s_pending.Remove(presentation);
        List<PendingSection> listed = pending.Sections;
        if (listed.Count == 0)
        {
            return 0;
        }

        var positions = new Dictionary<Slide, int>(presentation.Slides.Count, ReferenceEqualityComparer.Instance);
        foreach (Slide slide in presentation.Slides)
        {
            positions.Add(slide, positions.Count);
        }

        bool repaired = pending.DroppedEntries;
        int[] counts = Partition(listed, positions, slidesByFileId, ref repaired);

        SectionCollection sections = presentation.Sections;
        sections.Limits = context.Scope.Limits;
        for (int i = 0; i < listed.Count; i++)
        {
            PendingSection source = listed[i];
            Section section = sections.CreateSection(source.Id, source.Name, out bool idKept);

            // An unusable GUID is a repair; a missing or invalid one was reported when it was read.
            repaired |= !idKept && source.HasValidId;
            section.SetRun(0, counts[i]);
            sections.AttachLastForRead(section);
        }

        if (repaired)
        {
            context.Scope.Diagnostics.Report(DiagnosticDescriptors.SectionsRepaired, pending.Location, default, partName);
        }

        return listed.Count;
    }

    // The number of slides of each section after the repair rules, in section order; repaired tells whether any rule changed something.
    private static int[] Partition(
        List<PendingSection> listed,
        Dictionary<Slide, int> positions,
        IReadOnlyDictionary<uint, Slide> slidesByFileId,
        ref bool repaired)
    {
        // The section that lists each slide: the first one in document order, the first entry within it.
        int[] assigned = new int[positions.Count];
        Array.Fill(assigned, -1);
        for (int section = 0; section < listed.Count; section++)
        {
            foreach (uint id in listed[section].SlideIds)
            {
                if (!slidesByFileId.TryGetValue(id, out Slide? slide) || !positions.TryGetValue(slide, out int position) || assigned[position] >= 0)
                {
                    repaired = true;
                    continue;
                }

                assigned[position] = section;
            }
        }

        // The runs, walking the slides in slide order: a slide takes the section of its predecessor when no section lists it or when its own section lies before the
        // predecessor's; the first slide of an unlisted start goes to the first section.
        int[] counts = new int[listed.Count];
        int current = -1;
        for (int position = 0; position < assigned.Length; position++)
        {
            int section = assigned[position];
            if (section < 0)
            {
                section = Math.Max(current, 0);
                repaired = true;
            }
            else if (section < current)
            {
                section = current;
                repaired = true;
            }

            current = section;
            counts[section]++;
        }

        return counts;
    }

    // ---- state of one read ------------------------------------------------------------------------------------------------------------

    // The list that was read, waiting for the slides.
    private sealed class PendingSectionList
    {
        public PendingSectionList(DiagnosticLocation location)
        {
            Location = location;
        }

        public DiagnosticLocation Location { get; }

        public List<PendingSection> Sections { get; } = [];

        // The number of slide IDs kept over all sections, which the limit of slides bounds.
        public long KeptIds { get; set; }

        // A slide ID that was dropped while reading: it has no value, or the list holds more IDs than the presentation may have slides.
        public bool DroppedEntries { get; set; }
    }

    private sealed class PendingSection
    {
        public PendingSection(string name, Guid id, bool hasValidId)
        {
            Name = name;
            Id = id;
            HasValidId = hasValidId;
        }

        public string Name { get; }

        public Guid Id { get; }

        // The attribute held an ST_Guid; false when it was missing or not a GUID, which the value reader reported.
        public bool HasValidId { get; }

        public List<uint> SlideIds { get; } = [];
    }

    // Reads the raw text of the extension: the first p14:sectionLst with its sections and their slide IDs. The text came from the reader of a well-formed part; a
    // prefix that it does not declare (declared by an ancestor of the extension) is the only way to make the parser fail, and the list is then not read.
    private sealed class RawReader
    {
        private static readonly XmlReaderSettings s_settings = new()
        {
            ConformanceLevel = ConformanceLevel.Fragment,
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            CheckCharacters = false,
            IgnoreComments = true,
            IgnoreProcessingInstructions = true,
            IgnoreWhitespace = true,
        };

        private readonly PptxReadContext _context;
        private readonly DiagnosticLocation _location;

        public RawReader(PptxReadContext context, DiagnosticLocation location)
        {
            _context = context;
            _location = location;
        }

        public PendingSectionList? Read(string raw)
        {
            PendingSectionList? list = null;
            try
            {
                using var text = new StringReader(raw);
                using var xml = XmlReader.Create(text, s_settings);
                long maxIds = _context.Scope.Limits.MaxSlides;
                bool inList = false;
                bool full = false;
                bool inIds = false;
                PendingSection? section = null;
                while (xml.Read())
                {
                    if (xml.NodeType != XmlNodeType.Element)
                    {
                        continue;
                    }

                    switch (xml.Depth)
                    {
                        case 1:
                            // Only the first list is read, the others are left out.
                            inList = list is null && IsP14(xml, SectionListName);
                            section = null;
                            inIds = false;
                            if (inList)
                            {
                                list = new PendingSectionList(_location);
                            }

                            break;
                        case 2:
                            inIds = false;
                            section = null;
                            if (inList && !full && IsP14(xml, SectionName))
                            {
                                // The sections over the limit are left out; PS0510 is reported once.
                                if (_context.Scope.Budget.Check(LimitIds.MaxSections, list!.Sections.Count + 1L, _location) == LimitDecision.Clamp)
                                {
                                    full = true;
                                }
                                else
                                {
                                    section = ReadSection(xml);
                                    list.Sections.Add(section);
                                }
                            }

                            break;
                        case 3:
                            inIds = section is not null && IsP14(xml, SlideIdListName);
                            break;
                        case 4:
                            if (inIds && IsP14(xml, SlideIdName))
                            {
                                ReadSlideId(xml, section!, list!, maxIds);
                            }

                            break;
                        default:
                            break;
                    }
                }
            }
            catch (XmlException)
            {
                return null;
            }

            return list;
        }

        private PendingSection ReadSection(XmlReader xml)
        {
            string? name = xml.GetAttribute(NameAttribute);
            if (name is null)
            {
                // The attribute is required; the name is empty.
                Report(s_invalidValue, "p14:section/@name");
                name = string.Empty;
            }

            string? idText = xml.GetAttribute(IdAttribute);
            ValueParseResult<Guid> id = OoxmlValues.ParseGuid(idText);
            switch (id.Status)
            {
                case ValueParseStatus.Empty:
                    Report(s_invalidValue, "p14:section/@id");
                    break;
                case ValueParseStatus.Invalid:
                    Report(s_invalidGuid, "p14:section/@id");
                    break;
                default:
                    break;
            }

            bool valid = id.Status is not (ValueParseStatus.Empty or ValueParseStatus.Invalid);
            return new PendingSection(name, valid ? id.Value : Guid.Empty, valid);
        }

        private void ReadSlideId(XmlReader xml, PendingSection section, PendingSectionList list, long maxIds)
        {
            ValueParseResult<long> id = OoxmlValues.ParseInteger(xml.GetAttribute(IdAttribute), 0, uint.MaxValue, ParseStrictness.Lenient);
            if (id.Status is ValueParseStatus.Empty or ValueParseStatus.Invalid)
            {
                Report(s_invalidValue, "p14:sldId/@id");
                list.DroppedEntries = true;
            }
            else if (list.KeptIds >= maxIds)
            {
                // More entries than the presentation can have slides: the entry cannot name a slide once.
                list.DroppedEntries = true;
            }
            else
            {
                section.SlideIds.Add((uint)id.Value);
                list.KeptIds++;
            }
        }

        private void Report(DiagnosticDescriptor descriptor, string name)
        {
            // Once per part and attribute (FR-DIA-042); the raw text has no line numbers of its own, so the diagnostics name the extension.
            _context.Scope.Diagnostics.Report(descriptor, _location, default, name);
        }

        private static bool IsP14(XmlReader xml, string localName)
        {
            return string.Equals(xml.NamespaceURI, P14, StringComparison.Ordinal) && string.Equals(xml.LocalName, localName, StringComparison.Ordinal);
        }
    }
}
