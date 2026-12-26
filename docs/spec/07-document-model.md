# 07. Presentation document model

Status: Draft 0.1 · Area code: DOM · Epic: [E07](../backlog/E07-document-model.md) · Depends on: [01](01-architecture.md), [04](04-core-primitives.md), [05](05-diagnostics-limits-resources.md), [06](06-packaging.md), [08](08-themes-styles.md), [09](09-shapes-geometry.md), [11](11-text-model.md), [21](21-pptx-io.md), [38](38-ai-agent-interface.md)

## 1. Scope

In scope:

- The presentation root and the page hierarchy: slides, slide layouts, slide masters, notes slides, the notes master and the handout master; slide size, notes size and first slide number; the presentation-wide settings stored in `presentation.xml` and `presProps.xml`.
- Placeholders and the placeholder chain that every effective-value resolver walks.
- Header and footer visibility and text on every page kind.
- Sections; comments (legacy and modern threaded comments with status, replies and anchors) and comment authors.
- Document properties (core, extended, custom with typed values, heading pairs), custom XML parts, tags and customer data.
- Hyperlinks and actions (click and hover, `ppaction://` actions, sounds, tooltips, history, highlight, color source) as a value type carried by shapes and text runs.
- View properties (normal, slide, notes, outline, notes-text and sorter views, guides, grid, splitter bars), slide-show settings (show type, loop, narration, timings, pen and laser colors, ranges, media controls), custom shows, photo album, kinsoku and print settings.
- Editing the hierarchy: add, insert, remove, move, clone and import slides (the `Importer` with master/layout/theme merge policy and ID remapping); layout and master management; notes management; slide-size changes with scaling.
- `LoadOptions`, `Presentation.Inspect`/`PresentationInfo` and property-only rewrites.
- The default content used by `Presentation.Create()`, authored by the PowerSharp team.
- The AI surface for deck, slide, section, comment, property, header/footer, show-setting, layout and import operations.

Out of scope:

- Package structure, parts, relationships, element order and PPTX writing rules: [21](21-pptx-io.md). ZIP, OPC and markup compatibility primitives: [06](06-packaging.md).
- Themes, color maps and the style matrix: [08](08-themes-styles.md). Shape tree, shape IDs, `a16:creationId`, the decorative flag and geometry: [09](09-shapes-geometry.md). Fills, lines and backgrounds: [10](10-fill-line-effects-3d.md). Text bodies, list styles, master text styles, text fields and run-level hyperlink containers: [11](11-text-model.md). Fonts and embedded fonts: [12](12-fonts-text-layout.md). The table styles part: [13](13-tables.md). Media, OLE, ActiveX, 3D models and camera-feed objects: [15](15-media-ole-ink-zoom.md). Charts: [16](16-charts-model-data.md). Animation, timing, transitions and slide timings: [20](20-animation-transitions.md).
- PPT and ODP mappings of this model: [22](22-ppt-binary-io.md), [23](23-odp-io.md). Page composition into scenes: [24](24-scene-construction.md).
- Protection, write-protection hashes, read-only recommendation, signatures and sensitivity labels: [32](32-security.md). VBA: [33](33-vba.md).
- Text extraction, merge and compress helpers: [34](34-convenience-apis.md).
- Deck diff and three-way merge, document inspection and sanitization, slide-size reflow, brand kits and provenance marking: chapter 40.

## 2. Normative references

Editions follow ADR-0008: the newest published edition is normative and older editions are read.

- ECMA-376-1:2016 (5th edition) / ISO/IEC 29500-1:2016 with amendments:
  - §19.2 Presentation: `p:presentation`, `p:sldIdLst`, `p:sldMasterIdLst`, `p:notesMasterIdLst`, `p:handoutMasterIdLst`, `p:sldSz`, `p:notesSz`, `p:custShowLst`, `p:photoAlbum`, `p:kinsoku`, `p:custDataLst`, `p:presentationPr`, `p:showPr`, `p:prnPr`.
  - §19.3 Slides: `p:sld`, `p:sldLayout`, `p:sldMaster`, `p:notes`, `p:notesMaster`, `p:handoutMaster`, `p:cSld`, `p:ph`, `p:hf`, `p:viewPr` and its children.
  - §19.4 Comments: `p:cmAuthorLst`, `p:cmAuthor`, `p:cmLst`, `p:cm`.
  - §19.6 Programmable tags: `p:tagLst`, `p:tag`.
  - §19.7 Simple types: `ST_SlideId`, `ST_SlideMasterId`, `ST_SlideLayoutId`, `ST_SlideSizeCoordinate`, `ST_SlideSizeType`, `ST_SlideLayoutType`, `ST_PlaceholderType`, `ST_PlaceholderSize`, `ST_Direction`, `ST_ViewType`, `ST_SplitterBarState`, `ST_PhotoAlbumLayout`, `ST_PhotoAlbumFrameShape`, `ST_PrintWhat`, `ST_PrintColorMode`.
  - DrawingML hyperlinks: elements `a:hlinkClick`, `a:hlinkHover`, `a:hlinkMouseOver` (type `CT_Hyperlink`) and `a:snd`.
  - §22.2 Extended properties, §22.3 Custom properties, §22.4 Variant types, §22.5 Custom XML data properties.
- ECMA-376-2:2021 (Open Packaging Conventions): core properties (`cp:coreProperties`) and the thumbnail relationship.
- [MS-OI29500] revision 25.0 (2026-08-18): 2.1.1127 (placeholder matching for `p:ph`), 2.1.1136 and 2.1.1137 (legacy comment position relative to the slide, in eighth points), 2.1.1112 (`p:guide`).
- [MS-PPTX] revision 25.0 (2024-08-20): 2.1.5 and 2.1.6 (modern comment and author parts), 2.2.4 and 2.2.6 (show-property and recording extensions), 2.2.5 (`p14:sectionLst`), 2.2.9 (`p14:creationId`), 2.2.10 (comment extensions `p188:commentRel`, `p15:threadingInfo`, `p15:presenceInfo`), 2.2.11 (`p15:sldGuideLst`, `p15:notesGuideLst`), 2.2.14 (`p15:isNarration`), 2.2.17 to 2.2.20 (designer metadata), 2.22 (placeholder type extension, `cameo`), 2.4.3.3 (`p15:guide`, master units), 5.14 (p188 schema).
- [MS-ODRAWXML] revision 35.0 (2026-10-06): 2.25.1.2 (`a16:creationId`), 2.35 (`ahyp:hlinkClr`).
- DCMI Metadata Terms (Dublin Core) for core property semantics; W3C XML Schema 1.1 Part 2 `dateTime` and the W3CDTF profile.
- RFC 3986 (URI references), RFC 6068 (`mailto`), RFC 9562 §5.5 (name-based UUID version 5, used for deterministic GUIDs), BCP 47 (language tags).
- WCAG 2.2 §2.4.2 Page Titled (document title lint rule).

## 3. Concepts and model

### 3.1 Terms

| Term | Meaning |
|---|---|
| Page | Any of the six page kinds: slide, slide layout, slide master, notes slide, notes master, handout master. All share common slide data (`p:cSld`: name, background, shape tree, customer data, controls). |
| Placeholder | A shape whose `p:nvPr/p:ph` marks it as a slot that inherits from a placeholder on the page it is based on. |
| Placeholder chain | Slide placeholder → layout placeholder → master placeholder (notes slide placeholder → notes master placeholder). Used by every effective-value resolver (01 §6.3). |
| Header/footer items | Date/time, footer, slide number and (notes and handouts only) header placeholders. |
| Section | A named, contiguous run of slides. Sections partition the slide sequence. |
| Comment storage | `Legacy` (ECMA-376 §19.4 parts, optional `p15` threading) or `Modern` ([MS-PPTX] p188 threaded comments with status and anchors). |
| Ref number | A session-scoped numeric identity used in `section:` and `comment:` element refs (38 §4), because the file identifies sections by GUID and comments by GUID or (author, index). |
| Master unit | 1/576 inch (= 1/8 point = 1587.5 EMU); used by PowerPoint for guide positions and legacy comment positions. |

### 3.2 Invariants

| ID | Invariant |
|---|---|
| INV-DOM-1 | Every page belongs to exactly one presentation; every slide has exactly one layout; every layout belongs to exactly one master. |
| INV-DOM-2 | Slide IDs are unique and in 256..2147483647 (`ST_SlideId`). Master and layout IDs share one space, are unique across both kinds and are ≥ 2147483648 (`ST_SlideMasterId`, `ST_SlideLayoutId`). |
| INV-DOM-3 | A saved presentation has at least one master and every master has at least one layout. |
| INV-DOM-4 | At most one notes master and one handout master exist; notes slides exist only while a notes master exists. |
| INV-DOM-5 | Sections, when present, cover every slide exactly once, in slide order, as contiguous runs; empty sections are allowed. |
| INV-DOM-6 | Every comment's author is in `CommentAuthors`; every reply's parent is a top-level comment on the same slide. |
| INV-DOM-7 | Hyperlink slide targets, custom show slide lists, outline collapse entries and section slide lists reference slides of the same presentation. |
| INV-DOM-8 | Custom XML item IDs are unique; tags names are unique per owner (ordinal, ignoring case). |

### 3.3 Units and value conventions

- Lengths are `Length` (EMU, chapter 04). Slide sizes are 914400..51206400 EMU per side (`ST_SlideSizeCoordinate`).
- Guide positions (`p15:guide@pos`) and legacy comment positions (`p:cm/p:pos`) are master units in the file and `Length` in the model. Conversion: EMU = round(units × 1587.5), units = round(EMU / 1587.5), rounding half away from zero; the round trip is exact for integer master units.
- View scales are `Rational` values (chapter 04, `CT_Ratio`) built from the `n`/`d` fractions of `a:sx` and `a:sy`; percentages such as `p:restoredLeft@sz` are `Ratio`.
- Timestamps are `DateTimeOffset`. A file value without an offset is kept with `Offset = TimeSpan.Zero` and flagged `IsLocalTimeUnspecified`, and is written back in its original lexical form while unchanged.
- Declared values are nullable; `null` means absent in the file and resolves to the default stated in sections 4 and 5.

### 3.4 Model types (C# sketch)

```csharp
namespace PowerSharp;

public sealed class Presentation : IDisposable, IAsyncDisposable
{
    // Entry points (01 §5)
    public static Presentation Create(CreateOptions? options = null);
    public static Presentation Load(string path, LoadOptions? options = null);
    public static Presentation Load(Stream stream, LoadOptions? options = null);
    public static Presentation Load(ReadOnlyMemory<byte> data, LoadOptions? options = null);
    public static ValueTask<Presentation> LoadAsync(Stream stream, LoadOptions? options = null, CancellationToken ct = default);
    public static PresentationInfo Inspect(string path, InspectOptions? options = null);
    public static PresentationInfo Inspect(Stream stream, InspectOptions? options = null);
    public static void UpdateProperties(Stream input, Stream output, Action<DocumentProperties> edit,
                                        UpdatePropertiesOptions? options = null);

    public long Version { get; }
    public DocumentFormat? SourceFormat { get; }            // null for Create()
    public SlideCollection Slides { get; }
    public MasterCollection Masters { get; }
    public PresentationLayouts Layouts { get; }             // all layouts, master order then layout order
    public NotesMaster? NotesMaster { get; }
    public HandoutMaster? HandoutMaster { get; }
    public NotesMaster EnsureNotesMaster();
    public HandoutMaster EnsureHandoutMaster();
    public void RemoveNotesMaster();                         // throws while notes slides exist
    public void RemoveHandoutMaster();
    public SlideSize SlideSize { get; }
    public void SetSlideSize(SlideSize size, SlideSizeScaling scaling = SlideSizeScaling.DoNotScale);
    public Size NotesSize { get; set; }
    public int FirstSlideNumber { get; set; }                // 0..9999, default 1
    public SectionCollection Sections { get; }
    public CommentAuthorCollection CommentAuthors { get; }
    public CommentStorage CommentStorage { get; set; }       // AsLoaded, Legacy, Modern
    public IEnumerable<Comment> EnumerateComments();
    public DocumentProperties Properties { get; }
    public CustomXmlPartCollection CustomXmlParts { get; }  // every custom XML part in the package
    public CustomData CustomData { get; }                    // presentation-level p:custDataLst
    public PresentationHeaderFooter HeaderFooter { get; }
    public ViewProperties ViewProperties { get; }
    public SlideShowSettings SlideShow { get; }
    public CustomShowCollection CustomShows { get; }
    public PresentationSettings Settings { get; }            // p:presentation attributes
    public PrintSettings Print { get; }
    public PhotoAlbumSettings? PhotoAlbum { get; set; }
    public KinsokuSettings? Kinsoku { get; set; }
    public ListStyle DefaultTextStyle { get; }               // chapter 11
    public HyperlinkQuery Hyperlinks { get; }
    public Importer Importer { get; }                        // cross-presentation copies (section 6.7)
    public SlideBase? FindById(uint id);                     // slide, layout or master
    public void Save(string path, SaveOptions? options = null);
    public void Save(Stream stream, DocumentFormat format, SaveOptions? options = null);
    public ValueTask SaveAsync(Stream stream, DocumentFormat format, SaveOptions? options = null, CancellationToken ct = default);
}

public abstract class SlideBase : ModelNode
{
    public abstract PageKind Kind { get; }                   // Slide, Layout, Master, NotesSlide, NotesMaster, HandoutMaster
    public string? Name { get; set; }                        // p:cSld@name
    public uint? CreationId { get; }                         // p14:creationId
    public ShapeTree Shapes { get; }                         // chapter 09
    public Background? Background { get; set; }              // chapter 10, declared value
    public CustomData CustomData { get; }
    public ControlCollection Controls { get; }               // chapter 15
    public HyperlinkQuery Hyperlinks { get; }
    public string? GetTitle();
    public EffectiveTheme GetEffectiveTheme();               // chapter 08
}

public sealed class Slide : SlideBase
{
    public uint Id { get; }                                  // sldId@id
    public int Index { get; }                                // zero-based position
    public int Number { get; }                               // FirstSlideNumber + Index
    public bool Hidden { get; set; }                         // inverse of p:sld@show
    public bool ShowMasterShapes { get; set; }               // showMasterSp, default true
    public bool ShowMasterPlaceholderAnimations { get; set; } // showMasterPhAnim, default true
    public SlideLayout Layout { get; }
    public void ApplyLayout(SlideLayout layout, ApplyLayoutOptions? options = null);
    public void Reset();
    public NotesSlide? Notes { get; }
    public NotesSlide EnsureNotes();
    public void RemoveNotes();
    public SlideCommentCollection Comments { get; }
    public Section? Section { get; }
    public SlideHeaderFooter HeaderFooter { get; }
    public ThemeOverride? ThemeOverride { get; set; }        // chapter 08
    public SlideTransition? Transition { get; set; }         // chapter 20
    public TimingTree? Timing { get; }                       // chapter 20
    public void Remove();
}

public sealed class SlideLayout : SlideBase
{
    public uint Id { get; }                                  // sldLayoutId@id
    public SlideMaster Master { get; }
    public void MoveToMaster(SlideMaster target);
    public SlideLayoutType LayoutType { get; set; }          // default Custom
    public string? MatchingName { get; set; }
    public bool Preserve { get; set; }
    public bool UserDrawn { get; set; }
    public bool ShowMasterShapes { get; set; }
    public bool ShowMasterPlaceholderAnimations { get; set; }
    public HeaderFooterFlags? HeaderFooter { get; set; }     // p:hf; null = element absent
    public void ApplyHeaderFooterToDependents(HeaderFooterSettings settings);
    public DrawingGuideCollection Guides { get; }
    public ThemeOverride? ThemeOverride { get; set; }
    public IReadOnlyList<Slide> DependentSlides { get; }
    public Shape AddPlaceholder(PlaceholderKind kind, Rect bounds, string? customPrompt = null);
    public void Remove(SlideLayout? reassignTo = null);
}

public sealed class SlideMaster : SlideBase
{
    public uint Id { get; }                                  // sldMasterId@id
    public LayoutCollection Layouts { get; }
    public Theme Theme { get; set; }                         // chapter 08
    public ColorMap ColorMap { get; }                        // chapter 08
    public ListStyle TitleStyle { get; }                     // p:txStyles, chapter 11
    public ListStyle BodyStyle { get; }
    public ListStyle OtherStyle { get; }
    public bool Preserve { get; set; }
    public HeaderFooterFlags? HeaderFooter { get; set; }
    public void ApplyHeaderFooterToDependents(HeaderFooterSettings settings);
    public DrawingGuideCollection Guides { get; }
    public IReadOnlyList<Slide> DependentSlides { get; }
}

public sealed class NotesSlide : SlideBase
{
    public Slide Slide { get; }
    public bool ShowMasterShapes { get; set; }
    public bool ShowMasterPlaceholderAnimations { get; set; }
    public TextBody? NotesText { get; }                      // body placeholder text, chapter 11
    public string Text { get; set; }                         // plain-text view of NotesText
    public SlideHeaderFooter HeaderFooter { get; }
    public ThemeOverride? ThemeOverride { get; set; }
}

public sealed class NotesMaster : SlideBase
{
    public Theme Theme { get; set; }
    public ColorMap ColorMap { get; }
    public ListStyle NotesStyle { get; }                     // p:notesStyle
    public HeaderFooterFlags? HeaderFooter { get; set; }
    public DrawingGuideCollection Guides { get; }
}

public sealed class HandoutMaster : SlideBase
{
    public Theme Theme { get; set; }
    public ColorMap ColorMap { get; }
    public HeaderFooterFlags? HeaderFooter { get; set; }
    public DrawingGuideCollection Guides { get; }
}

public sealed class SlideCollection : IReadOnlyList<Slide>
{
    public Slide Add(SlideLayout layout);
    public Slide Insert(int index, SlideLayout layout);
    public Slide AddClone(Slide source, CloneOptions? options = null);
    public Slide InsertClone(int index, Slide source, CloneOptions? options = null);
    public void Remove(Slide slide);
    public void RemoveAt(int index);
    public void Move(Slide slide, int newIndex);
    public void Move(IReadOnlyList<Slide> slides, int newIndex);
    public int IndexOf(Slide slide);
    public Slide? FindById(uint id);
}

public sealed class LayoutCollection : IReadOnlyList<SlideLayout>           // per master
{
    public SlideLayout Add(SlideLayoutType type, string name);
    public SlideLayout Insert(int index, SlideLayoutType type, string name);
    public SlideLayout AddClone(SlideLayout source);
    public SlideLayout InsertClone(int index, SlideLayout source);
    public void Remove(SlideLayout layout, SlideLayout? reassignTo = null);
    public void RemoveAt(int index);
    public void Move(SlideLayout layout, int newIndex);
    public int RemoveUnused();
    public SlideLayout? FindByType(SlideLayoutType type);
    public SlideLayout? FindByName(string name);
}

public sealed class MasterCollection : IReadOnlyList<SlideMaster>
{
    public SlideMaster AddClone(SlideMaster source);
    public SlideMaster InsertClone(int index, SlideMaster source);
    public void Remove(SlideMaster master, SlideMaster? reassignTo = null);
    public void RemoveAt(int index);
    public int RemoveUnused(bool ignorePreserve = false);
}

public sealed class PresentationLayouts : IReadOnlyList<SlideLayout>
{
    public SlideLayout Add(SlideMaster master, SlideLayoutType type, string name);
    public SlideLayout AddClone(SlideLayout source, SlideMaster? targetMaster = null);
}

public readonly record struct SlideSize(Length Width, Length Height, SlideSizePreset Preset = SlideSizePreset.Custom)
{
    public SlideOrientation Orientation => Height > Width ? SlideOrientation.Portrait : SlideOrientation.Landscape;
    public static SlideSize FromPreset(SlideSizePreset preset, SlideOrientation orientation = SlideOrientation.Landscape);
}
public enum SlideSizePreset { Custom, Screen4x3, Letter, A4, Slide35mm, Overhead, Banner, Ledger, A3, B4Iso, B5Iso,
                              B4Jis, B5Jis, HagakiCard, Screen16x9, Screen16x10, Widescreen }
public enum SlideSizeScaling { DoNotScale, EnsureFit, Maximize }
public enum SlideOrientation { Landscape, Portrait }

public readonly record struct Placeholder(
    PlaceholderType Type = PlaceholderType.Object,
    uint? Index = null,                                      // null = idx absent (effective 0)
    PlaceholderOrientation Orientation = PlaceholderOrientation.Horizontal,
    PlaceholderSize Size = PlaceholderSize.Full,
    bool HasCustomPrompt = false)
{
    public uint EffectiveIndex => Index ?? 0;
    public const uint NoLayoutCounterpart = 4294967295;      // [MS-OI29500] 2.1.1127
}
public enum PlaceholderType { Object, Title, Body, CenteredTitle, Subtitle, DateTime, SlideNumber, Footer, Header,
                              Chart, Table, ClipArt, Diagram, Media, SlideImage, Picture, Unknown }
public enum PlaceholderKind { Content, VerticalContent, Text, VerticalText, Picture, Chart, Table, SmartArt, Media, OnlineImage }
public enum PlaceholderSize { Full, Half, Quarter }
public enum PlaceholderOrientation { Horizontal, Vertical }
// On shapes (chapter 09): Placeholder? Shape.Placeholder; Shape? GetPlaceholderParent(); IReadOnlyList<Shape> GetPlaceholderChain();
//                         PlaceholderBinding ExplainPlaceholderBinding(); string? PromptText

public sealed record HeaderFooterFlags(bool SlideNumber = true, bool Header = true, bool Footer = true, bool DateTime = true);
public sealed class SlideHeaderFooter                        // slides and notes slides
{
    public bool IsFooterVisible { get; }        public void SetFooterVisible(bool visible);
    public bool IsSlideNumberVisible { get; }   public void SetSlideNumberVisible(bool visible);
    public bool IsDateTimeVisible { get; }      public void SetDateTimeVisible(bool visible);
    public bool IsHeaderVisible { get; }        public void SetHeaderVisible(bool visible);   // notes slides only
    public string? FooterText { get; set; }
    public string? HeaderText { get; set; }                  // notes slides only
    public DateTimeItem? DateTime { get; set; }              // Fixed(text) or Auto(fieldType, language)
}
public sealed record HeaderFooterSettings(bool? FooterVisible = null, string? FooterText = null, bool? SlideNumberVisible = null,
    bool? DateTimeVisible = null, DateTimeItem? DateTime = null, bool? HeaderVisible = null, string? HeaderText = null,
    bool ExcludeTitleSlides = false, HeaderFooterScope Scope = HeaderFooterScope.Slides);
public sealed class PresentationHeaderFooter { public void Apply(HeaderFooterSettings settings); }

public sealed class Section : ModelNode
{
    public Guid Id { get; }                                   // p14:section@id
    public int RefNumber { get; }                             // section:<n> refs
    public string Name { get; set; }
    public IReadOnlyList<Slide> Slides { get; }
    public Slide? FirstSlide { get; }
}
public sealed class SectionCollection : IReadOnlyList<Section>
{
    public Section Add(string name, Slide firstSlide);
    public Section AddEmpty(string name, int index);
    public Section Append(string name);
    public void Remove(Section section, SectionRemoval mode = SectionRemoval.KeepSlides);
    public void Move(Section section, int newIndex);
    public void MoveSlides(IReadOnlyList<Slide> slides, Section target, int? indexInSection = null);
    public int IndexOf(Section section);
    public void Clear();
}

public sealed class CommentAuthor : ModelNode
{
    public string Name { get; set; }
    public string Initials { get; set; }
    public uint? LegacyId { get; }                            // p:cmAuthor@id
    public Guid? ModernId { get; }                            // p188:author@id
    public string? UserId { get; set; }
    public string? ProviderId { get; set; }
    public int ColorIndex { get; set; }                       // clrIdx
    public IReadOnlyList<Comment> Comments { get; }
}
public sealed class Comment : ModelNode
{
    public int RefNumber { get; }                             // comment:<n> refs
    public Slide Slide { get; }
    public CommentAuthor Author { get; }
    public string Text { get; set; }
    public DateTimeOffset? Created { get; set; }
    public Point? Position { get; set; }
    public CommentStorage Storage { get; }                    // Legacy or Modern
    public CommentStatus? Status { get; set; }                // modern only: Active, Resolved, Closed
    public CommentAnchor Anchor { get; set; }                 // modern only; legacy = SlideAnchor
    public Comment? Parent { get; }
    public IReadOnlyList<Comment> Replies { get; }
    public Comment AddReply(CommentAuthor author, string text, DateTimeOffset? created = null);
    public void Remove();
}
public abstract record CommentAnchor;
public sealed record SlideAnchor : CommentAnchor;
public sealed record ShapeAnchor(uint ShapeId, Guid? CreationId) : CommentAnchor;
public sealed record TextRangeAnchor(uint ShapeId, Guid? CreationId, int Start, int Length) : CommentAnchor;
public sealed record UnknownAnchor(string RawXml) : CommentAnchor;

public sealed class DocumentProperties : ModelNode
{
    public CoreProperties Core { get; }
    public ExtendedProperties Extended { get; }
    public CustomPropertyCollection Custom { get; }
    public void ClearBuiltIn();
    public DocumentProperties Clone();
}
public readonly record struct HeadingPair(string Name, int Count);
public readonly record struct PropertyValue    // Kind: String, Int32, Int64, UInt32, UInt64, Double, Single, Decimal,
{                                               //       Currency, Boolean, DateTime, Guid, Blob, Error, Raw
    public PropertyValueKind Kind { get; }
    public static PropertyValue From(string value);  // overloads for int, long, uint, ulong, double, float, decimal,
                                                     // bool, DateTimeOffset, Guid, ReadOnlyMemory<byte>
    public bool TryGet(out string value);            // and typed overloads
}

public sealed class CustomXmlPart : ModelNode
{
    public Guid ItemId { get; set; }
    public IReadOnlyList<string> SchemaReferences { get; }
    public ReadOnlyMemory<byte> Data { get; }
    public string GetXml();
    public void SetXml(string xml);
    public void SetData(ReadOnlyMemory<byte> xml);
    public XmlQualifiedName RootElement { get; }
    public void Remove();
}
public sealed class CustomData { public TagCollection Tags { get; } public IReadOnlyList<CustomXmlPart> Parts { get; }
                                 public void AddPart(CustomXmlPart part); public bool RemovePart(CustomXmlPart part); }
public readonly record struct Tag(string Name, string Value);

public sealed record Hyperlink
{
    public HyperlinkActionType ActionType { get; }
    public string? Url { get; }                 public Slide? TargetSlide { get; }
    public CustomShow? TargetCustomShow { get; } public bool ReturnAfterCustomShow { get; }
    public string? Path { get; }                public int? SlideIndexInTarget { get; }
    public string? MacroName { get; }           public int? OleVerb { get; }
    public string? RawAction { get; }            // kept for Unknown actions
    public string? Tooltip { get; init; }
    public string? TargetFrame { get; init; }
    public bool History { get; init; } = true;
    public bool HighlightClick { get; init; }
    public bool EndSounds { get; init; }
    public HyperlinkSound? Sound { get; init; }
    public HyperlinkColorSource ColorSource { get; init; }   // Theme (default) or Text
    public static Hyperlink None { get; }      public static Hyperlink NextSlide { get; }
    public static Hyperlink PreviousSlide { get; }  public static Hyperlink FirstSlide { get; }
    public static Hyperlink LastSlide { get; } public static Hyperlink LastViewedSlide { get; }
    public static Hyperlink EndShow { get; }   public static Hyperlink StartStopMedia { get; }
    public static Hyperlink ToUrl(string url, bool allowUnsafeScheme = false);
    public static Hyperlink ToSlide(Slide slide);
    public static Hyperlink ToCustomShow(CustomShow show, bool returnAfter);
    public static Hyperlink OpenFile(string path);
    public static Hyperlink OpenPresentation(string path, int? slideIndex = null);
    public static Hyperlink RunMacro(string name);
    public static Hyperlink RunProgram(string path);
    public static Hyperlink InvokeOleVerb(int verb);
}

public sealed class ViewProperties { /* LastView, ShowComments, Normal, Slide, Notes, Outline, NotesText, Sorter, GridSpacing */ }
public sealed class SlideShowSettings { /* Mode, ShowScrollbar, KioskRestart, Loop, ShowNarration, ShowAnimation,
                                           UseTimings, PenColor, LaserColor, ShowMediaControls, Range */ }
public sealed class CustomShow : ModelNode { public uint Id { get; } public string Name { get; set; }
                                             public IReadOnlyList<Slide> Slides { get; } public void SetSlides(IReadOnlyList<Slide> slides); }

public sealed record LoadOptions
{
    public DocumentFormat? Format { get; init; }             // null = detect
    public string? Password { get; init; }
    public FontOptions Fonts { get; init; }                  // PowerSharp.Primitives.Fonts (chapter 12 §3.3): default regular, Asian and symbol fonts, sources; plain data, no Text assembly reference
    public DiagnosticsOptions Diagnostics { get; init; }     // chapter 05
    public BlobStoreOptions Blobs { get; init; }             // 01 §6.5
    public SourceAccess SourceAccess { get; init; }
    public IResourceResolver? Resources { get; init; }       // chapter 05
    public SpreadsheetOptions? Spreadsheet { get; init; }    // chapter 16
    public PptLoadOptions Ppt { get; init; }                 // chapter 22
    public OdpLoadOptions Odp { get; init; }                 // chapter 23
    public string? DefaultTextLanguage { get; init; }        // BCP 47
    public bool DropEmbeddedBinaries { get; init; }
    public RepairPolicy Repair { get; init; } = RepairPolicy.Repair;
    public bool EnableHistory { get; init; }                 // chapter 38
    public LoadScope Scope { get; init; } = LoadScope.Full;  // Full or PropertiesOnly (chapter 21)
    public bool DeferSlideParsing { get; init; }             // chapter 21
    public int MaxDegreeOfParallelism { get; init; } = 1;    // chapter 21
    public Guid? IdSeed { get; init; }                       // section 6.10
    public ResourceLimits Limits { get; init; }              // chapter 05
    public TimeProvider TimeProvider { get; init; } = TimeProvider.System;
    public void Validate();
}

public sealed class PresentationInfo
{
    public DocumentFormat Format { get; }
    public OoxmlConformance? Conformance { get; }            // PPTX family only
    public bool IsEncrypted { get; }
    public bool IsPasswordProtected { get; }
    public bool? IsWriteProtected { get; }
    public bool HasMacros { get; }
    public bool HasDigitalSignatures { get; }
    public int? SlideCount { get; }
    public SlideSize? SlideSize { get; }
    public PresentationContentSummary? Content { get; }      // counts of hidden slides, comments, notes, external links…
    public DocumentProperties ReadProperties();
    public bool CheckPassword(string password);
    public bool CheckWriteProtection(string password);
}
```

## 4. Functional requirements

### 4.1 Presentation root

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-DOM-001 | `Presentation` MUST be the single root owning slides, masters, layouts, the notes master, the handout master, sections, comment authors, document properties, custom XML parts, customer data, view properties, slide-show settings, custom shows and presentation settings as listed in section 3.4. | P0 | M1 | U, A |
| FR-DOM-002 | `SourceFormat` MUST report the format the presentation was loaded from, including the PPTX content-type variant and flat XML, and MUST be null for presentations made by `Create`. | P0 | M1 | U |
| FR-DOM-003 | `PresentationSettings` MUST expose the `p:presentation` attributes `serverZoom` (default 50%), `showSpecialPlsOnTitleSld` (true), `rtl` (false), `removePersonalInfoOnSave` (false), `compatMode` (false), `strictFirstAndLastChars` (true), `embedTrueTypeFonts` (false), `saveSubsetFonts` (false), `autoCompressPictures` (true) and `bookmarkIdSeed` (1) as nullable declared values with these defaults. | P0 | M1 | U, R |
| FR-DOM-004 | `FindById(uint)` MUST return the slide, layout or master with that file ID, or null, using an index maintained on every insert and delete. | P1 | M1 | U |
| FR-DOM-005 | Every page kind MUST derive from `SlideBase` and expose its name (`p:cSld@name`), shape tree, background, customer data, controls, hyperlink query, creation ID and effective theme. | P0 | M1 | A |
| FR-DOM-006 | `SlideBase.CreationId` MUST round-trip `p14:creationId`; new pages and clones MUST receive a fresh value from the deterministic allocator (section 6.10). | P1 | M1 | U, R |
| FR-DOM-007 | `SlideBase.GetTitle()` MUST return the plain text of the first placeholder of type `Title` or `CenteredTitle` in z-order, or null when there is none or it is empty. | P0 | M1 | U |
| FR-DOM-008 | Enhancement: `Presentation.ValidateModel()` MUST check invariants INV-DOM-1..8 and return findings with element refs and suggested fixes, so agents and tools can verify a deck before saving. | P1 | M1 | U |

### 4.2 Slides

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-DOM-020 | `Slide` MUST expose `Id`, `Index`, `Number`, `Hidden`, `Layout`, `Notes`, `Comments`, `Section`, `HeaderFooter`, `ShowMasterShapes` and `ShowMasterPlaceholderAnimations` as in section 3.4. | P0 | M1 | U |
| FR-DOM-021 | New slide IDs MUST be one greater than the largest slide ID ever used in the presentation, within 256..2147483647; when the maximum is reached the lowest never-used value MUST be taken, and exhaustion MUST throw `ResourceLimitExceededException`. | P0 | M1 | U |
| FR-DOM-022 | `Slides.Add(layout)` and `Insert(index, layout)` MUST create a slide bound to the layout with one empty placeholder per layout placeholder, except date, footer, slide-number and header placeholders, which MUST be added only when the effective header/footer flags require them (section 6.2). | P0 | M1 | U |
| FR-DOM-023 | Insert positions MUST be 0..Count; other values MUST throw `ArgumentOutOfRangeException`. | P0 | M1 | U |
| FR-DOM-024 | Removing a slide MUST delete its notes slide and comments, remove it from its section, every custom show and the outline collapse list, reset hyperlinks targeting it to `None` with `PS0703`, and leave the IDs of other slides unchanged. | P0 | M1 | U |
| FR-DOM-025 | `Slides.Move(slide, index)` and `Move(slides, index)` MUST reorder slides, keep the relative order of a moved group, update `Index` and `Number`, and re-derive section membership (section 6.5). | P0 | M1 | U |
| FR-DOM-026 | `Hidden` MUST be the inverse of `p:sld@show` (default shown); hidden slides MUST keep their number and position. | P0 | M1 | U, R |
| FR-DOM-027 | `Number` MUST equal `FirstSlideNumber + Index` for every slide including hidden ones. | P0 | M1 | U |
| FR-DOM-028 | `ApplyLayout(layout, options)` MUST rebind the slide to a layout of any master of the same presentation using section 6.3. | P0 | M1 | U |
| FR-DOM-029 | Applying a layout from another presentation MUST throw `InvalidOperationException` that names `Importer` as the way to copy it. | P0 | M1 | U |
| FR-DOM-030 | `Reset()` MUST remove declared transform, geometry and shape-property overrides from the slide's placeholders, keep their text, and add missing layout placeholders (section 6.3, step 5). | P1 | M1 | U |
| FR-DOM-031 | `ShowMasterShapes` MUST map `showMasterSp` and `ShowMasterPlaceholderAnimations` MUST map `showMasterPhAnim` (both default true) on slides, layouts and notes slides. | P0 | M1 | U, R |
| FR-DOM-032 | Slide names MUST round-trip `p:cSld@name` and need not be unique. | P1 | M1 | R |

### 4.3 Masters and layouts

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-DOM-040 | `SlideMaster` MUST expose `Id`, `Layouts`, `Theme`, `ColorMap`, `TitleStyle`, `BodyStyle`, `OtherStyle`, `Preserve`, `HeaderFooter`, `Guides` and `DependentSlides`. | P0 | M1 | A |
| FR-DOM-041 | `SlideLayout` MUST expose `Id`, `Master`, `LayoutType` (the 36 `ST_SlideLayoutType` values plus `Unknown` keeping the raw token), `MatchingName`, `Preserve`, `UserDrawn`, `ShowMasterShapes`, `HeaderFooter`, `Guides`, `ThemeOverride` and `DependentSlides`. | P0 | M1 | A |
| FR-DOM-042 | Master and layout IDs MUST be allocated from one shared space ≥ 2147483648 and MUST be unique across all masters and layouts. | P0 | M1 | U |
| FR-DOM-043 | `Layouts.Add(type, name)` and `Insert(index, type, name)` MUST create a layout whose placeholders follow the team-authored placeholder template for that layout type (section 6.12), each bound to the master by type. | P1 | M1 | U |
| FR-DOM-044 | Removing a layout that has dependent slides MUST throw `InvalidOperationException` unless `reassignTo` is given, in which case each dependent slide MUST be rebound with `ApplyLayout` first. | P0 | M1 | U |
| FR-DOM-045 | `Layouts.RemoveUnused()` MUST remove layouts with no dependent slides whose `Preserve` is false, keep at least one layout per master, and return the number removed. | P0 | M1 | U |
| FR-DOM-046 | `Masters.RemoveUnused(ignorePreserve)` MUST remove masters none of whose layouts has dependent slides, honour `Preserve` unless `ignorePreserve` is true, keep at least one master, and return the number removed. | P0 | M1 | U |
| FR-DOM-047 | Removing a master with dependent slides MUST throw `InvalidOperationException` unless `reassignTo` is given, in which case dependent slides MUST be rebound to the target master's layouts by layout type, then by name, then to its first layout. | P1 | M1 | U |
| FR-DOM-048 | `DependentSlides` MUST be maintained incrementally on every rebind so that reading it does not scan all slides. | P1 | M1 | U, B |
| FR-DOM-049 | `FindByType(type)` MUST return the first layout of that type and `FindByName(name)` the first layout whose name matches ordinally ignoring case, or null. | P0 | M1 | U |
| FR-DOM-050 | `Presentation.Layouts` MUST list all layouts in master order then layout order; `Add(master, type, name)` MUST delegate to that master's collection. | P0 | M1 | U |
| FR-DOM-051 | `SlideLayout.MoveToMaster(target)` MUST append the layout to the target master and rebind its placeholders to the target master by type (section 6.1). | P2 | M1 | U |
| FR-DOM-052 | `SlideLayout.AddPlaceholder(kind, bounds, prompt)` MUST create a placeholder whose type and orientation follow the kind mapping in section 6.12, with `idx` one greater than the largest idx on the layout and at least 10, and `hasCustomPrompt` set when a prompt is given. | P1 | M1 | U |
| FR-DOM-053 | `AddClone` and `InsertClone` of a layout or master from the same presentation MUST deep-copy it with new IDs and creation IDs; sources from another presentation MUST be copied through the importer. | P1 | M1 | U |
| FR-DOM-054 | `Masters.AddClone(source)` MUST copy the master with all its layouts and its theme. | P1 | M1 | U |
| FR-DOM-055 | `Preserve` MUST map `p:sldMaster@preserve` and `p:sldLayout@preserve`, and `UserDrawn` MUST map `p:sldLayout@userDrawn` (all default false). | P0 | M1 | R |

### 4.4 Notes slides, notes master and handout master

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-DOM-060 | `NotesSlide` MUST expose its slide, `ShowMasterShapes`, `ShowMasterPlaceholderAnimations`, `ThemeOverride`, `HeaderFooter`, the `TextBody` of its body placeholder (`NotesText`) and a plain-text `Text` accessor. | P0 | M1 | U |
| FR-DOM-061 | `Slide.EnsureNotes()` MUST return the existing notes slide or create one from the notes master with a slide-image placeholder, a body placeholder and the header, date, footer and slide-number placeholders that the notes master's `p:hf` flags require, creating the default notes master first when none exists. | P0 | M1 | U |
| FR-DOM-062 | Setting `NotesSlide.Text` MUST replace the notes body with one paragraph per line (LF, CR LF or CR separators), keeping the formatting of the first existing run. | P0 | M1 | U |
| FR-DOM-063 | `Slide.RemoveNotes()` MUST delete the notes slide and leave the slide and the notes master unchanged. | P0 | M1 | U |
| FR-DOM-064 | `NotesMaster` MUST expose `Theme`, `ColorMap`, `NotesStyle` (`p:notesStyle`), `HeaderFooter` and `Guides`; `HandoutMaster` MUST expose `Theme`, `ColorMap`, `HeaderFooter` and `Guides`. | P0 | M1 | A |
| FR-DOM-065 | `EnsureNotesMaster()` and `EnsureHandoutMaster()` MUST create the team-authored default (section 6.12) with its own theme when absent and return the existing one otherwise. | P0 | M1 | U |
| FR-DOM-066 | `RemoveNotesMaster()` MUST throw `InvalidOperationException` while any notes slide exists; `RemoveHandoutMaster()` MUST always succeed. | P0 | M1 | U |

### 4.5 Slide size, notes size and numbering

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-DOM-080 | `SlideSize` MUST hold width, height and preset; `Orientation` MUST be derived as portrait when height exceeds width. | P0 | M1 | U |
| FR-DOM-081 | `SetSlideSize` MUST reject widths or heights outside 914400..51206400 EMU (`ST_SlideSizeCoordinate`) with `ArgumentOutOfRangeException`. | P0 | M1 | U |
| FR-DOM-082 | `SlideSize.FromPreset(preset, orientation)` MUST return the dimensions of section 6.4, swapped for portrait. | P0 | M1 | U |
| FR-DOM-083 | `SetSlideSize(size, scaling)` MUST apply `DoNotScale`, `EnsureFit` or `Maximize` to every slide, layout and master as specified in section 6.4. | P0 | M1 | U, V |
| FR-DOM-084 | `NotesSize` MUST round-trip `p:notesSz` and accept positive values up to 51206400 EMU per side; it MUST NOT scale notes content when changed. | P1 | M1 | U, R |
| FR-DOM-085 | `FirstSlideNumber` MUST default to 1, keep any value read from a file, and accept 0..9999 through the setter. | P0 | M1 | U |

### 4.6 Placeholders and the placeholder chain

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-DOM-100 | Shapes (chapter 09) MUST expose `Placeholder?` with `Type` (16 `ST_PlaceholderType` values plus `Unknown` keeping the raw token), `Index` (null when `idx` is absent), `Orientation`, `Size` and `HasCustomPrompt`. | P0 | M1 | U |
| FR-DOM-101 | `EffectiveIndex` MUST be `Index ?? 0`, and an index of 4294967295 MUST mean that the placeholder has no layout counterpart ([MS-OI29500] 2.1.1127). | P0 | M1 | U |
| FR-DOM-102 | Slide placeholders MUST find their parent on the slide's layout with the matching algorithm of section 6.1 (index first, per [MS-OI29500] 2.1.1127). | P0 | M1 | U |
| FR-DOM-103 | Layout placeholders MUST find their parent on the master by placeholder type class (section 6.1). | P0 | M1 | U |
| FR-DOM-104 | Notes-slide placeholders MUST find their parent on the notes master by type ([MS-OI29500] 2.1.1127). | P0 | M1 | U |
| FR-DOM-105 | `GetPlaceholderParent()` and `GetPlaceholderChain()` MUST return the parent placeholder shape and the ordered chain, cached per presentation version (FR-ARC-031). | P0 | M1 | U |
| FR-DOM-106 | The effective-value resolver (FR-ARC-030) MUST walk the placeholder chain for every property group that chapters 09, 10 and 11 declare inheritable and MUST report the `Layout` or `Master` source level. | P0 | M1 | U |
| FR-DOM-107 | A placeholder without a parent MUST still take text defaults from the master text styles by type class (title class → `TitleStyle`, body class → `BodyStyle`, other → `OtherStyle`), and loading MUST report it as `PS0710` (info). | P0 | M1 | U |
| FR-DOM-108 | Text in layout and master placeholders MUST be exposed as prompt text (`Shape.PromptText`) for `DeckView` and `TemplateView` and MUST NOT be drawn on slides (RR-DOM-003). | P0 | M1 | U |
| FR-DOM-109 | Clearing `Shape.Placeholder` MUST first copy the shape's effective inheritable values into declared values so its appearance does not change; setting it MUST bind the shape into the chain. | P2 | M1 | U |
| FR-DOM-110 | Enhancement: `ExplainPlaceholderBinding()` MUST report which matching rule bound a placeholder (index, type fallback, none) and the candidates considered, for diagnostics, the CLI and agents. | P1 | M1 | U |
| FR-DOM-111 | The placeholder type extension of [MS-PPTX] 2.22 (for example `cameo`) MUST be preserved and reported as `PlaceholderType.Unknown` with the raw token, binding by index only. | P1 | M1 | R |

### 4.7 Headers and footers

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-DOM-120 | `HeaderFooterFlags` MUST map `p:hf` on masters, layouts, the notes master and the handout master; an absent element MUST read as null and a present element MUST default each of `sldNum`, `hdr`, `ftr` and `dt` to true. | P0 | M1 | U, R |
| FR-DOM-121 | On slides and notes slides, the visibility of the date, footer, slide-number and header items MUST be the presence of a placeholder of that type in the page's shape tree. | P0 | M1 | U |
| FR-DOM-122 | `SetFooterVisible(true)` MUST copy the footer placeholder from the layout (or the master when the layout has none) onto the slide with the same `idx` and no declared transform; `false` MUST delete it; date and slide number MUST behave the same. | P0 | M1 | U |
| FR-DOM-123 | `FooterText` and `HeaderText` MUST get and set the plain text of the corresponding placeholder; setting text on a page without that item MUST make it visible first. | P0 | M1 | U |
| FR-DOM-124 | `DateTimeItem` MUST support fixed text and automatic date fields (`a:fld` types `datetime` and `datetime1`..`datetime13`) with an optional language; field values are formatted by chapter 11. | P0 | M1 | U |
| FR-DOM-125 | A visible slide-number item MUST contain a `slidenum` field. | P0 | M1 | U |
| FR-DOM-126 | Header items (`hdr`) MUST be supported only on notes slides and the notes and handout masters; requesting them on slides MUST throw `InvalidOperationException`. | P0 | M1 | U |
| FR-DOM-127 | `ApplyHeaderFooterToDependents` on masters and layouts MUST set visibility and text on the page and on every dependent layout and slide. | P1 | M1 | U |
| FR-DOM-128 | `Presentation.HeaderFooter.Apply(settings)` MUST apply visibility and text to every page in its scope, skip slides whose layout type is `Title` when `ExcludeTitleSlides` is set, and update masters' and layouts' `p:hf` flags so that new slides follow (section 6.2). | P0 | M1 | U |
| FR-DOM-129 | Header and footer text MUST live in placeholder text, never in a separate model field, so PowerPoint shows the same content. | P0 | M1 | R |

### 4.8 Sections

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-DOM-140 | `Section` MUST expose `Id` (GUID), `Name`, `Slides`, `FirstSlide` and `RefNumber`. | P0 | M1 | U |
| FR-DOM-141 | Sections MUST keep INV-DOM-5 after every operation on slides or sections. | P0 | M1 | U |
| FR-DOM-142 | `Add(name, firstSlide)` MUST split the section containing `firstSlide` so that the new section starts at it; when no sections exist it MUST first create a section named "Default Section" for the slides before `firstSlide`, if any. | P0 | M1 | U |
| FR-DOM-143 | `AddEmpty(name, index)` and `Append(name)` MUST create an empty section at a section index or at the end. | P0 | M1 | U |
| FR-DOM-144 | `Remove(section, KeepSlides)` MUST move its slides into the previous section, or into the next one when it is first; removing the last remaining section MUST leave the presentation without sections. | P0 | M1 | U |
| FR-DOM-145 | `Remove(section, DeleteSlides)` MUST delete the section and its slides with the slide-removal cascade (FR-DOM-024). | P0 | M1 | U |
| FR-DOM-146 | `Move(section, index)` MUST move the section with all its slides as one block. | P0 | M1 | U |
| FR-DOM-147 | `MoveSlides(slides, target, indexInSection)` MUST move slides into the target section at its start, its end (default) or the given index. | P0 | M1 | U |
| FR-DOM-148 | A slide inserted at position p MUST join the section of the slide at p − 1, or the first section when p is 0. | P0 | M1 | U |
| FR-DOM-149 | `Clear()` MUST remove all sections and keep every slide. | P0 | M1 | U |
| FR-DOM-150 | New section IDs MUST be deterministic GUIDs (section 6.10); names MAY be empty or duplicated. | P0 | M1 | U |

### 4.9 Comments

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-DOM-160 | `CommentAuthor` MUST expose `Name`, `Initials`, `LegacyId`, `ModernId`, `UserId`, `ProviderId`, `ColorIndex` and its comments. | P0 | M1 | U |
| FR-DOM-161 | `CommentAuthors.Add(name, initials)` MUST create an author with a legacy ID (largest + 1, starting at 0), a deterministic modern GUID, `ProviderId` "None" and `UserId` equal to the name; `FindByName` and `FindByNameAndInitials` MUST compare ordinally. | P0 | M1 | U |
| FR-DOM-162 | Removing an author MUST remove all of their comments and replies. | P0 | M1 | U |
| FR-DOM-163 | `Comment` MUST expose `Slide`, `Author`, `Text`, `Created`, `Position`, `Storage`, `Status`, `Anchor`, `Parent`, `Replies` and `RefNumber`. | P0 | M1 | U |
| FR-DOM-164 | `Slide.Comments.Add(author, text, options)` MUST create a top-level comment in `options.Storage`, else in the presentation's `CommentStorage` (`Modern` for new presentations and for `AsLoaded` decks that have no comments), with `Created` from the `TimeProvider` when not given. | P0 | M1 | U |
| FR-DOM-165 | `AddReply(author, text)` MUST add a reply to a top-level comment: modern replies are stored in the parent's reply list, legacy replies as comments carrying `p15:threadingInfo` that points at the parent. Replies to replies MUST attach to the top-level comment. | P0 | M1 | U |
| FR-DOM-166 | `Status` MUST support `Active` (default), `Resolved` and `Closed` on modern comments; setting it on a legacy comment MUST throw `InvalidOperationException`. | P0 | M1 | U |
| FR-DOM-167 | Modern anchors MUST be `SlideAnchor`, `ShapeAnchor` (shape ID plus `a16:creationId` when present), `TextRangeAnchor` (shape plus UTF-16 start and length) or `UnknownAnchor` (raw XML kept); anchors set through the API MUST reference elements on the comment's slide. | P0 | M1 | U |
| FR-DOM-168 | Deleting a shape that comments are anchored to MUST retarget those comments to `SlideAnchor` and report `PS0709`. | P0 | M1 | U |
| FR-DOM-169 | Legacy comment indexes MUST be allocated per author as `lastIdx + 1`, and `lastIdx` MUST be kept at the largest index used. | P0 | M1 | U |
| FR-DOM-170 | When `CommentStorage` is `Legacy` or `Modern`, saving MUST convert comments of the other storage as specified in section 6.8; `AsLoaded` MUST keep each comment's storage. | P1 | M1 | R |
| FR-DOM-171 | A modern comment's rich `p188:txBody` MUST be kept while `Text` is unchanged; setting `Text` MUST replace the body with plain paragraphs. | P1 | M1 | R |
| FR-DOM-172 | The modern attributes `startDate`, `dueDate`, `assignedTo`, `complete` and `title` MUST round-trip and be exposed as nullable properties. | P2 | M1 | R |
| FR-DOM-173 | `Slide.Comments` MUST list top-level comments in file order; `EnumerateComments()` MUST yield every comment depth-first (comment, then its replies) in slide order. | P0 | M1 | U |
| FR-DOM-174 | Comment and section ref numbers MUST be allocated in document order at load, then incrementally, and MUST never be reused within the presentation's lifetime. | P0 | M1 | U |
| FR-DOM-175 | Legacy comment positions MUST be read and written in eighth points relative to the slide's top-left corner ([MS-OI29500] 2.1.1136, 2.1.1137). | P0 | M1 | R |

### 4.10 Document properties

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-DOM-180 | `CoreProperties` MUST expose title, subject, creator, keywords, description, category, content status, content type, identifier, language, version, last-modified-by, revision, created, modified and last-printed, with null meaning absent. | P0 | M1 | U, R |
| FR-DOM-181 | `ExtendedProperties` MUST expose application, app version, company, manager, template, presentation format, hyperlink base, total editing time, doc security, scale crop, links up to date, shared doc, hyperlinks changed, digital-signature presence, heading pairs, titles of parts, and the statistics slides, hidden slides, notes, paragraphs, words, characters, characters with spaces, lines, multimedia clips and pages. | P0 | M1 | U, R |
| FR-DOM-182 | Statistics, heading pairs and titles of parts MUST be read-only in the API and recomputed on save according to `SaveOptions.Statistics` (`Preserve`, `UpdateIfModified` default, `Always`) with section 6.9. | P1 | M1 | U |
| FR-DOM-183 | `CustomPropertyCollection` MUST keep properties in file order, compare names ordinally ignoring case, reject empty names and names over 255 UTF-16 code units with `ArgumentException`, and offer `Set`, `TryGet`, `Remove`, `Contains`, an indexer and `Clear`. | P0 | M1 | U |
| FR-DOM-184 | `PropertyValue` MUST represent string, Int32, Int64, UInt32, UInt64, Double, Single, Decimal, Currency, Boolean, DateTime, Guid, Blob, Error and Raw kinds; typed `TryGet` overloads MUST return false for other kinds. | P0 | M1 | U |
| FR-DOM-185 | Variant types without a dedicated kind (vectors, arrays, clipboard data, streams) MUST be kept as `Raw` with their XML and written back unchanged, reported once per file as `PS0713` (info). | P0 | M1 | R |
| FR-DOM-186 | New custom values MUST be written as `vt:lpwstr` (string), `vt:i4` (Int32), `vt:i8` (Int64), `vt:ui4`, `vt:ui8`, `vt:r8` (Double), `vt:r4`, `vt:decimal`, `vt:cy`, `vt:bool`, `vt:filetime` in UTC (DateTime), `vt:clsid`, `vt:blob` and `vt:error`. | P0 | M1 | R |
| FR-DOM-187 | `ClearBuiltIn()` MUST reset every core and extended property except statistics to absent; `Clone()` MUST deep-copy all three sets. | P1 | M1 | U |
| FR-DOM-188 | `Create` MUST set `Created` from the `TimeProvider`; saving MUST change `Modified` and `LastModifiedBy` only with `SaveOptions.UpdateModifiedTime` (IR-ARC-009) and `Revision` only with `SaveOptions.IncrementRevision`. | P0 | M1 | U |
| FR-DOM-189 | When `removePersonalInfoOnSave` is true, saving MUST clear creator, last-modified-by and comment-author user and provider IDs; broader sanitization belongs to chapter 40. | P2 | M1 | U |
| FR-DOM-190 | Duplicate custom property names read from a file MUST keep the first and preserve later duplicates as raw entries with `PS0714`. | P1 | M1 | R |

### 4.11 Custom XML parts, tags and customer data

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-DOM-200 | `CustomXmlPart` MUST expose `ItemId` (`ds:itemID`), `SchemaReferences`, `Data`, `GetXml()`, `SetXml`, `SetData`, `RootElement` and `Remove()`. | P0 | M1 | U |
| FR-DOM-201 | Adding or replacing custom XML MUST check well-formedness with the secure reader settings of chapter 06 and throw `ArgumentException` otherwise; the bytes MUST be stored unchanged, including encoding and declaration. | P0 | M1 | U |
| FR-DOM-202 | Item IDs MUST be unique; new parts MUST get deterministic GUIDs; a duplicate ID read from a file MUST be replaced for the later part with `PS0715`. | P0 | M1 | U |
| FR-DOM-203 | `CustomData` MUST exist on the presentation, on every page kind and on shapes (exposed by chapter 09) and MUST hold the ordered referenced custom XML parts (`p:custData`) and the tag collection (`p:tags`). | P0 | M1 | U |
| FR-DOM-204 | `Presentation.CustomXmlParts` MUST list every custom XML part in the package, and removing a part MUST remove all references to it from customer data lists. | P0 | M1 | U |
| FR-DOM-205 | `TagCollection` MUST keep order, compare names ordinally ignoring case, preserve the spelling as written, reject empty names, and support the indexer, `Add`, `Remove`, `RemoveAt`, `Contains`, `IndexOf` and `Clear`. | P0 | M1 | U |
| FR-DOM-206 | A custom XML part referenced by several owners MUST stay one part; removing one reference MUST NOT delete the part while other references exist. | P1 | M1 | U |
| FR-DOM-207 | Custom XML item bytes MUST be kept in the blob store and read only when `Data`, `GetXml()` or `RootElement` is used (FR-ARC-040). | P1 | M1 | B |

### 4.12 Hyperlinks and actions

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-DOM-220 | `Hyperlink` MUST be an immutable sealed record holding the action (section 6.11), tooltip, target frame, `History` (default true), `HighlightClick` (default false), `EndSounds` (default false), an optional sound and `ColorSource`. | P0 | M1 | U |
| FR-DOM-221 | Static members MUST create every action: `None`, `NextSlide`, `PreviousSlide`, `FirstSlide`, `LastSlide`, `LastViewedSlide`, `EndShow`, `StartStopMedia`, `ToUrl`, `ToSlide`, `ToCustomShow`, `OpenFile`, `OpenPresentation`, `RunMacro`, `RunProgram` and `InvokeOleVerb`. | P0 | M1 | U |
| FR-DOM-222 | `ActionType` MUST report `NoAction`, `Url`, `FirstSlide`, `PreviousSlide`, `NextSlide`, `LastSlide`, `EndShow`, `LastViewedSlide`, `Slide`, `CustomShow`, `OpenFile`, `OpenPresentation`, `StartStopMedia`, `Macro`, `Program`, `OleVerb` or `Unknown`; `Unknown` MUST keep the raw action and target. | P0 | M1 | U |
| FR-DOM-223 | URL hyperlinks MUST keep the original string exactly, accept absolute and relative RFC 3986 references and `mailto:` (RFC 6068), and keep strings that are not valid URIs with `IsValidUri` false (`invalidUrl`). | P0 | M1 | U, R |
| FR-DOM-224 | Shapes (chapter 09) and text runs (chapter 11) MUST carry `HyperlinkClick` and `HyperlinkHover` of this type; `SlideBase.Hyperlinks` and `Presentation.Hyperlinks` MUST enumerate uses (container ref, trigger, value) and `RemoveAll(trigger)` MUST clear them. | P0 | M1 | U |
| FR-DOM-225 | Slide and custom-show targets MUST reference nodes of the same presentation, and deleting a target MUST reset the hyperlink to `None` (FR-DOM-024, FR-DOM-263). | P0 | M1 | U |
| FR-DOM-226 | Hyperlink sounds MUST reference an embedded WAV blob with its name; the built-in flag MUST round-trip. | P1 | M1 | R |
| FR-DOM-227 | `ColorSource` MUST map `ahyp:hlinkClr@val` (`hlink` = theme hyperlink color, `tx` = text color) and default to the theme hyperlink color when absent. | P1 | M1 | R |
| FR-DOM-228 | `ToUrl` MUST reject the schemes `javascript`, `vbscript` and `data` with `ArgumentException` unless `allowUnsafeScheme` is true; such links read from files MUST be preserved and reported by lint rule PSL0710. | P1 | M1 | U |
| FR-DOM-229 | Enhancement: `Hyperlink.Classify()` MUST return a risk class (`Internal`, `ExternalWeb`, `ExternalFile`, `Program`, `Macro`, `UnsafeScheme`) so callers and chapter 40 security scanning can filter actions without parsing URIs themselves. | P1 | M1 | U |

### 4.13 View properties and guides

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-DOM-240 | `ViewProperties` MUST expose the last view (`ViewType`: the 8 `ST_ViewType` values plus `NotDefined`), show comments (default true), the normal, slide, notes, outline, notes-text and sorter view properties and the grid spacing. | P1 | M1 | U, R |
| FR-DOM-241 | `NormalViewProperties` MUST expose show outline icons (default true), snap vertical splitter (false), vertical and horizontal bar states (`SplitterBarState` minimized, restored, maximized; default restored), prefer single view (false), and the restored left and top regions (size as `Ratio`, auto adjust default true). | P1 | M1 | R |
| FR-DOM-242 | `CommonSlideViewProperties` MUST expose snap to grid (default true), snap to objects (false), show guides (false), scale (x and y as `Rational`), variable scale (false), origin and guides. | P1 | M1 | R |
| FR-DOM-243 | Outline view properties MUST keep the per-slide collapse list; deleting a slide MUST remove its entry. | P2 | M1 | R |
| FR-DOM-244 | Sorter view properties MUST expose show formatting (default true); notes-text view properties MUST keep scale and origin. | P2 | M1 | R |
| FR-DOM-245 | `DrawingGuide` MUST expose orientation, position, optional sRGB color, optional ID, name and user-drawn flag; guide collections MUST exist on masters, layouts and the notes and handout masters and at presentation level for the slide and notes views. | P1 | M1 | U, R |
| FR-DOM-246 | Guides added through the API MUST lie within 0..slide width (vertical) or 0..slide height (horizontal); values read from files MUST be kept. | P1 | M1 | U |

### 4.14 Slide show, custom shows, photo album, kinsoku and print settings

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-DOM-260 | `SlideShowSettings` MUST expose the mode (`Presenter`, `Browsed` with show scrollbar default true, `Kiosk` with restart interval default 5 minutes), loop (false), show narration (false), show animation (true), use timings (true), pen color, laser color, show media controls and the range. | P0 | M1 | U, R |
| FR-DOM-261 | The range MUST be all slides, an inclusive slide-number range with 1 ≤ start ≤ end, or a custom show of the same presentation. | P0 | M1 | U |
| FR-DOM-262 | `CustomShow` MUST expose `Id`, `Name` and an ordered slide list that may repeat slides; `CustomShows.Add`, `Remove` and `SetSlides` MUST keep IDs unique and names unique ordinally ignoring case. | P1 | M1 | U |
| FR-DOM-263 | Removing a custom show MUST reset a show range that uses it to all slides and hyperlinks that start it to `None`, with `PS0706`. | P1 | M1 | U |
| FR-DOM-264 | `PhotoAlbumSettings` MUST expose black-and-white, show captions, layout (`ST_PhotoAlbumLayout`) and frame shape (`ST_PhotoAlbumFrameShape`). | P2 | M1 | R |
| FR-DOM-265 | `KinsokuSettings` MUST expose the language and the characters invalid at line start and line end; their effect on line breaking is chapter 12's. | P2 | M1 | R |
| FR-DOM-266 | `PrintSettings` MUST expose what to print (`ST_PrintWhat`), color mode (`ST_PrintColorMode`), print hidden slides, scale to fit paper and frame slides; HTML and web publishing settings and the recently used colors MUST be preserved. | P2 | M1 | R |
| FR-DOM-267 | Recorded show data (laser traces, show events and narration markers, [MS-PPTX] 2.2.6 and 2.2.14) MUST be preserved with their slides and media; slide timings are chapter 20's. | P1 | M1 | R |

### 4.15 Cloning and import

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-DOM-280 | `AddClone` and `InsertClone` of a slide from the same presentation MUST deep-copy it with a new slide ID and creation ID, the same layout, its notes slide, its comments when `IncludeComments` is true (default), customer data, tags, timing and transition, keeping shape IDs. | P0 | M1 | U |
| FR-DOM-281 | Slides from another presentation MUST be copied by `Importer` (section 6.7) with `CloneOptions.Layout` set to `MatchDestination` (default), `KeepSourceFormatting` or `UseLayout(layout)`. | P0 | M1 | U |
| FR-DOM-282 | The importer MUST reuse destination masters, layouts and themes whose canonical content hash equals the source's instead of copying them. | P1 | M1 | U |
| FR-DOM-283 | The importer MUST copy dependencies: images and media deduplicated by `BlobId`, OLE data and embedded workbooks, chart and SmartArt parts through their chapters' clone hooks, embedded fonts, custom XML parts, tags, theme overrides and preserved content with relationship references remapped (FR-ARC-020). | P0 | M1 | U |
| FR-DOM-284 | Hyperlinks to slides imported in the same batch MUST be remapped; hyperlinks to other source slides MUST become `None` with `PS0717`. | P0 | M1 | U |
| FR-DOM-285 | Comment authors MUST be matched by modern ID, then by (name, initials), and created when not found. | P0 | M1 | U |
| FR-DOM-286 | Macro actions and controls that depend on VBA MUST be copied as data and reported with `PS0718`, because VBA projects are not merged. | P1 | M1 | U |
| FR-DOM-287 | `Importer.ImportSlides(source, slides, index, options)` MUST import a batch that shares copied masters and layouts and MUST return an `ImportResult` listing created slides, reused and copied masters and layouts, and warnings. | P1 | M1 | U |
| FR-DOM-288 | Cloned and imported slides MUST join `CloneOptions.TargetSection` when given, otherwise follow FR-DOM-148. | P0 | M1 | U |
| FR-DOM-289 | Import MUST be atomic: a failure MUST leave the destination unchanged. | P0 | M1 | U |

### 4.16 Load options, inspection and property-only updates

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-DOM-300 | `LoadOptions` MUST be an immutable record with the members in section 3.4 and a `Validate()` that throws `ArgumentException` naming the invalid member. Every member type MUST be declared in `PowerSharp`, `PowerSharp.Primitives` or `PowerSharp.Packaging` (`LoadOptions.Fonts` is the `FontOptions` of `PowerSharp.Primitives.Fonts`, chapter 12 IR-LYT-005), never in a higher-layer assembly. | P0 | M1 | U |
| FR-DOM-301 | When `Format` is set and the detected format differs, loading MUST use the detected format and warn `PS0719`. | P1 | M1 | U |
| FR-DOM-302 | `DropEmbeddedBinaries` MUST discard OLE embedded data, ActiveX persistence data and the VBA project during load, keep OLE preview images, and report the counts with `PS0716`. | P1 | M1 | U |
| FR-DOM-303 | `DefaultTextLanguage` MUST be the effective language of text that declares none (chapter 11). | P1 | M1 | U |
| FR-DOM-304 | `Repair = RepairPolicy.Strict` MUST turn every repair diagnostic of this chapter and chapter 21 into `CorruptDocumentException`; the default MUST repair and warn. | P0 | M1 | U |
| FR-DOM-305 | `Inspect` MUST return format, conformance, encryption, open-password and write-protection flags, macro and signature presence, slide count and slide size without parsing slide parts. | P0 | M1 | U, B |
| FR-DOM-306 | `PresentationInfo.ReadProperties()` MUST return the document properties; `CheckPassword` and `CheckWriteProtection` MUST delegate to chapter 32. | P0 | M1 | U |
| FR-DOM-307 | `UpdateProperties(input, output, edit, options)` MUST write a copy of the input in which only the property parts (and their content-type and relationship entries when a part is added) differ; per-format implementations are in chapters 21, 22 and 23. | P1 | M1 | R |
| FR-DOM-308 | Inspecting the properties of, or updating, an encrypted file MUST require the password and throw `EncryptedDocumentException` otherwise; the encryption flags MUST be available without it. | P0 | M5 | U |
| FR-DOM-309 | Enhancement: `PresentationInfo.Content` SHOULD report counts of slides, hidden slides, notes pages, comments, custom XML parts, external relationships and embedded objects from the package structure, so callers can decide on sanitization (chapter 40) before a full load. | P1 | M1 | U |

### 4.17 Default content

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-DOM-320 | `Create()` MUST produce a presentation with no slides, one master named "PowerSharp" with the default theme of chapter 08, the 11 layouts of section 6.12, slide size 12192000 × 6858000 EMU (`Widescreen`), notes size 6858000 × 9144000 EMU and team-authored default text styles. | P0 | M1 | U |
| FR-DOM-321 | All default content (masters, layouts, notes master, handout master, placeholder prompts and themes) MUST be authored by the PowerSharp team from scratch and stored as embedded PresentationML resources that are loaded through the PPTX reader. | P0 | M1 | M |
| FR-DOM-322 | `CreateOptions.Template` MUST accept a PPTX, POTX or flat-XML stream whose masters, layouts, theme and settings become the new presentation's; its slides MUST be dropped unless `KeepSlides` is set. | P1 | M1 | U |
| FR-DOM-323 | Default prompt texts MUST be English and replaceable through `CreateOptions.PromptTexts`. | P2 | M1 | U |

### 4.18 API shape

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| IR-DOM-001 | Page kinds MUST be the sealed classes `Slide`, `SlideLayout`, `SlideMaster`, `NotesSlide`, `NotesMaster` and `HandoutMaster` deriving from abstract `SlideBase`, with no interface per class (ADR-0001). | P0 | M1 | A |
| IR-DOM-002 | Collections MUST implement `IReadOnlyList<T>` with the mutation methods named in section 3.4 and MUST never be null (API2, API4). | P0 | M1 | A |
| IR-DOM-003 | `SlideSize`, `Placeholder`, `Tag`, `HeadingPair`, `PropertyValue`, `RestoredRegion` and `ViewScale` MUST be readonly record structs; `Hyperlink`, `HeaderFooterFlags`, `HeaderFooterSettings`, `CloneOptions`, `LoadOptions` and `CreateOptions` MUST be sealed records (API3, API8). | P0 | M1 | A |
| IR-DOM-004 | Lengths, positions and sizes MUST use `Length`, `Point`, `Size` and `Rect` from chapter 04, ratios MUST use `Ratio`, and timestamps MUST use `DateTimeOffset` (API5). | P0 | M1 | A |
| IR-DOM-005 | There MUST be no factory or manager objects: header/footer, notes, theme and hyperlink members live on the owning page or value (section 11 maps the inventoried managers). | P0 | M1 | A |
| IR-DOM-006 | Typed methods that mirror an operation in section 12 MUST call the shared operations engine (FR-ARC-090). | P0 | M1 | U |

## 5. Serialization mapping

PPTX part names, content types, relationship types, element order and writing rules are in [21](21-pptx-io.md). The rows below map model members to PresentationML. Unless a row says otherwise, readers MUST map an absent attribute to a null declared value, and writers MUST emit declared values and omit nulls. PPT and ODP mappings of the same members are in [22](22-ppt-binary-io.md) and [23](23-odp-io.md).

### 5.1 Presentation part

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-DOM-001 | `PresentationSettings` MUST map to the `p:presentation` attributes `serverZoom`, `showSpecialPlsOnTitleSld`, `rtl`, `removePersonalInfoOnSave`, `compatMode`, `strictFirstAndLastChars`, `embedTrueTypeFonts`, `saveSubsetFonts`, `autoCompressPictures` and `bookmarkIdSeed`; `FirstSlideNumber` MUST map to `firstSlideNum` (default 1). | P0 | M1 | R |
| SR-DOM-002 | `Slides` MUST map to `p:sldIdLst/p:sldId` in slide order, with `Slide.Id` ↔ `@id` and the slide part ↔ `@r:id`. | P0 | M1 | R |
| SR-DOM-003 | `Masters` MUST map to `p:sldMasterIdLst/p:sldMasterId@id@r:id`, and each master's `Layouts` to `p:sldMaster/p:sldLayoutIdLst/p:sldLayoutId@id@r:id` in layout order. | P0 | M1 | R |
| SR-DOM-004 | `NotesMaster` MUST map to `p:notesMasterIdLst/p:notesMasterId@r:id` and `HandoutMaster` to `p:handoutMasterIdLst/p:handoutMasterId@r:id`, each with at most one entry. | P0 | M1 | R |
| SR-DOM-005 | `SlideSize` MUST map to `p:sldSz@cx@cy@type`; presets MUST map to the `ST_SlideSizeType` tokens of section 6.4 (`Widescreen` and `Custom` write no `type`), and a missing `type` MUST read as `Custom` unless the size equals the `Widescreen` dimensions. | P0 | M1 | R |
| SR-DOM-006 | `NotesSize` MUST map to `p:notesSz@cx@cy`. | P0 | M1 | R |
| SR-DOM-007 | `CustomShows` MUST map to `p:custShowLst/p:custShow@name@id/p:sldLst/p:sld@r:id`, each `p:sld` naming a presentation-to-slide relationship. | P1 | M1 | R |
| SR-DOM-008 | `PhotoAlbum` MUST map to `p:photoAlbum@bw@showCaptions@layout@frame` (defaults false, false, `fitToSlide`, `frameStyle1`). | P2 | M1 | R |
| SR-DOM-009 | `Kinsoku` MUST map to `p:kinsoku@lang@invalStChars@invalEndChars`. | P2 | M1 | R |
| SR-DOM-010 | `CustomData` on the presentation, on `p:cSld` and on shapes' `p:nvPr` MUST map to `p:custDataLst` with `p:custData@r:id` (custom XML relationship) entries followed by at most one `p:tags@r:id` (tags part). | P0 | M1 | R |
| SR-DOM-011 | `DefaultTextStyle` MUST map to `p:defaultTextStyle` through the list-style mapping of chapter 11. | P0 | M1 | R |
| SR-DOM-012 | `Sections` MUST map to `p:presentation/p:extLst/p:ext[@uri="{521415D9-36F7-43E2-AB2F-B90AF26B5E84}"]/p14:sectionLst/p14:section@name@id` with `p14:sldIdLst/p14:sldId@id` listing slide IDs ([MS-PPTX] 2.2.5); section GUIDs MUST be written in braces, upper case. | P0 | M1 | R |
| SR-DOM-013 | Presentation-level slide-view and notes-view guides MUST map to `p15:sldGuideLst` (`{EFAFB233-063F-42B5-8137-9DF3F51BA10A}`) and `p15:notesGuideLst` (`{2D200454-40CA-4A62-9FC3-DE9A4176ACB9}`) in the presentation extension list ([MS-PPTX] 2.2.11). | P1 | M1 | R |

### 5.2 Page parts

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-DOM-020 | `Slide` MUST map to `p:sld@show@showMasterSp@showMasterPhAnim` (all default true) with `Hidden` ↔ `show="0"`. | P0 | M1 | R |
| SR-DOM-021 | `SlideLayout` MUST map to `p:sldLayout@type@matchingName@preserve@userDrawn@showMasterSp@showMasterPhAnim` (defaults `cust`, empty, false, false, true, true); the 36 `ST_SlideLayoutType` tokens MUST map one to one to `SlideLayoutType`. | P0 | M1 | R |
| SR-DOM-022 | `SlideMaster` MUST map to `p:sldMaster@preserve` with `TitleStyle`, `BodyStyle` and `OtherStyle` ↔ `p:txStyles/p:titleStyle`, `p:bodyStyle`, `p:otherStyle` (chapter 11). | P0 | M1 | R |
| SR-DOM-023 | `NotesSlide` MUST map to `p:notes@showMasterSp@showMasterPhAnim`, `NotesMaster` to `p:notesMaster` with `NotesStyle` ↔ `p:notesStyle`, and `HandoutMaster` to `p:handoutMaster`. | P0 | M1 | R |
| SR-DOM-024 | `SlideBase.Name` MUST map to `p:cSld@name` (default empty). | P0 | M1 | R |
| SR-DOM-025 | `CreationId` MUST map to `p:cSld/p:extLst/p:ext[@uri="{BB962C8B-B14F-4D97-AF65-F5344CB8AC3E}"]/p14:creationId@val` ([MS-PPTX] 2.2.9). | P1 | M1 | R |
| SR-DOM-026 | `HeaderFooterFlags` MUST map to `p:hf@sldNum@hdr@ftr@dt` (defaults true) on `p:sldMaster`, `p:sldLayout`, `p:notesMaster` and `p:handoutMaster`; a null value MUST omit the element. | P0 | M1 | R |
| SR-DOM-027 | Page guides MUST map to `p15:sldGuideLst` in the extension list of `p:sldMaster` (`{27BBF7A9-308A-43DC-89C8-2F10F3537804}`), `p:sldLayout` (`{DCECCB84-F9BA-43D5-87BE-67443E8EF086}`), `p:notesMaster` (`{620B2872-D7B9-4A21-9093-7833F8D536E1}`) and `p:handoutMaster` (`{56416CCD-93CA-4268-BC5B-53C4BB910035}`). | P1 | M1 | R |
| SR-DOM-028 | `DrawingGuide` MUST map to `p15:guide@id@name@orient@pos@userDrawn` with its child `p15:clr`, which the schema requires and without which PowerPoint 16.0 rejects the file: a guide without a color MUST be written with the one that PowerPoint gives to a new guide (measured: A4A3A4 in the slide and notes view, F26B43 on slide, notes and handout masters, FBAE40 on layouts); `pos` MUST be converted from master units ([MS-PPTX] 2.4.3.3) with the rounding of section 3.3. | P1 | M1 | R |
| SR-DOM-029 | Designer metadata (`designElem`, `designPr`, `designTagLst`, [MS-PPTX] 2.2.17–2.2.20) and placeholder classification (2.2.18) MUST be preserved at their anchors. | P1 | M1 | R |

### 5.3 Placeholders

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-DOM-030 | `Placeholder` MUST map to `p:nvPr/p:ph@type@orient@sz@idx@hasCustomPrompt` (defaults `obj`, `horz`, `full`, 0, false), with `Index` null when `idx` is absent. | P0 | M1 | R |
| SR-DOM-031 | `PlaceholderType` MUST map the tokens `title`, `body`, `ctrTitle`, `subTitle`, `dt`, `sldNum`, `ftr`, `hdr`, `obj`, `chart`, `tbl`, `clipArt`, `dgm`, `media`, `sldImg` and `pic` one to one; other tokens MUST read as `Unknown` and be written back unchanged. | P0 | M1 | R |
| SR-DOM-032 | `PlaceholderSize` MUST map `full`, `half`, `quarter` and `PlaceholderOrientation` MUST map `horz`, `vert`. | P0 | M1 | R |
| SR-DOM-033 | The placeholder type extension of [MS-PPTX] 2.22 MUST be preserved inside `p:ph` and its type token exposed through `Placeholder` as described in FR-DOM-111. | P1 | M1 | R |

### 5.4 Legacy comments

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-DOM-040 | Comment authors MUST map to the comment authors part `p:cmAuthorLst/p:cmAuthor@id@name@initials@lastIdx@clrIdx`. | P0 | M1 | R |
| SR-DOM-041 | `UserId` and `ProviderId` of legacy authors MUST map to `p:cmAuthor/p:extLst/p:ext[@uri="{19B8F6BF-5375-455C-9EA6-DF929625EA0E}"]/p15:presenceInfo@userId@providerId`. | P1 | M1 | R |
| SR-DOM-042 | Legacy comments MUST map to the slide's comments part `p:cmLst/p:cm@authorId@dt@idx` with `p:pos@x@y` (eighth points) and `p:text`. | P0 | M1 | R |
| SR-DOM-043 | Legacy replies MUST map to `p:cm/p:extLst/p:ext[@uri="{C676402C-5697-4E1C-873F-D02D1690AC5C}"]/p15:threadingInfo@timeZoneBias` with `p15:parentCm@authorId@idx`. | P1 | M1 | R |
| SR-DOM-044 | `dt` values MUST be parsed as `xsd:dateTime`; a value without an offset MUST take the offset from `timeZoneBias` (minutes, offset = −bias) when present and otherwise be kept as unspecified local time (section 3.3). | P1 | M1 | U, R |

### 5.5 Modern comments

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-DOM-050 | Modern authors MUST map to the authors part `p188:authorLst/p188:author@id@name@initials@userId@providerId` ([MS-PPTX] 2.1.6, 5.14). | P0 | M1 | R |
| SR-DOM-051 | Modern comments MUST map to the slide's comment part `p188:cmLst/p188:cm@id@authorId@created@status@startDate@dueDate@assignedTo@complete@title` with children in order: anchor, `p188:pos`, `p188:replyLst`, `p188:txBody`, `p188:extLst` ([MS-PPTX] 2.1.5, 5.14). | P0 | M1 | R |
| SR-DOM-052 | Replies MUST map to `p188:replyLst/p188:reply@id@authorId@status@created` with `p188:txBody` and `p188:extLst`. | P0 | M1 | R |
| SR-DOM-053 | `CommentStatus` MUST map `active` (default), `resolved` and `closed`. | P0 | M1 | R |
| SR-DOM-054 | `SlideAnchor` MUST map to `pc:sldMkLst` (`pc:docMk`, `pc:sldMk@cId@sldId`); `ShapeAnchor` to `ac:deMkLst` ending in `ac:spMk@id@creationId` or another drawing moniker; `TextRangeAnchor` to `ac:txMkLst` with `ac:txMk@cp@len` and optional `ac:context@len@hash`; `UnknownAnchor` to `p188:unknownAnchor` kept raw. | P0 | M1 | R |
| SR-DOM-055 | A slide with modern comments MUST link its comment part through `p:sld/p:extLst/p:ext[@uri="{6950BFC3-D8DA-4A85-94F7-54DA5524770B}"]/p188:commentRel@r:id` ([MS-PPTX] 2.2.10). | P0 | M1 | R |
| SR-DOM-056 | `p188:pos@x@y` MUST be kept in the units of the file (EMU per `a:CT_Point2D`) and interpreted relative to the first anchored object; the unit is confirmed by TR-DOM-012. | P1 | M1 | R |
| SR-DOM-057 | Modern comment and author GUIDs MUST be written in braces, upper case; `created` MUST be written in UTC with a `Z` suffix and millisecond precision. `created` is required: without a date it is that of the comment that a reply answers, else the modified, else the created time of the presentation, else 1980-01-01T00:00:00.000Z, never the clock. | P0 | M1 | R |

### 5.6 Document properties

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-DOM-060 | `CoreProperties` MUST map to `cp:coreProperties` children `dc:title`, `dc:subject`, `dc:creator`, `cp:keywords`, `dc:description`, `cp:lastModifiedBy`, `cp:revision`, `dcterms:created`, `dcterms:modified`, `cp:lastPrinted`, `cp:category`, `cp:contentStatus`, `cp:contentType`, `dc:identifier`, `dc:language` and `cp:version`. | P0 | M1 | R |
| SR-DOM-061 | `dcterms:created` and `dcterms:modified` MUST be written with `xsi:type="dcterms:W3CDTF"` in UTC to whole seconds; readers MUST accept every W3CDTF precision and offsets. | P0 | M1 | R |
| SR-DOM-062 | `ExtendedProperties` MUST map to the extended properties part children `Application`, `AppVersion`, `Company`, `Manager`, `Template`, `PresentationFormat`, `HyperlinkBase`, `TotalTime` (minutes), `DocSecurity`, `ScaleCrop`, `LinksUpToDate`, `SharedDoc`, `HyperlinksChanged`, `DigSig`, `HLinks`, `Slides`, `HiddenSlides`, `Notes`, `Paragraphs`, `Words`, `Characters`, `CharactersWithSpaces`, `Lines`, `MMClips` and `Pages` (§22.2). | P0 | M1 | R |
| SR-DOM-063 | `HeadingPairs` MUST map to `HeadingPairs/vt:vector@baseType="variant"` holding (`vt:lpstr` name, `vt:i4` count) pairs, and `TitlesOfParts` to `TitlesOfParts/vt:vector@baseType="lpstr"`. | P1 | M1 | R |
| SR-DOM-064 | Custom properties MUST map to `Properties/property@fmtid@pid@name@linkTarget` with exactly one variant child; `fmtid` MUST be `{D5CDD505-2E9C-101B-9397-08002B2CF9AE}`; loaded `pid` values MUST be kept and new ones MUST be one greater than the largest, starting at 2 (§22.3). | P0 | M1 | R |
| SR-DOM-065 | `PropertyValue` kinds MUST map to the variant elements of §22.4: `vt:lpwstr`, `vt:lpstr` and `vt:bstr` read as String; `vt:i1`, `vt:i2`, `vt:i4` and `vt:int` as Int32; `vt:i8` as Int64; `vt:ui1`, `vt:ui2`, `vt:ui4` and `vt:uint` as UInt32; `vt:ui8` as UInt64; `vt:r4`, `vt:r8`, `vt:decimal`, `vt:cy`, `vt:bool`, `vt:filetime` and `vt:date`, `vt:clsid`, `vt:blob` and `vt:oblob`, `vt:error`; all others as Raw. | P0 | M1 | R |
| SR-DOM-066 | `TotalTime` MUST be written as whole minutes (truncating) and read into `TimeSpan`. | P1 | M1 | R |

### 5.7 Custom XML and tags

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-DOM-070 | `CustomXmlPart` data MUST map to the custom XML item part and `ItemId`/`SchemaReferences` to its properties part `ds:datastoreItem@ds:itemID/ds:schemaRefs/ds:schemaRef@ds:uri` (§22.5). | P0 | M1 | R |
| SR-DOM-071 | `TagCollection` MUST map to the tags part `p:tagLst/p:tag@name@val` in order. | P0 | M1 | R |
| SR-DOM-072 | An empty `TagCollection` MUST NOT produce a tags part, and a `CustomData` with no parts and no tags MUST NOT produce `p:custDataLst`. | P1 | M1 | R |

### 5.8 Hyperlinks

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-DOM-080 | `Hyperlink` MUST map to `CT_Hyperlink` elements: `a:hlinkClick` and `a:hlinkHover` in `p:cNvPr` (shapes), `a:hlinkClick` and `a:hlinkMouseOver` in `a:rPr` (runs), with attributes `r:id`, `invalidUrl`, `action`, `tgtFrame`, `tooltip`, `history` (default true), `highlightClick` (false), `endSnd` (false) and child `a:snd`. | P0 | M1 | R |
| SR-DOM-081 | Action kinds MUST map to `action` values and relationships as listed in section 6.11; a URL MUST use an external hyperlink relationship (`TargetMode="External"`) and a slide jump an internal slide relationship. | P0 | M1 | R |
| SR-DOM-082 | `ColorSource` MUST map to `ahyp:hlinkClr@val` in the hyperlink's extension list ([MS-ODRAWXML] 2.35); the ext URI MUST be taken from the extension table of chapter 21. | P1 | M1 | R |
| SR-DOM-083 | `Sound` MUST map to `a:snd@r:embed@name@builtIn` with the WAV part related as audio. | P1 | M1 | R |
| SR-DOM-084 | Readers MUST treat `r:id=""` with no `action` as `None` and MUST write `None` as `action="ppaction://noaction"` with `r:id=""` only when other attributes (sound, tooltip) must be kept; otherwise the element MUST be omitted. An element with `action="ppaction://noaction"` that was read from a file MUST be written back as it was. | P0 | M1 | R |

### 5.9 View properties

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-DOM-090 | `ViewProperties` MUST map to the view properties part `p:viewPr@lastView@showComments` (`ST_ViewType` tokens `sldView`, `sldMasterView`, `notesView`, `handoutView`, `notesMasterView`, `outlineView`, `sldSorterView`, `sldThumbnailView`). | P1 | M1 | R |
| SR-DOM-091 | `NormalViewProperties` MUST map to `p:normalViewPr@showOutlineIcons@snapVertSplitter@vertBarState@horzBarState@preferSingleView` with `p:restoredLeft@sz@autoAdjust` and `p:restoredTop@sz@autoAdjust`. | P1 | M1 | R |
| SR-DOM-092 | Slide and notes view properties MUST map to `p:slideViewPr` and `p:notesViewPr` containing `p:cSldViewPr@snapToGrid@snapToObjects@showGuides` with `p:cViewPr@varScale` (`p:scale/a:sx@n@d`, `a:sy@n@d`, `p:origin@x@y`) and `p:guideLst/p:guide@orient@pos`. | P1 | M1 | R |
| SR-DOM-093 | Outline view properties MUST map to `p:outlineViewPr/p:cViewPr` and `p:sldLst/p:sld@r:id@collapse`; notes-text and sorter views MUST map to `p:notesTextViewPr/p:cViewPr` and `p:sorterViewPr@showFormatting/p:cViewPr`. A `p:guideLst` of the view properties that a presentation-level guide list outranks MUST be written back while the guides of the model are unchanged, if it holds every one of them. | P2 | M1 | R |
| SR-DOM-094 | `GridSpacing` MUST map to `p:gridSpacing@cx@cy`. | P1 | M1 | R |
| SR-DOM-095 | `p:guide@pos` in view properties MUST use the unit PowerPoint writes, established by TR-DOM-012 (expected: master units as for `p15:guide`); when a presentation-level `p15` guide list exists, it MUST take precedence and both MUST be written. | P1 | M1 | R |

### 5.10 Presentation properties part

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-DOM-100 | `SlideShowSettings` MUST map to `p:presentationPr/p:showPr@loop@showNarration@showAnimation@useTimings` with one of `p:present`, `p:browse@showScrollbar`, `p:kiosk@restart` (milliseconds, default 300000), one of `p:sldAll`, `p:sldRg@st@end`, `p:custShow@id`, and `p:penClr`. A loaded `p:showPr` that had no mode or no range element MUST be written without it while the model holds the default. | P0 | M1 | R |
| SR-DOM-101 | `ShowMediaControls`, `LaserColor` and the browse-mode extension MUST map to `p:showPr` extensions `p14:showMediaCtrls` (`{2FDB2607-1784-4EEB-B798-7EB5836EED8A}`), `p14:laserClr` (`{EC167BDD-8182-4AB7-AECC-EB403E3ABB37}`) and `p14:browseMode` (`{F99C55AA-B7CB-42B0-86F8-08522FDF87E8}`) ([MS-PPTX] 2.2.4, 2.2.6). | P1 | M1 | R |
| SR-DOM-102 | `PrintSettings` MUST map to `p:prnPr@prnWhat@clrMode@hiddenSlides@scaleToFitPaper@frameSlides` (defaults `slides`, `clr`, false, false, false). | P2 | M1 | R |
| SR-DOM-103 | `p:htmlPubPr`, `p:webPr`, `p:clrMru` and unknown presentation-properties extensions MUST be preserved in place. | P1 | M1 | R |
| SR-DOM-104 | Recorded show data (`p14:laserTraceLst` `{3A86A75C-4F4B-4683-9AE1-C65F6400EC91}` and `p14:showEvtLst` `{E180D4A7-C9FB-4DFB-919C-405C955672EB}` on `p:sld`, `p15:isNarration` `{42D2F446-02D8-4167-A562-619A0277C38B}` on `p:nvPr`) MUST be preserved with their owners. | P1 | M1 | R |
| SR-DOM-105 | `Presentation.ChartPropertiesFollowDataPoint` MUST map to `p:presentationPr/p:extLst/p:ext` `{FD5EFAAD-0ECE-453E-9831-46B23BE46B34}` holding `p15:chartTrackingRefBased@val` (absent means false), as specified with its chart semantics in [16](16-charts-model-data.md) §5. | P1 | M4 | R |

## 6. Behaviour and algorithms

### 6.1 Placeholder matching

Type classes: title class = {`Title`, `CenteredTitle`}; body class = {`Body`, `Subtitle`, `Object`, `Chart`, `Table`, `ClipArt`, `Diagram`, `Media`, `Picture`, `Unknown`}; singleton classes = {`DateTime`}, {`Footer`}, {`SlideNumber`}, {`Header`}, {`SlideImage`}.

Slide placeholder S on layout L:

1. If `S.EffectiveIndex` is 4294967295, S has no parent (rule `None`).
2. Otherwise, the parent is the first placeholder on L, in z-order, whose `EffectiveIndex` equals `S.EffectiveIndex` (rule `Index`, [MS-OI29500] 2.1.1127; indexes on layouts and masters are unique).
3. Otherwise, if S belongs to the title class or a singleton class, the parent is the first placeholder on L of the same class (rule `TypeFallback`; PowerSharp repair for files from other producers, reported as `PS0710`).
4. Otherwise S has no parent (rule `None`, `PS0710`).

Layout placeholder P on master M: the parent is the first placeholder on M (z-order) of type `Title` for the title class, of type `Body` for the body class, and of the same type for `DateTime`, `Footer` and `SlideNumber` (rule `TypeClass`). `Header` and `SlideImage` have no parent on slide masters.

Notes-slide placeholder N on the notes master: the parent is the first notes-master placeholder of the same type (rule `Type`, [MS-OI29500] 2.1.1127).

Results are cached per (shape, presentation version). `ExplainPlaceholderBinding()` returns the rule, the parent and the candidates considered.

### 6.2 Header and footer items

1. Effective flags of a layout L are `L.HeaderFooter ?? L.Master.HeaderFooter`; null means all items off.
2. `Slides.Add(L)` copies L's `DateTime`, `Footer` and `SlideNumber` placeholders onto the new slide when the corresponding effective flag is true. A copied item has the same `p:ph` (type, idx, size), no transform and the layout placeholder's text (`slidenum` field for slide numbers).
3. `SetXxxVisible(true)` on a slide copies the item from the layout, or from the master when the layout has none; if neither has one, it throws `InvalidOperationException`.
4. `Presentation.HeaderFooter.Apply(settings)`: for every page in `Scope` (slides; notes slides; handout master), skipping slides whose layout type is `Title` when `ExcludeTitleSlides` is set, apply each non-null visibility and text setting with steps 2–3. Then set `HeaderFooter` on every master and layout (for `Slides` scope) or on the notes or handout master to flags matching the requested visibility; title-type layouts get all flags false when `ExcludeTitleSlides` is set. The footer, date and header text is also written to the items of these masters and layouts, as PowerPoint does.
5. Automatic date items write `a:fld type="datetimeN"` with a deterministic field GUID (section 6.10) and the value formatted at the time of the call from the `TimeProvider` (chapter 11 formats). Saving never refreshes field text.

### 6.3 Applying a layout

`ApplyLayout(S, L', options)` with `ApplyLayoutOptions(ResetPositions = true, RemoveEmptyUnmatched = true)`:

1. Match each placeholder of S against L': first those of the same type and index, then those of the same type, then those of the same index within one class, each in z-order. Then pair the remaining body-class placeholders of S and L' in z-order. PowerPoint 16.0 prefers the type to the index (measured).
2. Matched placeholders take the target's `idx` and type (the type changes only within its class); when `ResetPositions` is true their declared transform is removed. A picture, table, chart or other graphic frame has no inherited frame, so it takes the frame of the target as its own; where the target states no place, the declared transform stays.
3. Unmatched placeholders with content keep their appearance: their effective inheritable values are copied into declared values and `idx` becomes 4294967295. Unmatched empty placeholders are deleted when `RemoveEmptyUnmatched` is true.
4. Every unmatched layout placeholder of L' other than date, footer, slide-number and header items is added to S as an empty placeholder, in the order of the layout.
5. Header/footer items on S are rebound when L' has the same item and are otherwise kept as in step 3.
6. S is bound to L', the dependents indexes are updated and the version increments once.

`Reset()` runs steps 1–6 with the current layout and `ResetPositions = true`, and also removes declared geometry, fill, line, effect and body-property overrides from the placeholders; text and run formatting are kept.

### 6.4 Slide sizes and scaling

Preset dimensions (landscape, EMU) and `ST_SlideSizeType` tokens:

| Preset | Token | Width × height |
|---|---|---|
| `Screen4x3` | `screen4x3` | 9144000 × 6858000 |
| `Letter` | `letter` | 9144000 × 6858000 |
| `A4` | `A4` | 9906000 × 6858000 |
| `Slide35mm` | `35mm` | 10287000 × 6858000 |
| `Overhead` | `overhead` | 9144000 × 6858000 |
| `Banner` | `banner` | 7315200 × 914400 |
| `Screen16x9` | `screen16x9` | 9144000 × 5143500 |
| `Screen16x10` | `screen16x10` | 9144000 × 5715000 |
| `Widescreen` | none (custom) | 12192000 × 6858000 |
| `Ledger` | `ledger` | 12179300 × 9134475 |
| `A3` | `A3` | 12801600 × 9601200 |
| `B4Iso` | `B4ISO` | 10826750 × 8120063 |
| `B5Iso` | `B5ISO` | 7169150 × 5376863 |
| `B4Jis` | `B4JIS` | 10972800 × 8229600 |
| `B5Jis` | `B5JIS` | 7315200 × 5486400 |
| `HagakiCard` | `hagakiCard` | 4572000 × 2971800 |

All rows are measured: PowerPoint 16.0 build 20625 writes these values when `PageSetup.SlideSize` is set to the preset (a new presentation for `Widescreen`), and swaps them for portrait (TR-DOM-013, T07.13.04).

Scaling, with W×H the old size and W′×H′ the new one, sx = W′/W and sy = H′/H:

1. `DoNotScale`: only the size changes.
2. `EnsureFit` uses s = min(sx, sy); `Maximize` uses s = max(sx, sy).
3. For every top-level shape on every slide, layout and master: x′ = x·s + (W′ − W·s)/2, y′ = y·s + (H′ − H·s)/2, cx′ = cx·s, cy′ = cy·s, rounded to the nearest EMU. Group children follow their group's transform; line widths do not change.
4. Declared font sizes on those pages and in master text styles scale by s, rounded to 1/100 pt and clamped to 1..4000 pt; table column widths and row heights scale by s.
5. Notes pages and handouts are not scaled. Content-aware reflow is chapter 40's.

PowerPoint 16.0 also scales text margins, indents, tab sizes and cell margins (measured); PowerSharp does not yet.

### 6.5 Section maintenance

- Sections are stored as an ordered list of (section, first slide index, count). Every slide operation updates the counts in O(number of sections).
- Insert at p: the slide joins the section of slide p − 1, or the first section when p = 0 (FR-DOM-148).
- Move: slides leave their sections and join the section of their new predecessor (or the first section when moved to 0).
- Load repair (`PS0705`): unknown slide IDs are dropped; a slide listed twice keeps its first section; unlisted slides join the section of their predecessor (or the first section); when a section's slides are not contiguous in slide order, later slides join the section of their predecessor. Slide order is never changed by repair.

### 6.6 Slide removal cascade

Removing slide S, in order: remove its notes slide; remove its comments; remove it from its section (an emptied section stays); remove it from every custom show and the outline collapse list; reset hyperlinks targeting S to `None` (`PS0703`) and return their refs; delete the slide; release blobs no longer referenced (blob store reference counts); increment the version once.

### 6.7 Importing from another presentation

1. Check that every source slide belongs to the source presentation; open a transaction on the destination (FR-DOM-289).
2. Choose the target layout per slide:
   - `KeepSourceFormatting`: reuse a destination master whose canonical content hash (including its theme) equals the source master's, else copy the source master, its theme and the layouts the batch uses (PowerPoint 16.0 copies all layouts of the master, measured); the target is the reused or copied layout.
   - `MatchDestination`: in `TargetMaster ?? Masters[0]`, take the first layout with the same type and name (ordinal, ignoring case), else the same type, else the same name; else copy the source layout into the target master when `AllowCopyMissingLayout` is true (default), rebinding it by type; else take the target master's first layout.
   - `UseLayout(layout)`: that layout.
3. Deep-copy each slide with its shapes, notes (`EnsureNotesMaster` on the destination), comments (authors merged per FR-DOM-285), customer data, tags, custom XML parts (new item IDs on collision), timing, transition, theme override and preserved content. `CloneOptions.IncludeNotes` and `IncludeComments` (both true by default) leave notes and comments out. When the slide comes to another master, a placeholder without a counterpart there keeps the text style of its old master as declared formatting. When the destination has no comments, the comments keep the storage of the source.
4. Copy blobs into the destination blob store, deduplicated by `BlobId`.
5. Call the clone hooks of chapters 12, 14, 15, 16 and 18 for embedded fonts, pictures, media, OLE, charts and SmartArt. Hooks are listed in a static table, not discovered by reflection (AP6).
6. Remap hyperlinks within the batch; reset the others (`PS0717`). Custom shows are not copied. A slide zoom follows its slide when that is in the batch; every other zoom is replaced by its picture, because sections are not copied. The text of a chart belongs to the chart part, so its relationships come along with that part and are not looked for on the slide.
7. Allocate new slide IDs, creation IDs and ref numbers; keep shape IDs.
8. Place slides (FR-DOM-288), commit, and return the `ImportResult`.

The canonical content hash is SHA-256 over the chapter 21 writer's canonical serialization of the page, in which relationship IDs are replaced by the content hashes of their targets.

### 6.8 Comment storage conversion

- Legacy to modern: the author gets a deterministic `ModernId` if missing; each comment gets a deterministic GUID, `created` from `dt` (offset per SR-DOM-044), status `Active`, `SlideAnchor`, position converted from eighth points to EMU, its text as one paragraph per line; threaded replies move into their parent's reply list.
- Modern to legacy: the author gets a `LegacyId`; comments get `idx` per FR-DOM-169, `dt` in UTC, position converted to eighth points (shape anchors use the anchored shape's top-left corner); replies become comments with `p15:threadingInfo`. Status, anchors, rich text, dates and assignments that legacy storage cannot hold are dropped and reported once per slide as `PS0721`.

### 6.9 Statistics

Computed when `SaveOptions.Statistics` is `Always`, or `UpdateIfModified` and `Version` differs from the loaded version:

- `Slides`, `HiddenSlides`: slide counts. `Notes`: notes slides with non-empty text. `MMClips`: audio and video frames.
- `Paragraphs`: non-empty paragraphs in slide shapes (not notes, layouts or masters). `Words`: maximal runs of non-`White_Space` characters in those paragraphs.
- `HeadingPairs` and `TitlesOfParts`: the groups "Fonts Used" (distinct theme and run Latin typefaces in first-use order), "Theme" (theme names of masters in order) and "Slide Titles" (`GetTitle()` or empty), each with its count.
- `Characters`, `CharactersWithSpaces`, `Lines`, `Pages` and `PresentationFormat` are preserved; `Create()` sets `PresentationFormat` to "Widescreen".

### 6.10 Deterministic identifiers

- Seed: `CreateOptions.IdSeed` or `LoadOptions.IdSeed` when given; otherwise for loaded files the first 16 bytes of SHA-256 over the main part's bytes, and for `Create` the first 16 bytes of SHA-256 over "PowerSharp/Create/" followed by the `TimeProvider`'s UTC ticks.
- GUIDs (sections, modern comments and authors, custom XML items, field IDs): UUID version 5 (RFC 9562 §5.5) with the seed as namespace and the name "kind:counter".
- Creation IDs: the first four bytes of SHA-256(seed, "creationId", counter) as an unsigned integer, skipping 0 and values already used.
- Counters are per kind and only increase.

### 6.11 Hyperlink actions

| `ActionType` | `action` attribute | Relationship |
|---|---|---|
| `Url` | absent | External hyperlink relationship |
| `NoAction` | `ppaction://noaction` (or absent with empty `r:id`) | None |
| `NextSlide`, `PreviousSlide`, `FirstSlide`, `LastSlide`, `LastViewedSlide`, `EndShow` | `ppaction://hlinkshowjump?jump=` + `nextslide`, `previousslide`, `firstslide`, `lastslide`, `lastslideviewed`, `endshow` | None |
| `Slide` | `ppaction://hlinksldjump` | Internal slide relationship |
| `CustomShow` | `ppaction://customshow?id=N&return=true` (or `false`) | None |
| `OpenPresentation` | `ppaction://hlinkpres?slideindex=N&slidetitle=T` | External relationship to the file |
| `OpenFile` | `ppaction://hlinkfile` | External relationship to the file |
| `Program` | `ppaction://program` | External relationship to the program |
| `Macro` | `ppaction://macro?name=M` | None |
| `OleVerb` | `ppaction://ole?verb=N` | None |
| `StartStopMedia` | `ppaction://media` | None |
| `Unknown` | any other value | Kept as read |

Parsing compares the scheme, host and parameter names ignoring case and percent-decodes parameter values; writing uses the lower-case forms above and percent-encodes values.

### 6.12 Default content and placeholder kinds

- Default layouts, in order, with the names and types PowerPoint users expect: Title Slide (`title`), Title and Content (`obj`), Section Header (`secHead`), Two Content (`twoObj`), Comparison (`twoTxTwoObj`), Title Only (`titleOnly`), Blank (`blank`), Content with Caption (`objTx`), Picture with Caption (`picTx`), Title and Vertical Text (`vertTx`), Vertical Title and Text (`vertTitleAndTx`). Geometry, styling and prompts are authored by the team.
- `Layouts.Add(type, name)` uses a team-authored placeholder template for each of the 36 layout types, stored with the default resources.
- The default notes master has slide-image, body, header, date, footer and slide-number placeholders; the default handout master has header, date, footer and slide-number placeholders.
- `PlaceholderKind` mapping: `Content` → `obj`; `VerticalContent` → `obj` with `orient="vert"`; `Text` → `body`; `VerticalText` → `body` with `orient="vert"`; `Picture` → `pic`; `Chart` → `chart`; `Table` → `tbl`; `SmartArt` → `dgm`; `Media` → `media`; `OnlineImage` → `clipArt`.

## 7. Rendering rules

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| RR-DOM-001 | A slide MUST be composed bottom to top from the effective background, the master's non-placeholder shapes (only when both the slide's and the layout's `ShowMasterShapes` are true), the layout's non-placeholder shapes (only when the slide's `ShowMasterShapes` is true) and the slide's shapes in z-order. | P0 | M2 | V |
| RR-DOM-002 | Layouts and masters rendered as pages MUST compose the same way one level up (master shapes under layout shapes when the layout's `ShowMasterShapes` is true). | P1 | M2 | V |
| RR-DOM-003 | Placeholders of layouts and masters MUST NOT be drawn on slides, and empty slide placeholders MUST NOT draw prompt text or outlines in any export. | P0 | M2 | V |
| RR-DOM-004 | Multi-page exports MUST skip hidden slides unless the export options include them; numbering MUST still count hidden slides. | P0 | M2 | U, V |
| RR-DOM-005 | `slidenum` fields MUST render `Slide.Number` (notes pages: the parent slide's number); date fields are evaluated with the `TimeProvider` of the render options, and MUST render the field text stored in the file when the options ask for cached fields (RR-TXT-010, FR-SCN-142). | P0 | M2 | V |
| RR-DOM-006 | Slide header/footer items MUST render only when their placeholder is present on the slide. | P0 | M2 | V |
| RR-DOM-007 | A notes page MUST compose the notes master's background and non-placeholder shapes (when `ShowMasterShapes`), then the notes slide's shapes; the slide-image placeholder MUST show the slide's scene scaled to fit its bounds, aspect preserved and centered. | P0 | M3 | V |
| RR-DOM-008 | Handout pages MUST place 1, 2, 3, 4, 6 or 9 slide images per page over the handout master's shapes, with the frame geometry of chapter 24; header, footer, date and page-number items MUST render when the handout master's flags are true. | P1 | M3 | V |
| RR-DOM-009 | Slide pages MUST use `SlideSize`; notes and handout pages MUST use `NotesSize`. | P0 | M2 | U |
| RR-DOM-010 | Rendering a layout or master for previews MUST draw placeholder prompts only when `ShowPlaceholderPrompts` is set in the render options. | P1 | M2 | V |
| RR-DOM-011 | Comments, guides and the grid MUST NOT be drawn on pages; comment annotations in PDF are chapter 27's. | P0 | M2 | V |

## 8. Errors, limits and security

### 8.1 Diagnostics

| Code | Name | Severity | When |
|---|---|---|---|
| PS0701 | SlideIdRepaired | warning | A slide ID is duplicated or outside 256..2147483647; later duplicates get new IDs |
| PS0702 | MasterLayoutIdRepaired | warning | Master or layout IDs collide or are below 2147483648 |
| PS0703 | HyperlinkTargetRemoved | warning | A hyperlink lost its target slide or custom show and was reset to `None` |
| PS0704 | SlideLayoutMissing | warning | A slide had no valid layout and was bound to the first layout of the first master |
| PS0705 | SectionsRepaired | warning | Section lists were inconsistent (section 6.5) |
| PS0706 | CustomShowRepaired | warning | A custom show referenced missing slides, or a removed show was referenced |
| PS0707 | CommentAuthorMissing | warning | A comment referenced an unknown author; an author named "Unknown" was created |
| PS0708 | CommentIndexRepaired | warning | Duplicate legacy comment indexes were renumbered |
| PS0709 | CommentAnchorRetargeted | warning | A comment anchor pointed at a missing element and now anchors to the slide |
| PS0710 | PlaceholderUnmatched | info | A placeholder bound by type fallback or has no parent |
| PS0711 | NotesMasterCreated | warning | Notes slides existed without a notes master; the default was created |
| PS0712 | SlideSizeClamped | warning | `p:sldSz` was outside `ST_SlideSizeCoordinate` and was clamped |
| PS0713 | PropertyValueKept | info | A custom property used a variant type kept as raw XML |
| PS0714 | CustomPropertyDuplicate | warning | Duplicate custom property names were found |
| PS0715 | CustomXmlRepaired | warning | A custom XML item had a duplicate ID or was not well-formed (kept as bytes) |
| PS0716 | EmbeddedBinariesDropped | info | `DropEmbeddedBinaries` removed OLE, ActiveX or VBA data (counts in the message) |
| PS0717 | ImportLinkDropped | warning | The importer reset a hyperlink to a slide outside the batch |
| PS0718 | ImportMacroDependency | warning | Imported content references macros that were not copied |
| PS0719 | FormatHintMismatch | warning | `LoadOptions.Format` differed from the detected format |
| PS0720 | TagRepaired | warning | A tag with an empty or duplicate name was dropped |
| PS0721 | CommentConversionLoss | warning | Converting comments to legacy storage dropped data |
| PS0722 | SignatureInvalidated | warning | A property-only update or save invalidated a digital signature |
| PS0723 | ExtraMasterIgnored | warning | More than one notes or handout master was referenced; extras are preserved but unused |

With `RepairPolicy.Strict`, every warning above except PS0716, PS0717, PS0718 and PS0721 becomes `CorruptDocumentException`.

### 8.2 Limits

Registered in the chapter 05 limit registry; exceeding one throws `ResourceLimitExceededException` naming the limit.

| Limit | Default |
|---|---|
| `MaxSlides` | 10000 |
| `MaxLayoutsPerMaster` | 1000 |
| `MaxMasters` | 1000 |
| `MaxCommentsPerSlide` | 10000 |
| `MaxSections` | 10000 |
| `MaxCustomShows` | 1000 |
| `MaxCustomProperties` | 10000 |
| `MaxCustomXmlParts` | 1000 |
| `MaxCustomXmlPartBytes` | 16 MiB |
| `MaxTagsPerOwner` | 10000 |

### 8.3 Security

- PowerSharp never follows, opens or executes hyperlink targets, programs, macros or OLE verbs; they are data.
- Custom XML, comments and property parts are parsed with the secure reader settings of chapter 06 (no DTD, no external entities, bounded sizes).
- `ToUrl` rejects unsafe schemes unless explicitly allowed (FR-DOM-228); lint PSL0710 reports unsafe links read from files.
- Property-only updates and saves of signed files report `PS0722`; signature handling is chapter 32's.
- Comment author user IDs and provider IDs are personal data; `removePersonalInfoOnSave` clears them (FR-DOM-189).

## 9. Non-functional requirements

Times are measured after warm-up on the chapter 35 reference machine.

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| NFR-DOM-001 | Creating a presentation and adding 1000 slides from a three-placeholder layout MUST take under 300 ms and allocate under 150 MB. | P1 | M1 | B |
| NFR-DOM-002 | Resolving the placeholder parents of every placeholder in a 500-slide deck MUST take under 20 ms cold and be O(1) per lookup once cached. | P1 | M1 | B |
| NFR-DOM-003 | Cloning a 50-shape slide within a presentation MUST take under 1 ms; importing 100 slides that share one master from another deck MUST take under 150 ms excluding blob copies. | P1 | M1 | B |
| NFR-DOM-004 | Moving or removing one slide in a 10000-slide deck MUST take under 1 ms (section and dependents indexes are incremental). | P1 | M1 | B |
| NFR-DOM-005 | An empty slide MUST use under 4 KB of model memory; a 500-slide text-only deck model MUST use under 60 MB. | P2 | M1 | B |
| NFR-DOM-006 | Concurrent read-only access to slides, placeholders, comments and properties of an unmodified presentation MUST be safe (FR-ARC-070) and MUST NOT take locks on the hot path. | P0 | M2 | U |

## 10. Test and acceptance

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| TR-DOM-001 | Every requirement in sections 4 and 12 MUST have at least one unit test whose name or attribute cites the requirement ID. | P0 | M1 | U |
| TR-DOM-002 | A PowerPoint-authored placeholder fixture set (index match, type fallback, 4294967295, every layout-to-master class, notes slides, cameo) MUST record the expected parent of every placeholder as golden JSON, and the resolver MUST match it. | P0 | M1 | U |
| TR-DOM-003 | Header/footer fixtures created in PowerPoint (apply to all, exclude title slides, notes and handouts) MUST equal, after semantic XML diff, the result of applying the same settings through the API to the same source deck. | P0 | M1 | R |
| TR-DOM-004 | Property-based tests MUST run random sequences of slide and section operations and assert INV-DOM-5 and the section rules after every step. | P0 | M1 | U |
| TR-DOM-005 | Comment fixtures (legacy, legacy threaded, modern with replies, status and every anchor kind) authored in PowerPoint for Microsoft 365 MUST round-trip without semantic diff, and conversions in both directions MUST produce the documented results. | P0 | M1 | R |
| TR-DOM-006 | Property fixtures covering core, extended and every variant type MUST round-trip; recomputed statistics MUST match golden values. | P0 | M1 | R |
| TR-DOM-007 | One fixture per hyperlink action, for shapes and runs, click and hover, MUST round-trip; the action parser MUST be tested with malformed and mixed-case values. | P0 | M1 | R, U |
| TR-DOM-008 | Importer tests MUST cover the three layout policies, master deduplication, hyperlink remapping, author merging and blob deduplication, and the outputs MUST open in PowerPoint (Windows runner) and LibreOffice without repair. | P0 | M1 | R, M |
| TR-DOM-009 | Slide-size scaling from 4:3 to 16:9 and back with `EnsureFit` and `Maximize` MUST match PowerPoint reference renders with SSIM ≥ 0.97. | P1 | M2 | V |
| TR-DOM-010 | `Create()` plus one slide per default layout MUST validate against the ECMA-376 schemas (chapter 36 harness) and open in PowerPoint without repair. | P0 | M1 | C, M |
| TR-DOM-011 | Applying the same operations with a fixed `TimeProvider` and ID seed MUST produce byte-identical saved files, and identifier allocation MUST match golden values. | P0 | M1 | R |
| TR-DOM-012 | PowerPoint-authored fixtures MUST establish the units of `p:guide@pos` in view properties and of `p188:pos`; the results MUST be recorded in section 5 before E07 closes. | P0 | M1 | R |
| TR-DOM-013 | Reference files created in PowerPoint for every slide-size preset MUST confirm the dimensions in section 6.4, filling in the measured presets. | P1 | M1 | U |
| TR-DOM-014 | The M1 corpus (chapter 36) MUST load and save with zero semantic diffs in every element this chapter maps. | P0 | M1 | R |
| TR-DOM-015 | An operation-sequence fuzzer MUST apply random typed-API and operation calls and assert INV-DOM-1..8 with no exceptions other than those documented. | P1 | M1 | F |

Epic exit: TR-DOM-001..015 pass; the coverage matrix in section 11 has no unmapped type; every lint rule in section 12 has positive and negative fixtures.

## 11. Feature coverage matrix

| Aspose.Slides type | PowerSharp equivalent | Requirements | Pri | Notes |
|---|---|---|---|---|
| `Presentation`, `IPresentation` | `Presentation` | FR-DOM-001..008, IR-DOM-001 | P0 | Save and image overloads: chapters 21, 24, 34; text search and replace: chapter 11; protection, signatures, labels: chapter 32; fonts: chapter 12; images and media: chapters 14, 15; VBA: chapter 33; `CurrentDateTime` → `TimeProvider` (01 §7) |
| `IPresentationComponent`, `ISlideComponent` | `ModelNode.Presentation` and the owning page through `ModelNode` ancestry | IR-ARC-010, IR-DOM-005 | P0 | |
| `PresentationFactory`, `IPresentationFactory` | Static `Presentation.Create`, `Load`, `Inspect`; text extraction in chapter 34 | FR-DOM-300, FR-DOM-305 | P0 | No factory object (IR-DOM-005) |
| `PresentationInfo`, `IPresentationInfo` | `PresentationInfo` | FR-DOM-305..309 | P0 | `WriteBindedPresentation` → `Presentation.UpdateProperties` |
| `LoadOptions`, `ILoadOptions` | `LoadOptions` record | FR-DOM-300..304 | P0 | Fonts: chapter 12; warnings: chapter 05; blobs: 01 §6.5; interruption: `CancellationToken`; resource callback: `IResourceResolver`; spreadsheet: chapter 16; `OnlyLoadDocumentProperties` → `Inspect(...).ReadProperties()` |
| `LoadFormat` | `LoadOptions.Format` (`DocumentFormat?`, null = detect) | FR-DOM-301 | P0 | PowerPoint 95 read is chapter 22 (P3) |
| `SourceFormat` | `Presentation.SourceFormat` | FR-DOM-002 | P0 | |
| `BaseSlide`, `IBaseSlide` | `SlideBase` | FR-DOM-005..007, IR-DOM-001 | P0 | Run joining: chapter 11; find by alt text: chapters 09, 34; `Equals` → canonical content hash (section 6.7) |
| `Slide`, `ISlide` | `Slide` | FR-DOM-020..032 | P0 | Rendering methods: chapters 24, 25, 29 |
| `SlideCollection`, `ISlideCollection` | `SlideCollection`, `Importer` | FR-DOM-020..025, FR-DOM-280..289 | P0 | PDF and HTML import: chapter 31 |
| `LayoutSlide`, `ILayoutSlide` | `SlideLayout` | FR-DOM-041..052 | P0 | |
| `LayoutSlideCollection`, `ILayoutSlideCollection` | `LayoutCollection` | FR-DOM-043..049 | P0 | |
| `MasterLayoutSlideCollection`, `IMasterLayoutSlideCollection` | `SlideMaster.Layouts` | FR-DOM-043..053 | P0 | |
| `GlobalLayoutSlideCollection`, `IGlobalLayoutSlideCollection` | `Presentation.Layouts` (`PresentationLayouts`) | FR-DOM-050, FR-DOM-053 | P0 | |
| `MasterSlide`, `IMasterSlide` | `SlideMaster` | FR-DOM-040..055 | P0 | Applying an external theme: chapter 08 |
| `MasterSlideCollection`, `IMasterSlideCollection` | `MasterCollection` | FR-DOM-046, FR-DOM-047, FR-DOM-054 | P0 | |
| `NotesSlide`, `INotesSlide` | `NotesSlide` | FR-DOM-060..063 | P0 | |
| `NotesSlideManager`, `INotesSlideManager` | `Slide.Notes`, `EnsureNotes`, `RemoveNotes` | FR-DOM-061, FR-DOM-063 | P0 | |
| `MasterNotesSlide`, `IMasterNotesSlide` | `NotesMaster` | FR-DOM-064..066 | P0 | |
| `IMasterNotesSlideManager` | `Presentation.NotesMaster`, `EnsureNotesMaster`, `RemoveNotesMaster` | FR-DOM-065, FR-DOM-066 | P0 | |
| `MasterHandoutSlide`, `IMasterHandoutSlide` | `HandoutMaster` | FR-DOM-064, FR-DOM-065 | P1 | |
| `IMasterHandoutSlideManager` | `Presentation.HandoutMaster`, `EnsureHandoutMaster`, `RemoveHandoutMaster` | FR-DOM-065, FR-DOM-066 | P1 | |
| `SlideSize`, `ISlideSize` | `SlideSize`, `Presentation.SetSlideSize` | FR-DOM-080..083 | P0 | Content-aware reflow: chapter 40 |
| `SlideSizeType` | `SlideSizePreset` | FR-DOM-082, SR-DOM-005 | P0 | |
| `SlideSizeScaleType` | `SlideSizeScaling` | FR-DOM-083 | P0 | |
| `SlideOrientation` | `SlideOrientation` (derived from width and height) | FR-DOM-080 | P0 | |
| `NotesSize`, `INotesSize` | `Presentation.NotesSize` | FR-DOM-084 | P0 | |
| `SlideLayoutType` | `SlideLayoutType` | FR-DOM-041, SR-DOM-021 | P0 | |
| `Placeholder`, `IPlaceholder` | `Placeholder` on `Shape.Placeholder` | FR-DOM-100..111 | P0 | |
| `PlaceholderType` | `PlaceholderType` | FR-DOM-100, SR-DOM-031 | P0 | |
| `PlaceholderSize` | `PlaceholderSize` | SR-DOM-032 | P0 | |
| `LayoutPlaceholderManager`, `ILayoutPlaceholderManager` | `SlideLayout.AddPlaceholder(PlaceholderKind, Rect, string?)` | FR-DOM-052 | P1 | |
| `BaseHeaderFooterManager`, `IBaseHeaderFooterManager` | `HeaderFooterFlags`, `SlideHeaderFooter` | FR-DOM-120..129 | P0 | No manager objects (IR-DOM-005) |
| `BaseSlideHeaderFooterManager`, `IBaseSlideHeaderFooterManager` | `SlideHeaderFooter` | FR-DOM-121..125 | P0 | |
| `BaseHandoutNotesSlideHeaderFooterManager`, `IBaseHandoutNotesSlideHeaderFooterManag` | Header item on `SlideHeaderFooter` (notes slides) and the notes and handout master flags | FR-DOM-126 | P0 | |
| `SlideHeaderFooterManager`, `ISlideHeaderFooterManager` | `Slide.HeaderFooter` | FR-DOM-121..125 | P0 | |
| `LayoutSlideHeaderFooterManager`, `ILayoutSlideHeaderFooterManager` | `SlideLayout.HeaderFooter`, `ApplyHeaderFooterToDependents` | FR-DOM-120, FR-DOM-127 | P1 | |
| `MasterSlideHeaderFooterManager`, `IMasterSlideHeaderFooterManager` | `SlideMaster.HeaderFooter`, `ApplyHeaderFooterToDependents` | FR-DOM-120, FR-DOM-127 | P1 | |
| `NotesSlideHeaderFooterManager`, `INotesSlideHeaderFooterManager` | `NotesSlide.HeaderFooter` | FR-DOM-121, FR-DOM-126 | P0 | |
| `MasterNotesSlideHeaderFooterManager`, `IMasterNotesSlideHeaderFooterManager` | `NotesMaster.HeaderFooter` and `Apply` with notes scope | FR-DOM-120, FR-DOM-128 | P1 | |
| `MasterHandoutSlideHeaderFooterManager`, `IMasterHandoutSlideHeaderFooterManager` | `HandoutMaster.HeaderFooter` and `Apply` with handout scope | FR-DOM-120, FR-DOM-128 | P1 | |
| `PresentationHeaderFooterManager`, `IPresentationHeaderFooterManager` | `Presentation.HeaderFooter.Apply(HeaderFooterSettings)` | FR-DOM-128 | P0 | Title-slide visibility → `ExcludeTitleSlides` |
| `Section`, `ISection` | `Section` | FR-DOM-140..150 | P0 | |
| `SectionCollection`, `ISectionCollection` | `SectionCollection` | FR-DOM-141..149 | P0 | |
| `SectionSlideCollection`, `ISectionSlideCollection` | `Section.Slides` | FR-DOM-140 | P0 | |
| `Comment`, `IComment` | `Comment` | FR-DOM-163..175 | P0 | |
| `ModernComment`, `IModernComment` | `Comment` with `Storage = Modern`, `Status`, `Anchor` | FR-DOM-166, FR-DOM-167, FR-DOM-171, FR-DOM-172 | P0 | |
| `ModernCommentStatus` | `CommentStatus` | FR-DOM-166, SR-DOM-053 | P0 | |
| `CommentAuthor`, `ICommentAuthor` | `CommentAuthor` | FR-DOM-160..162 | P0 | |
| `CommentAuthorCollection`, `ICommentAuthorCollection` | `CommentAuthorCollection` | FR-DOM-161, FR-DOM-162 | P0 | |
| `CommentCollection`, `ICommentCollection` | `Slide.Comments` (`SlideCommentCollection`), `CommentAuthor.Comments` | FR-DOM-164, FR-DOM-173 | P0 | |
| `DocumentProperties`, `IDocumentProperties` | `DocumentProperties` (`Core`, `Extended`, `Custom`) | FR-DOM-180..190 | P0 | Sensitivity labels: chapter 32 |
| `HeadingPair`, `IHeadingPair` | `HeadingPair` | FR-DOM-181, SR-DOM-063 | P1 | |
| `CustomData`, `ICustomData` | `CustomData` | FR-DOM-203 | P0 | |
| `CustomXmlPart`, `ICustomXmlPart` | `CustomXmlPart` | FR-DOM-200..202, FR-DOM-207 | P0 | |
| `CustomXmlPartCollection`, `ICustomXmlPartCollection` | `CustomXmlPartCollection` (`Presentation.CustomXmlParts`) | FR-DOM-204, FR-DOM-206 | P0 | |
| `TagCollection`, `ITagCollection` | `TagCollection` | FR-DOM-205 | P0 | |
| `Hyperlink`, `IHyperlink` | `Hyperlink` | FR-DOM-220..229 | P0 | |
| `HyperlinkActionType` | `HyperlinkActionType` | FR-DOM-222 | P0 | |
| `HyperlinkColorSource` | `HyperlinkColorSource` | FR-DOM-227 | P1 | |
| `HyperlinkManager`, `IHyperlinkManager` | Setting `HyperlinkClick` and `HyperlinkHover` to `Hyperlink` values | FR-DOM-221, FR-DOM-224 | P0 | |
| `IHyperlinkContainer` | `HyperlinkClick` and `HyperlinkHover` on shapes (chapter 09) and runs (chapter 11) | FR-DOM-224 | P0 | |
| `HyperlinkQueries`, `IHyperlinkQueries` | `HyperlinkQuery` on `SlideBase` and `Presentation` | FR-DOM-224 | P0 | |
| `ViewProperties`, `IViewProperties` | `ViewProperties` | FR-DOM-240 | P1 | |
| `ViewType` | `ViewType` | FR-DOM-240, SR-DOM-090 | P1 | |
| `NormalViewProperties`, `INormalViewProperties` | `NormalViewProperties` | FR-DOM-241 | P1 | |
| `NormalViewRestoredProperties`, `INormalViewRestoredProperties` | `RestoredRegion` | FR-DOM-241 | P1 | |
| `CommonSlideViewProperties`, `ICommonSlideViewProperties` | `CommonSlideViewProperties` | FR-DOM-242 | P1 | |
| `SplitterBarStateType` | `SplitterBarState` | FR-DOM-241 | P1 | |
| `DrawingGuide`, `IDrawingGuide` | `DrawingGuide` | FR-DOM-245, FR-DOM-246 | P1 | |
| `DrawingGuidesCollection`, `IDrawingGuidesCollection` | `DrawingGuideCollection` | FR-DOM-245 | P1 | |
| `SlideShowSettings` | `SlideShowSettings` | FR-DOM-260, FR-DOM-261 | P0 | |
| `SlideShowType`, `PresentedBySpeaker`, `BrowsedByIndividual`, `BrowsedAtKiosk` | `SlideShowMode` (`Presenter`, `Browsed`, `Kiosk`) with `ShowScrollbar` and `KioskRestart` | FR-DOM-260 | P0 | |
| `SlidesRange` | `SlideShowRange` | FR-DOM-261 | P0 | |

## 12. AI surface

### 12.1 DeckView fields

| Detail level | Fields contributed by this chapter |
|---|---|
| `Outline` | `deck.title` (core title, else the first slide title), `deck.slideSize` {widthEmu, heightEmu, preset, orientation}, `deck.slideCount`, `deck.firstSlideNumber`, `deck.sections[]` {ref, name, slideRefs}; per slide: ref, index, number, `layout` {ref, name, type}, title, hidden, section ref, `hasNotes`, `commentCount` |
| `Content` | Per slide: `notes` text; `comments[]` {ref, author, created, status, anchorRef, text, replies[]}; `hyperlinks[]` {sourceRef, trigger, action, target (URL or slide ref), tooltip}. Deck: `properties` {title, subject, author, keywords, category, description} and `customProperties[]` {name, type, value} |
| `Layout` | Per placeholder shape: `placeholder` {type, index, orientation, size, parentRef, bindingRule}; per slide: `headerFooter` {footer, slideNumber, dateTime}; `masters[]` {ref, name, layouts[] {ref, name, type, placeholders[] {type, index, boundsEmu, prompt}}} |
| `Style` | None (themes are chapter 08) |
| `Full` | Tags and custom data per element (tag names and values, custom XML item IDs, root elements, sizes); comment authors; extended properties; view properties summary; slide-show settings; custom shows {id, name, slideRefs}; print and photo-album settings; creation IDs |

What is at its default is left out: a horizontal `orientation`, the `size` full, a setting that the file does not state, and empty lists. `notes` is absent with `IncludeNotes` off, and `notes` and `hyperlinks` follow the scope. The members at `Full` are `commentAuthors`, `extendedProperties`, `viewProperties`, `slideShow`, `customShows`, `print`, `photoAlbum` and `creationId`; a custom property of a kind without a JSON form has its `type` only, a blob also `bytes`.

`TemplateView` (38 §5.2) takes from this chapter: every layout's name, `SlideLayoutType`, placeholders (role, index, bounds, prompt) and the usage hint mapped from the layout type: `title` → title; `secHead` → section; `obj`, `tx`, `objOnly` → bullets; `twoObj`, `twoColTx` → twoColumn; `twoTxTwoObj` → comparison; `picTx` → picture; `chart`, `txAndChart`, `chartAndTx` → chart; `tbl` → table; `objTx` → quote; `blank` → blank; `titleOnly` → closing; other types → bullets. A layout of the type `cust` or without a type is judged by its placeholders (38 §14, question 22).

### 12.2 Element refs

This chapter resolves the scopes `deck`, `slide:<sldId>`, `layout:<sldLayoutId>`, `master:<sldMasterId>`, `notes:<sldId of the parent slide>`, `notesMaster`, `handoutMaster` and `section:<RefNumber>`, and the step `comment:<RefNumber>` under a slide scope. The nearest ancestor of `notes:` for a slide without notes is the slide. Diagnostics name a comment as `slide:<sldId>/comment:<RefNumber>`. It adds no steps to the chapter 38 grammar; custom shows and custom XML parts are addressed by their numeric ID and item GUID in operation parameters.

### 12.3 Operations

Common rules: every slide, layout, master, section and comment parameter is an element ref; lengths accept EMU integers or strings with `in`, `cm`, `mm`, `pt` or `px@96` units; all text parameters are plain text unless the operation says paragraphs. Generic errors (PSA3801–PSA3806) follow chapter 38.

| Operation | Parameters | Validation and errors |
|---|---|---|
| `setProperties` | `core?` {title, subject, author, keywords, description, category, contentStatus, contentType, language, identifier, version}; `extended?` {company, manager, hyperlinkBase}; `custom?` {name: value, or {type: string, int32, int64, double, bool, dateTime; value}, or null to delete} | Null removes a property. Names per FR-DOM-183 (PSA0701); unknown core name (PSA3805); value not convertible to type (PSA0702); statistics and app version are read-only (PSA0703) |
| `setSlideSize` | `preset?` (`SlideSizePreset` token) or `width` and `height`; `orientation?`; `scaling` = none, ensureFit, maximize (default none) | Exactly one of preset or width/height, `custom` is no preset (PSA0704); `orientation` turns width and height; range 914400..51206400 EMU (PSA3806) |
| `setFirstSlideNumber` | `value` 0..9999 | PSA3806 |
| `setHeaderFooter` | `scope` = slides, notes, handouts, all; `slides?` refs; `footer?` {visible, text}; `slideNumber?` {visible}; `dateTime?` {visible, fixedText or auto {format: datetime, datetime1..datetime13; language}}; `header?` {visible, text}; `excludeTitleSlides?` | Header on slides (PSA0705); layout lacks the item (PSA0705) |
| `setSlideShowSettings` | `mode`, `showScrollbar?`, `kioskRestartSeconds?` 1..86400, `loop?`, `showNarration?`, `showAnimation?`, `useTimings?`, `penColor?`, `laserColor?`, `showMediaControls?`, `range?` = "all", {from, to} or {customShow: id} | Invalid range or unknown show (PSA0706) |
| `addCustomShow`, `updateCustomShow`, `deleteCustomShow` | `name`, `slides` refs; `showId` for update and delete (`id` is the correlation member of every operation) | Unknown ID (PSA0707); duplicate name (PSA0708) |
| `setViewProperties` | `lastView?`, `showComments?`, `gridSpacing?` {x, y}, `guides?` {view: slide or notes; add[] {orientation, position}; removeAll} | Guide outside the slide (PSA3806) |
| `setTags` | `target` ref (deck, page or shape); `set?` {name: value}; `remove?` names | Empty or over-long name (PSA0709) |
| `addCustomXmlPart`, `deleteCustomXmlPart` | `xml`, `itemId?`, `schemaRefs?`, `attachTo?` refs; `itemId` for delete | Not well-formed (PSA0710); duplicate item ID (PSA0711) |
| `setPresentationSettings` | `rtl?`, `removePersonalInfoOnSave?`, `embedTrueTypeFonts?`, `saveSubsetFonts?`, `autoCompressPictures?`, `showSpecialPlaceholdersOnTitleSlide?` | Schema only |
| `addSlide` | `layout` (ref, {name}, {type} or {hint: TemplateView usage hint}); `master?`; `position?`; `section?`; `placeholders?` {role or "idx:N": text or paragraphs}; `notes?`; `hidden?` | Layout not found, hint lists available names and types (PSA0712); role not on layout, given twice or without text (PSA0713). Roles are `title`, `subtitle`, `body`, `body2` and so on in z-order; `body` counts text and content placeholders, not subtitles, pictures, charts or tables. Without `master` the layout is looked for in the master of the slide before the position, then in the others. Without `position` the slide goes to the end of the section or deck |
| `duplicateSlide` | `slide`, `position?`, `count?` 1..100, `includeNotes?` (true), `includeComments?` (false) | PSA3806. Without `position` the copies follow the slide |
| `deleteSlide`, `moveSlide`, `setSlideHidden`, `resetSlide`, `setSlideName` | `slides` refs; `position` (move); `hidden` (hide); `name` (rename) | PSA3806 for positions and for a slide given twice. `position` counts the slides that are not moved |
| `applyLayout` | `slides`, `layout`, `resetPositions?` (true), `removeEmptyUnmatched?` (true) | PSA0712 |
| `setNotes`, `deleteNotes` | `slide`, `text` or `paragraphs`, `mode` = replace or append | Schema only |
| `importSlides` | `source` {handle} or {blob}; `slides` = "all" or source refs; `position?`; `layoutPolicy` = matchDestination, keepSourceFormatting, useLayout; `layout?`; `targetMaster?`; `includeNotes?`; `includeComments?`; `section?`; `replaceNotesMaster?` (default false: the notes master of the source, with its theme, takes the place of the one of the deck; when the source has none, the deck loses its own unless a slide has notes) | Source not available (PSA0714); ref not in source (PSA0715). A handle is a key of `ApplyOptions.SourceDecks`; a blob is the ID, or the first 8 or more hex digits, of a presentation that the deck holds. Notes and comments come along by default |
| `addSection`, `renameSection`, `deleteSection`, `moveSection` | `name`; `firstSlide?` or `index?` (add); `section`; `deleteSlides?` (false); `position` (move) | Both `firstSlide` and `index` given (PSA0716) |
| `moveSlidesToSection` | `slides`, `section`, `position?` = start, end or index | PSA3806 |
| `addLayout`, `deleteLayout`, `renameLayout` | `master`, `type`, `name`, `basedOn?`; `layout`, `reassignTo?` | Unknown layout type token (PSA0717); layout or master in use without `reassignTo` (PSA0718) |
| `addPlaceholder` | `layout`, `kind` (`PlaceholderKind` token), `bounds`, `prompt?` | Target is not a layout (PSA0719) |
| `removeUnusedLayouts`, `removeUnusedMasters`, `deleteMaster` | `masters?`; `ignorePreserve?`; `master`, `reassignTo?` | PSA0718 |
| `addComment` | `slide`, `text`, `author` {name, initials} or {ref}, `anchor?` (shape or text-range ref on the slide), `position?` {x, y}, `storage?` = modern or legacy | Anchor not on the slide (PSA0720); empty text (PSA0721) |
| `replyToComment`, `editComment`, `deleteComment` | `comment`, `text`, `author` | PSA0721 |
| `resolveComment` | `comment`, `status` = resolved (default), active or closed | Legacy comment (PSA0722, hint: `convertComments`) |
| `convertComments` | `to` = modern or legacy | Schema only; losses reported as warnings |
| `setHyperlink` | `target` (shape or text-range ref), `event` = click or hover, `link` = `HyperlinkSpec` or null (names settled by T11.18.06) | Unsafe scheme without `allowUnsafeScheme` (PSA0723); jump target missing (PSA0724); parameters do not fit the action (PSA0725) |
| `removeHyperlinks` | `scope` (deck or refs), `trigger?` = click, hover or any | Schema only |

`HyperlinkSpec`: `action` (url, slide, firstSlide, lastSlide, nextSlide, previousSlide, lastViewedSlide, endShow, customShow, file, presentation, macro, program, oleVerb, media, none), `url?`, `slide?`, `customShow?`, `returnAfter?`, `path?`, `slideIndex?`, `macro?`, `verb?`, `tooltip?`, `targetFrame?`, `history?`, `highlightClick?`, `endSounds?`, `sound?` (blob ref), `colorSource?` (theme or text), `allowUnsafeScheme?` (false).

An operation warns about what it changes beyond its request (FR-DOM-407): PS0703 for a link whose slide is gone, PS0709 for a comment whose shape is gone, and PSA0726 for a section that gains or loses slides, each with the ref of the element.

### 12.4 Lint rules

| Rule | Severity | Checks | Suggested fix |
|---|---|---|---|
| PSL0701 | info | Layouts with no dependent slides and `Preserve` false | `removeUnusedLayouts` |
| PSL0702 | info | Masters with no dependent slides and `Preserve` false | `removeUnusedMasters` |
| PSL0703 | info | Empty sections | `deleteSection` per section |
| PSL0704 | warning | Core title empty (WCAG 2.4.2; accessible PDF needs it) | `setProperties` with the first slide's title |
| PSL0705 | info | Unresolved modern comments remain (count, refs) | None (human decision) |
| PSL0706 | warning | Internal hyperlink whose target slide or custom show is missing | `setHyperlink` null |
| PSL0707 | info | More than 20 slides (configurable) and no sections | `addSection` at each slide using a `secHead` or `title` layout |
| PSL0708 | info | Footer, slide-number or date items present on at least half (configurable) but not all slides sharing a layout | `setHeaderFooter` for the remaining slides |
| PSL0709 | info | Duplicate layout names within a master | `renameLayout` with a numbered suffix |
| PSL0710 | warning | Unsafe hyperlinks: `javascript`, `vbscript` or `data` schemes, program and macro actions, links to local files | `setHyperlink` null |
| PSL0711 | info | Personal data present (creator, last-modified-by, comment-author user IDs) while `removePersonalInfoOnSave` is false | `setPresentationSettings` removePersonalInfoOnSave; full sanitization in chapter 40 |
| PSL0712 | info | Hidden slides present (count, refs) | None |

### 12.5 Requirements

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-DOM-400 | `Describe` MUST emit the fields of section 12.1 at the stated detail levels, with a ref on every node. | P0 | M1 | U |
| FR-DOM-401 | `ElementRef.Resolve` MUST resolve the scopes and steps of section 12.2; `notes:<id>` MUST resolve only when the slide has a notes slide. | P0 | M1 | U |
| FR-DOM-402 | Every operation in section 12.3 MUST have a JSON schema, a validator and an applier on the shared engine (FR-AIX-030), with the error codes listed there. | P0 | M1 | U |
| FR-DOM-403 | `addSlide` MUST map placeholder roles `title`, `subtitle`, `body`, `body2`… (body-class placeholders in z-order) and `idx:N` to layout placeholders and fill them with text or paragraphs. | P0 | M1 | U |
| FR-DOM-404 | `importSlides` MUST accept a source deck open in the same session by handle, or a blob, and MUST run the importer of section 6.7 atomically within the batch. | P1 | M1 | U |
| FR-DOM-405 | Lint rules PSL0701–PSL0712 MUST run in the core package with configurable thresholds, and suggested fixes MUST clear or reduce their findings. | P0 | M1 | U |
| FR-DOM-406 | `TemplateView` MUST take layouts, placeholders, prompts and usage hints from this chapter as mapped in section 12.1. | P0 | M2 | U |
| FR-DOM-407 | Enhancement: operations that reset or delete dependent data (hyperlinks to deleted slides, comments on deleted shapes, section changes) MUST list the affected refs in the operation's warnings so an agent can repair them. | P1 | M1 | U |
| FR-DOM-408 | Enhancement: `addSlide` with `layout: {hint}` MUST pick the layout with the chapter 38 TemplateView scoring, so agents can add slides without knowing layout names. | P1 | M2 | U |

## 13. Open questions

1. Default `CommentStorage` for new presentations: `Modern` (proposed, matches PowerPoint for Microsoft 365) or `Legacy` (readable by PowerPoint 2016 and earlier). Decides: owner. Tracked as D-025.
2. Font-size rounding and whether line widths and effects scale under `EnsureFit` and `Maximize`. Proposed: section 6.4 as written; E07 confirms against PowerPoint renders in TR-DOM-009.
3. Tag-name case: PowerPoint's object model upper-cases tag names. Proposed: keep the spelling given. Decides: API review.
4. `Application` and `AppVersion` written for new presentations. Proposed: "PowerSharp" and the library version formatted as `MM.mmmm`. Decides: owner. Tracked as D-026.
5. Default `SaveOptions.Statistics`: `UpdateIfModified` (proposed) or `Preserve`. Decides: API review.
6. Whether section and comment ref numbers should survive save and reload (for example by recording a map in a PowerSharp extension). Proposed: no; agents describe again after reopening. Decides: E38.
7. Sections, found by T07.03.01. FR-DOM-174 does not say whether comment and section ref numbers share one counter; each kind has its own, starting at 1. §12 lists a SectionSlideCollection type while §3.4 declares IReadOnlyList<Slide> Slides; §3.4 is followed with a private list. Slide.Section is null when the presentation has no sections. Slide.Section is O(log n) only once the slide's index is known, and Slide.Index is still a linear scan. The section:<n> ref resolver, DeckView section fields, section operations and lint rules PSL0703 and PSL0707 are not in this task and need owners.
8. Placeholder mapping, found by T07.02.06. Placeholder is a value on Shape with no node of its own, so p:ph's preserved payloads share the shape's attribute and extension anchors; the mapper returns their list and the p:nvPr reader and writer (T09.02.04) must pass it back. Explicit defaults (type obj, orient horz, sz full, hasCustomPrompt 0) cannot be told from absent and are omitted on write; only idx keeps absent apart from 0. [MS-PPTX] 2.22 is not cached, so the cameo extension is kept as an unknown type token plus preserved content per FR-DOM-111.
9. Hyperlink mapping, found by T07.07.05. Hyperlink is an immutable record with no preserved content, so unknown extensions come back as raw XML for the owning shape or run mapper to store, and unknown attributes and children of CT_Hyperlink are dropped. PptxUnderstoodNamespaces does not list ahyp, so ahyp:hlinkClr is read as raw XML to avoid PS0653; chapter 21 should list it. HyperlinkSound still holds its WAV in memory rather than in the blob store, and OpenPresentation has no slide title. A known action with extra parameters reads as Unknown. A dangling r:id reports PS2104. Relationship ids inside preserved extensions are not remapped on renumbering (FR-PPTX-108).
10. Document property parts, found by T07.17.01 to T07.17.03. SR-DOM-065's text is garbled; the variant kind list is inferred, and the lexical forms of vt:cy (optional sign and $, up to 4 decimals) and vt:error (0x hex or decimal, written as 0x and 8 hex digits) are chosen. Text in all three parts is ST_Xstring-encoded, core properties included. Narrow integer, date and oblob variants are rewritten as i4, ui4, filetime and blob, so the round trip is semantic. Core xml:lang has no home and is dropped; dates without an offset read as UTC. Repeated known app.xml elements keep the first silently, and unusable custom property names are preserved raw, for want of diagnostic codes.
11. Custom XML and tags, found by T07.17.04 and T07.17.05. The p:cSld customer-data row in PptxElementHandlers carries no relationship context, so the page and p:nvPr readers and the save orchestrator must call the mappers themselves; Shape.CustomData does not exist yet. A tags part shared by several owners is read into each and saved separately, losing the sharing. Tag names and values are not _xHHHH_-decoded on read. Missing or wrong-kind r:ids use PS2104 and PS2102 for want of their own codes. Relationship ordering per SR-PPTX-005 is left to the orchestrator, and new ids follow the highest in use.
12. Comment authors, found by T07.16.01 and T07.16.03. The presence-info extension is read through the legacy mapper's own table, not PptxExtensions.Default, and p15 is not yet an understood namespace (chapter 06 lists it as M4); the loader wiring should register both. The chapter does not say how legacy and modern authors of one deck correspond, so each part's authors are separate. A modern author's colour index is its position. Repeated author ids use PS2109 for want of their own code. Extra content inside p15:presenceInfo is dropped.
13. Section operations, found by T07.03.02 and T07.03.03. §3.4 and §4.8 do not say what AddEmpty or Append do when slides exist without sections; a Default Section holding them is created first. Add at a section's first slide leaves that section empty, reading FR-DOM-142 literally. MoveSlides keeps presentation order and counts its index among the slides the target keeps. Moving to the same position is a no-op. ModelCollection gains insert, remove and move hooks. The addSection, renameSection, deleteSection, moveSection and moveSlidesToSection operations, lint rules PSL0703 and PSL0707, and a public SectionSlideCollection remain for their E07 agent tasks.
14. Legacy comments, found by T07.16.02. No code covers a dangling, self-referencing or cyclic parentCm; the comment becomes top-level with PS0410. The PS0707 placeholder author is named Unknown with empty initials. The §3.3 IsLocalTimeUnspecified flag has no model member, so the mapper keeps each comment's original dt and bias aside. The shared extension table still lists p15:threadingInfo as a placeholder, so the mapper owns its row. The authors part must be written after the comment parts, since writing comments can assign new legacy ids and indexes.
15. Modern comments, found by T07.16.04. SR-DOM-051 lists created before status while SR-DOM-052 lists status first for replies; both are written status first, unverified against PowerPoint. The spec does not define a rich body; only empty bodyPr and lstStyle with plain runs whose properties are lang en-US, dirty or err count as plain. created without an offset is read as UTC. Children of replyLst other than reply, and the attributes and children of p188:pos, are dropped. Anchors stay preserved until T07.16.05, so an anchor set through the API is not yet written. T07.16.06 must call EnsureIds before writing the authors part.
16. Section list, found by T07.03.04. §6.5 names only non-contiguous runs; sections listed in a different order from their slides are repaired the same way, and duplicate or empty section GUIDs get deterministic new GUIDs, both with PS0705. PS0705 is not in the §6.10 repair catalogue, so it is reported directly. A p14 prefix declared above p:ext drops the list, and unknown content inside the extension is not preserved. Section names are not _xHHHH_-decoded. A subset save passes its plan as the extension owner, so later presentation-level extension rows must unwrap it. Attaching n sections on load costs O(n squared).
17. Comment anchors, found by T07.16.05. The pc and ac namespaces are not in spec 06 §6.8's understood table, so real monikers report PS0653 and are dropped when listed as ignorable; rows for pc and ac (owner 07, M1) should be added. The spec does not define cId and sldId; the slide creation id and slide id are used, with cId 0 when the slide has none. Group ancestors are written outermost first in a drawing list. A malformed UnknownAnchor is written as the slide moniker. The slide's shapes must be loaded before its comments part, which T07.16.06 must respect.
18. Comment part wiring, found by T07.16.06. No whole-package save or load exists, so the plan is not yet called: the package writer must plan comments after reserving existing names, pass its targets to the presentation and slide relationship planning, add its entries and route their parts to it, and the loader must follow the comment relationships into the four mappers. p188 is declared on commentRel itself, as PowerPoint does, although spec 21 §6.8 puts known prefixes on the root. Extension delegates receive only the slide, so the relationship id travels through a side table and the plan must run on every save. With no comments the spec is silent on which authors part to keep; the file's is kept, else the storage default. Comment parts carry no source until dirty tracking knows comment nodes. Spec 21 §6.4 does not say whether the modern comment index counts per package or per slide.
19. Placeholder fixtures, found by T07.02.07. PowerPoint 2019 refuses to open the decks with a cameo placeholder and with hdr and sldImg on a layout (error 0x80070570), so their bindings follow the chapter alone; what Microsoft 365 writes for a cameo is unchecked. PowerPoint does not apply the type fallback of section 6.1 and rewrites an orphan to idx 4294967295. Measured through inherited geometry, it agrees with 200 of 208 placeholders; seven of the others are that fallback and one is a footer it linked again. The tests drive the part readers in loader order until the loader exists.
20. Header and footer flags, found by T07.06.01. Section 6.2 step 1 reads missing flags as all items off when a slide is added, while SR-SCN-005 of chapter 24 reads a missing p:hf on the notes or handout master as all items on when rendering; the model keeps null and each user decides. A layout without a master has all flags off. T07.06.05 must replace the preserved p:hf when it maps the flags, or a file gets two.
21. Header and footer items, found by T07.06.02 and T07.06.05. FR-DOM-126 is read so that header items throw on slides for reading as well. A copied item keeps the name of its source with the number replaced by its new ID less 1, as chapter 9 section 6.16 does. A second p:hf in a damaged file is kept as unknown content, and one inside mc:AlternateContent has no special handling. An invalid flag reports PS0414 and reads as on.
22. Slide links and footers, found by T07.06.03 and T07.30.01. Slide.Layout and Slide.Notes are internal until T07.09.01 and T07.11.01 make them public (FR-DOM-020). A new date field shows its text in the en-US pattern for every language until S11.05 brings the patterns of each language. Setting the footer, the header or the date to null hides the item, on which the chapter is silent.
23. Format detection and dropped content, found by T07.29.01 and T07.29.02. Encrypted input without a hint is taken for PPTX or PPT. PS0102 covers only content that a reader registers, which today are the PPTX and the PPT reader; the ODP reader has to register its content when it is connected. The message names the kind and the name of the content.
24. Footers and fixtures, found by T07.06.04, T07.07.06, T07.16.07 and T07.17.06. The scopes of a presentation-wide apply are Slides, Notes, Handouts and All; ExcludeTitleSlides leaves title slides untouched; handout text without a matching placeholder throws. A link without a target and with the action noaction is lost when its slide is written again. PowerPoint 2019 cannot make modern comments, so the unit of p188:pos is not measured; positions of legacy comments are eighths of a point. Statistics omit the number of notes, the Theme group and theme fonts.
25. Slide editing, found by T07.09.01 to T07.09.05. Slide.Layout can be null, for a slide whose file names no usable layout, while section 3.4 shows it without null. Where section 6.2 is silent the code follows PowerPoint 2019: a new slide keeps the order of the shapes of its layout with the footer items, names come from the placeholder type, and date fields get the date of the day. ValidateModel checks the tags of the deck and its pages, not those of shapes. A removed chart slide and comments were not checked in PowerPoint.
26. New presentations, found by T07.12.02: only a template of the caller reports to CreateOptions.Diagnostics, and PS2118 is not reported for it, since a POTX is a valid template. Create takes about 9 ms and 7 MB; NFR-DOM-001 is not measured. The template XML was checked against ECMA-376 by hand, as no schema harness exists (FR-TST-190).
27. Notes added below a notes master without `p:hf` get the slide number only, as PowerPoint does, while SR-SCN-005 reads the missing element as all items on for rendering. ActiveX controls that are not property bags are copied as preserved content.

