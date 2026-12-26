# 08. Themes, color mapping and style matrix

Status: Draft 0.1 · Area code: THM · Epic: [E08](../backlog/E08-themes-styles.md) · Depends on: [01](01-architecture.md), [04](04-core-primitives.md), [07](07-document-model.md), [09](09-shapes-geometry.md), [10](10-fill-line-effects-3d.md), [11](11-text-model.md), [12](12-fonts-text-layout.md), [21](21-pptx-io.md), [38](38-ai-agent-interface.md)

## 1. Scope

In scope:

- The theme model: color scheme, font scheme with per-script fonts, format scheme (fill, line, effect and background fill style lists), object defaults, extra color schemes (color variants), custom colors and the theme family extension.
- Theme overrides on slides, layouts and notes slides, and the theme-override model used by charts.
- Theme assignment to slide masters, the notes master and the handout master; the effective theme of any page.
- Color maps (`p:clrMap`, `p:clrMapOvr`) and color resolution: scheme slots through the color map, `phClr`, system colors; the `IColorContext` implementation that chapter 04's resolver uses.
- Style matrix references (`p:style`: `a:lnRef`, `a:fillRef`, `a:effectRef`, `a:fontRef`), background style references (`p:bgRef`) and theme font references (`+mj-lt`, `+mn-ea`, …).
- Applying themes, color variants and designs; loading and saving theme files (`.thmx`).
- The default themes, authored by the PowerSharp team.
- PPTX mapping of theme and theme-override parts, color maps and style references; the AI surface for theme operations.

Out of scope:

- Color specifications, the 28 color transforms, system and preset color tables and the resolver algorithm: [04](04-core-primitives.md). This chapter supplies the theme context.
- Fill, line, effect and 3D property models and their effective-value chains: [10](10-fill-line-effects-3d.md). The format scheme stores those types.
- Where `p:style` sits on shapes and how shapes default from object defaults: [09](09-shapes-geometry.md). Text property inheritance and `ThemeFontRef` on runs: [11](11-text-model.md). Script detection, font matching and fallback: [12](12-fonts-text-layout.md). Chart parts and their theme-override relationship: [16](16-charts-model-data.md). Table styles: [13](13-tables.md).
- Brand kits and brand-compliance checking: chapter 40.

## 2. Normative references

Editions follow ADR-0008 (newest edition normative; older editions read).

- ECMA-376-1:2016 (5th edition) / ISO/IEC 29500-1:2016 with amendments, DrawingML:
  - Theme elements `a:theme`, `a:themeElements`, `a:clrScheme` (`a:dk1`, `a:lt1`, `a:dk2`, `a:lt2`, `a:accent1`..`a:accent6`, `a:hlink`, `a:folHlink`), `a:fontScheme` (`a:majorFont`, `a:minorFont`, `a:latin`, `a:ea`, `a:cs`, `a:font`), `a:fmtScheme` (`a:fillStyleLst`, `a:lnStyleLst`, `a:effectStyleLst`, `a:effectStyle`, `a:bgFillStyleLst`), `a:objectDefaults` (`a:spDef`, `a:lnDef`, `a:txDef`), `a:extraClrSchemeLst`, `a:extraClrScheme`, `a:custClrLst`, `a:custClr`, `a:themeOverride`, `a:masterClrMapping`, `a:overrideClrMapping`.
  - Style matrix: `a:lnRef`, `a:fillRef`, `a:effectRef`, `a:fontRef` (`CT_StyleMatrixReference`, `CT_FontReference`, `ST_StyleMatrixColumnIndex`, `ST_FontCollectionIndex`), `a:schemeClr` (`ST_SchemeColorVal`), `ST_ColorSchemeIndex`.
  - Theme font references in `a:latin@typeface`, `a:ea@typeface`, `a:cs@typeface` (`+mj-lt`, `+mn-lt`, `+mj-ea`, `+mn-ea`, `+mj-cs`, `+mn-cs`).
- ECMA-376-1:2016 PresentationML: `p:clrMap`, `p:clrMapOvr`, `p:style`, `p:bg/p:bgRef`.
- [MS-OI29500] revision 25.0 (2026-08-18): Office behaviour notes for the theme, color map and style matrix elements above.
- [MS-ODRAWXML] revision 35.0 (2026-10-06) and [MS-PPTX] revision 25.0 (2024-08-20): `thm15:themeFamily` (namespace `http://schemas.microsoft.com/office/thememl/2012/main`).
- ISO 15924 (script codes) for `a:font@script`, including the Office pseudo-scripts `Viet` and `Uigh` ([12](12-fonts-text-layout.md) FR-LYT-062).
- WCAG 2.2 §1.4.3 and §1.4.11 (contrast) and CIE DE2000 (color difference) for theme lint rules.

## 3. Concepts and model

### 3.1 Terms

| Term | Meaning |
|---|---|
| Theme | The `a:theme` part related from a slide master, the notes master or the handout master. |
| Theme override | An `a:themeOverride` part related from a slide, layout, notes slide or chart. It may replace the color, font and format schemes individually. |
| Color map | The mapping from the eight mapped scheme names (bg1, tx1, bg2, tx2, accent1–6, hlink, folHlink) to the twelve color-scheme slots. Masters declare one (`p:clrMap`); slides, layouts and notes slides may override it. |
| Style matrix | The four lists of the format scheme indexed by `p:style` references. |
| Placeholder color (`phClr`) | The color that a style reference supplies to the referenced style; any `schemeClr val="phClr"` inside the style takes it. |
| Effective theme | The theme, color map and placeholder-color scope that apply when resolving a page's colors and fonts. |

### 3.2 Invariants

| ID | Invariant |
|---|---|
| INV-THM-1 | Every slide master, notes master and handout master has exactly one theme; themes are not shared between masters in the model (sharing in the file is split on load). |
| INV-THM-2 | A color scheme has all twelve slots; a font scheme has major and minor collections each with Latin, East Asian and complex-script entries (possibly empty typefaces). |
| INV-THM-3 | Each format scheme list has at least three entries. |
| INV-THM-4 | A color map maps every one of its twelve names to one of the twelve color-scheme slots. |

### 3.3 Model types (C# sketch)

```csharp
namespace PowerSharp.Themes;

public sealed class Theme : ModelNode
{
    public string Name { get; set; }                           // a:theme@name
    public ColorScheme Colors { get; }
    public FontScheme Fonts { get; }
    public FormatScheme Formats { get; }
    public ObjectDefaults ObjectDefaults { get; }
    public ExtraColorSchemeCollection ExtraColorSchemes { get; }
    public CustomColorCollection CustomColors { get; }
    public ThemeFamily? Family { get; set; }                   // thm15:themeFamily
    public Theme Clone();
    public void ApplyColorVariant(ExtraColorScheme variant);   // copies colors (and the variant's map to the master)
    public ThemeAccessibilityReport CheckAccessibility();      // contrast and distinguishability metrics
    public static Theme Load(Stream stream, ThemeLoadOptions? options = null); // .thmx, PPTX/POTX (first master), theme XML
    public void Save(Stream stream);                           // .thmx package
}

public enum ThemeColorSlot { Dark1, Light1, Dark2, Light2, Accent1, Accent2, Accent3, Accent4, Accent5, Accent6,
                             Hyperlink, FollowedHyperlink }

public sealed class ColorScheme : ModelNode
{
    public string Name { get; set; }
    public ColorSpec this[ThemeColorSlot slot] { get; set; }   // chapter 04 ColorSpec, usually srgbClr or sysClr
    public ColorSpec Dark1 { get; set; }  /* … one property per slot … */  public ColorSpec FollowedHyperlink { get; set; }
    public void CopyFrom(ColorScheme other);
}

public sealed class FontScheme : ModelNode
{
    public string Name { get; set; }
    public ThemeFontCollection Major { get; }                  // a:majorFont (headings)
    public ThemeFontCollection Minor { get; }                  // a:minorFont (body)
}
public sealed class ThemeFontCollection : ModelNode
{
    public ThemeFont Latin { get; set; }
    public ThemeFont EastAsian { get; set; }
    public ThemeFont ComplexScript { get; set; }
    public IReadOnlyList<ScriptFont> Scripts { get; }          // a:font@script@typeface, file order
    public void SetScriptFont(string script, string typeface); // ISO 15924 code, case-insensitive key
    public bool RemoveScriptFont(string script);
    public string? GetScriptFont(string script);
}
public readonly record struct ThemeFont(string Typeface, string? Panose = null, byte? PitchFamily = null, byte? Charset = null);
public readonly record struct ScriptFont(string Script, string Typeface);

public sealed class FormatScheme : ModelNode
{
    public string Name { get; set; }
    public IReadOnlyList<Fill> FillStyles { get; }             // chapter 10 Fill; at least 3
    public IReadOnlyList<LineProperties> LineStyles { get; }   // chapter 10 LineProperties; at least 3
    public IReadOnlyList<EffectStyle> EffectStyles { get; }    // at least 3
    public IReadOnlyList<Fill> BackgroundFillStyles { get; }   // at least 3
    public void SetFillStyle(int index, Fill fill);            // index 0-based; also Set…, Add… and Remove… for each list
}
public sealed record EffectStyle(EffectProperties? Effects, Scene3D? Scene, Shape3D? Shape3D);   // chapter 10 types

public sealed class ObjectDefaults { public ShapeDefaults? Shape { get; set; } public ShapeDefaults? Line { get; set; }
                                     public ShapeDefaults? Text { get; set; } }          // a:spDef, a:lnDef, a:txDef
public sealed class ShapeDefaults { /* spPr, bodyPr, lstStyle and style as chapter 09–11 types; transform ignored */ }

public sealed class ExtraColorScheme : ModelNode { public ColorScheme Colors { get; } public ColorMap? Map { get; }
                                                   public string Name => Colors.Name; }
public sealed class ExtraColorSchemeCollection : IReadOnlyList<ExtraColorScheme>
{ public ExtraColorScheme Add(ColorScheme colors, ColorMap? map = null); public bool Remove(ExtraColorScheme scheme);
  public ExtraColorScheme? FindByName(string name); }
public readonly record struct CustomColor(string? Name, ColorSpec Color);
public sealed class CustomColorCollection : IReadOnlyList<CustomColor> { public void Add(CustomColor c); public void RemoveAt(int i); }
public sealed record ThemeFamily(string Name, Guid Id, Guid VariantId);

public sealed class ThemeOverride : ModelNode                  // a:themeOverride
{
    public ColorScheme? Colors { get; set; }
    public FontScheme? Fonts { get; set; }
    public FormatScheme? Formats { get; set; }
    public bool IsEmpty { get; }
    public void InitializeFromInherited(ThemeComponents components); // copies the inherited components to start editing
    public void Clear();
}

public sealed class ColorMap                                   // p:clrMap, a:overrideClrMapping
{
    public ThemeColorSlot Background1 { get; set; }           // default Light1
    public ThemeColorSlot Text1 { get; set; }                 // default Dark1
    public ThemeColorSlot Background2 { get; set; }           // default Light2
    public ThemeColorSlot Text2 { get; set; }                 // default Dark2
    public ThemeColorSlot Accent1 { get; set; }               // … Accent6, Hyperlink, FollowedHyperlink default to themselves
    public ThemeColorSlot Map(SchemeColor mapped);            // bg1 … folHlink; dk1/lt1/dk2/lt2 map to themselves
    public static ColorMap Default { get; }                   // the defaults above
    public static ColorMap Inverted { get; }                  // bg1→dk1, tx1→lt1, bg2→dk2, tx2→lt2
}
// Pages (chapter 07): SlideMaster.ColorMap, NotesMaster.ColorMap, HandoutMaster.ColorMap (always present);
// Slide, SlideLayout and NotesSlide: ColorMap? ColorMapOverride (null = a:masterClrMapping) and ThemeOverride? ThemeOverride.

public sealed class ShapeStyleReference                        // p:style on shapes (chapter 09 property Shape.Style)
{
    public StyleMatrixReference Line { get; set; }            // a:lnRef
    public StyleMatrixReference Fill { get; set; }            // a:fillRef
    public StyleMatrixReference Effect { get; set; }          // a:effectRef
    public FontReference Font { get; set; }                   // a:fontRef
}
public readonly record struct StyleMatrixReference(int Index, ColorSpec? Color);
public readonly record struct FontReference(ThemeFontCollectionIndex Collection, ColorSpec? Color);
public enum ThemeFontCollectionIndex { None, Major, Minor }

public sealed class EffectiveTheme : IColorContext             // chapter 04 contract
{
    public Theme MasterTheme { get; }
    public ColorScheme Colors { get; }   public SourceLevel ColorsSource { get; }      // Slide, Layout or Master
    public FontScheme Fonts { get; }     public SourceLevel FontsSource { get; }
    public FormatScheme Formats { get; } public SourceLevel FormatsSource { get; }
    public ColorMap ColorMap { get; }    public SourceLevel ColorMapSource { get; }
    public EffectiveTheme WithPlaceholderColor(ColorSpec? placeholderColor);
    public ColorSpec? GetSchemeColor(SchemeColor slot);       // IColorContext
    public SystemColorPolicy SystemColors { get; }            // IColorContext
    public ColorF Resolve(ColorSpec spec);
    public ColorResolution Explain(ColorSpec spec);
    public EffectiveColorScheme GetColorScheme();             // twelve slots and eight mapped names as ColorF
    public string? ResolveTypeface(ThemeFontRef reference, string? script);  // +mj-lt … +mn-cs
    public Fill? GetFillStyle(int index, ColorSpec? placeholderColor);        // style matrix rules (section 6.4)
    public LineProperties? GetLineStyle(int index, ColorSpec? placeholderColor);
    public EffectStyle? GetEffectStyle(int index, ColorSpec? placeholderColor);
    public Fill? GetBackgroundStyle(int index, ColorSpec? placeholderColor);
}
// SlideBase.GetEffectiveTheme() (chapter 07) returns the EffectiveTheme of any page.

public static class BuiltInThemes
{
    public static Theme Default { get; }                       // "PowerSharp", authored by the PowerSharp team
    public static IReadOnlyList<string> Names { get; }
    public static Theme Get(string name);
}
```

## 4. Functional requirements

### 4.1 Theme model

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-THM-001 | `Theme` MUST expose name, color scheme, font scheme, format scheme, object defaults, extra color schemes, custom colors and theme family as in section 3.3. | P0 | M1 | U |
| FR-THM-002 | `Theme.Clone()` MUST deep-copy every component, including preserved content, so that the copy is independent. | P0 | M1 | U |
| FR-THM-003 | Masters MUST own their theme; when two masters relate to the same theme part, loading MUST give each its own copy and saving MUST write one theme part per master (INV-THM-1). | P0 | M1 | U, R |
| FR-THM-004 | Every theme component MUST keep unknown elements, attributes and extensions as preserved content at their anchors. | P0 | M1 | R |
| FR-THM-005 | `ThemeFamily` MUST round-trip `thm15:themeFamily@name@id@vid` and MUST be cleared to null when the theme is edited unless the caller sets it again. | P2 | M1 | R |

### 4.2 Color scheme

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-THM-020 | `ColorScheme` MUST expose a name and twelve slot colors addressable by property and by `ThemeColorSlot`. | P0 | M1 | U |
| FR-THM-021 | Slot colors MUST accept every `ColorSpec` model except `Scheme`; setting a scheme color MUST throw `ArgumentException` because slots cannot refer to slots. | P0 | M1 | U |
| FR-THM-022 | System-color slots MUST keep `lastClr` and resolve with chapter 04's `SystemColorPolicy` (default: prefer `lastClr`). | P0 | M1 | U |
| FR-THM-023 | `CopyFrom` MUST copy all twelve slots and the name. | P1 | M1 | U |
| FR-THM-024 | A color scheme missing slots on load MUST fill them from the default theme and report `PS0802`. | P1 | M1 | U |

### 4.3 Font scheme

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-THM-040 | `FontScheme` MUST expose a name and major and minor collections, each with Latin, East Asian and complex-script `ThemeFont` values and the per-script list. | P0 | M1 | U |
| FR-THM-041 | `ThemeFont` MUST keep typeface, PANOSE (10-byte hex string), pitch family and character set as written; empty typefaces MUST be allowed. | P0 | M1 | U, R |
| FR-THM-042 | Script fonts MUST be keyed by ISO 15924 code compared ignoring case, keep file order and spelling, and allow the Office pseudo-scripts `Viet` and `Uigh`; codes that are not four letters MUST be preserved with `PS0808`. | P0 | M1 | U |
| FR-THM-043 | `ResolveTypeface(reference, script)` MUST return, for `+mj-*` and `+mn-*`, the major or minor collection's Latin, East Asian or complex-script typeface, and when that typeface is empty and `script` is given, the collection's script font for `script` (section 6.5). | P0 | M1 | U |
| FR-THM-044 | Font schemes missing a major or minor Latin typeface MUST resolve it to the default theme's typeface and report `PS0805`. | P1 | M1 | U |

### 4.4 Format scheme

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-THM-060 | `FormatScheme` MUST expose the fill, line, effect and background-fill style lists using the chapter 10 types, with `Set`, `Add` and `Remove` per list. | P0 | M1 | U |
| FR-THM-061 | Each list MUST keep at least three entries (INV-THM-3); removing below three MUST throw `InvalidOperationException`, and lists read with fewer MUST be kept as read and report `PS0807`. | P0 | M1 | U |
| FR-THM-062 | `EffectStyle` MUST hold the effect list or effect DAG, the scene 3D and the shape 3D properties of `a:effectStyle`. | P0 | M1 | U |
| FR-THM-063 | Styles MUST keep `schemeClr val="phClr"` references unresolved in the model. | P0 | M1 | U |
| FR-THM-064 | Until E10's types are available, format-scheme entries MUST be held as preserved XML with typed access added by S08.04 without changing the API shape. | P0 | M1 | A |

### 4.5 Object defaults, extra color schemes, custom colors

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-THM-080 | `ObjectDefaults` MUST expose the shape, line and text defaults (`a:spDef`, `a:lnDef`, `a:txDef`) with their shape properties, body properties, list style and style reference; the transform inside a default MUST be preserved but ignored. | P1 | M1 | U, R |
| FR-THM-081 | Chapter 09's shape creation MUST be able to read the effective object defaults of a page through `EffectiveTheme.MasterTheme.ObjectDefaults`. | P1 | M1 | U |
| FR-THM-082 | `ExtraColorSchemes` MUST hold color variants, each a full color scheme with an optional color map, addable, removable and findable by name. | P1 | M1 | U |
| FR-THM-083 | `CustomColors` MUST keep the theme's custom color list (name optional) in order. | P2 | M1 | R |
| FR-THM-084 | `Theme.ApplyColorVariant(variant)` MUST copy the variant's colors into the color scheme and, when the variant has a map and the theme belongs to a master, set that master's color map. | P1 | M1 | U |

### 4.6 Theme assignment, overrides and the effective theme

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-THM-100 | Slide masters, the notes master and the handout master MUST each expose a settable `Theme`; setting it MUST store a clone owned by the master. | P0 | M1 | U |
| FR-THM-101 | Slides, layouts and notes slides MUST expose a nullable `ThemeOverride`; charts MUST expose one through chapter 16. | P0 | M1 | U |
| FR-THM-102 | `ThemeOverride` MUST allow each of colors, fonts and formats to be present or null independently; `IsEmpty` MUST be true when all are null and saving MUST then write no override part. | P0 | M1 | U, R |
| FR-THM-103 | `InitializeFromInherited` MUST copy the selected components from the page's inherited effective theme, and `Clear` MUST remove all components. | P1 | M1 | U |
| FR-THM-104 | `GetEffectiveTheme()` MUST compose the effective theme of any page with section 6.1, report the source level of each component, and cache the result per presentation version. | P0 | M1 | U |
| FR-THM-105 | Effective themes MUST implement chapter 04's `IColorContext`, so that `ColorResolver.Resolve` and `Explain` work with them unchanged. | P0 | M1 | U |
| FR-THM-106 | `EffectiveTheme.GetColorScheme()` MUST return the twelve slot colors and the eight mapped names resolved to `ColorF`. | P0 | M1 | U |
| FR-THM-107 | Enhancement: `EffectiveTheme.Explain(spec)` MUST report the color map lookup, the theme component and level that supplied the slot, the placeholder color in scope and every transform step, for diagnostics, the CLI and agents. | P1 | M1 | U |

### 4.7 Color maps and color resolution

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-THM-120 | `ColorMap` MUST hold twelve mappings with the defaults of section 3.3 and expose `Default` and `Inverted`. | P0 | M1 | U |
| FR-THM-121 | Masters MUST always have a color map; slides, layouts and notes slides MUST expose `ColorMapOverride`, null meaning `a:masterClrMapping`. | P0 | M1 | U |
| FR-THM-122 | The effective color map of a page MUST follow section 6.2 (slide override, then layout override, then master map). | P0 | M1 | U |
| FR-THM-123 | `GetSchemeColor(slot)` MUST map `bg1`, `tx1`, `bg2`, `tx2`, accents, `hlink` and `folHlink` through the effective color map, return `dk1`, `lt1`, `dk2` and `lt2` directly, and return the placeholder color in scope for `phClr`. | P0 | M1 | U |
| FR-THM-124 | When `phClr` is requested with no placeholder color in scope, resolution MUST use the effective `tx1` color and report `PS0809` once per page. | P1 | M1 | U |
| FR-THM-125 | A color map read with missing or invalid attributes MUST use the default mapping for those names and report `PS0803`. | P1 | M1 | U |
| FR-THM-126 | Notes pages MUST resolve colors with the notes master's theme and color map, and handout pages with the handout master's. | P0 | M3 | U |
| FR-THM-127 | Enhancement: `EffectiveTheme.NearestSlot(color)` MUST return the closest scheme name by CIEDE2000 and the distance (chapter 04 `ColorMetrics`), so tools can replace literal colors with theme references. | P1 | M1 | U |

### 4.8 Style matrix and theme font references

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-THM-140 | `ShapeStyleReference` MUST hold line, fill and effect `StyleMatrixReference` values and a `FontReference`, each with an optional color. | P0 | M1 | U |
| FR-THM-141 | `GetFillStyle(index, color)` MUST return no fill for 0, `FillStyles[index − 1]` for 1..999 and `BackgroundFillStyles[index − 1001]` for 1001 and above, with `phClr` bound to `color` (section 6.4). | P0 | M1 | U |
| FR-THM-142 | `GetLineStyle` and `GetEffectStyle` MUST return no line or no effect for 0 and the entry `index − 1` otherwise, with `phClr` bound to the reference color. | P0 | M1 | U |
| FR-THM-143 | Indexes beyond a list's length MUST resolve to the last entry of that list and report `PS0804`. | P1 | M1 | U |
| FR-THM-144 | `FontReference` MUST resolve to the major or minor collection (or none) for the shape's text default and MUST supply its color as the default text color (chapter 11 uses both). | P0 | M1 | U |
| FR-THM-145 | Background style references (`p:bgRef`, chapter 10 `BackgroundStyleReference`) MUST resolve with the fill rule of FR-THM-141. | P0 | M1 | U |
| FR-THM-146 | Theme font references MUST resolve through the effective font scheme of the page that the text is drawn on (section 6.5). | P0 | M1 | U |

### 4.9 Applying themes and designs

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-THM-160 | `Theme.Load(stream)` MUST read `.thmx` packages, theme XML, and PPTX/POTX/PPSX packages (theme of the first master), with the secure readers of chapter 06. | P1 | M1 | U |
| FR-THM-161 | `Theme.Save(stream)` MUST write a `.thmx` package that PowerPoint accepts as a theme. | P2 | M1 | M |
| FR-THM-162 | `Presentation.ApplyTheme(theme, masters)` MUST replace the theme of the given masters (default all) with clones, keep their layouts, shapes and color maps, and leave declared colors unchanged so that scheme references re-resolve. | P0 | M1 | U |
| FR-THM-163 | `Presentation.ApplyDesign(template, options)` MUST replace masters and layouts with the template's through the chapter 07 importer, rebinding each slide to the template layout with the same type and name, then the same type, then the first layout, keeping slide content. | P1 | M1 | U |
| FR-THM-164 | Applying a theme MUST NOT remove theme overrides unless `ApplyThemeOptions.ClearOverrides` is true. | P1 | M1 | U |
| FR-THM-165 | `SlideMaster.ApplyExternalTheme(path or stream)` MUST be the combination of `Theme.Load` and `ApplyTheme` for that master. | P1 | M1 | U |

### 4.10 Default themes

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-THM-180 | The default themes MUST be authored by the PowerSharp team from scratch; no color, font or format values may be copied from Office themes or third-party themes. | P0 | M1 | M |
| FR-THM-181 | `BuiltInThemes.Default` (name "PowerSharp") MUST have dk1/lt1 contrast ≥ 7:1, dk2/lt2 contrast ≥ 4.5:1, every accent ≥ 3:1 against lt1, and pairwise CIEDE2000 distance ≥ 15 between accents. | P0 | M1 | U |
| FR-THM-182 | The default theme MUST include a dark color variant in `ExtraColorSchemes` with an inverted color map, meeting the same contrast thresholds against dk1. | P1 | M1 | U |
| FR-THM-183 | The default font scheme MUST name major and minor Latin typefaces and script fonts for at least Jpan, Hang, Hans, Hant, Arab, Hebr, Thai and Deva, chosen by the team (open question 4). | P0 | M1 | U |
| FR-THM-184 | The default format scheme MUST provide three entries per list with subtle, intense and moderate variants that use `phClr`, so that style references produce theme-colored shapes. | P0 | M1 | U |
| FR-THM-185 | Built-in themes MUST be embedded resources loaded through the same theme reader as files. | P0 | M1 | U |

### 4.11 API shape

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| IR-THM-001 | Theme types MUST be sealed classes in `PowerSharp.Themes`; there MUST be no theme manager objects: themes are properties of pages and `GetEffectiveTheme()` (section 11 maps the inventoried managers). | P0 | M1 | A |
| IR-THM-002 | `ThemeFont`, `ScriptFont`, `CustomColor`, `StyleMatrixReference` and `FontReference` MUST be readonly record structs; `EffectStyle` and `ThemeFamily` MUST be sealed records. | P0 | M1 | A |
| IR-THM-003 | Effective theme results MUST be immutable snapshots; mutating them MUST be impossible through the public API (01 §6.3). | P0 | M1 | A |

## 5. Serialization mapping

Part names, content types and relationships of theme and theme-override parts are in [21](21-pptx-io.md); colors inside every element below use the color mapping of [04](04-core-primitives.md); fills, lines and effects use [10](10-fill-line-effects-3d.md). PPT and ODP mappings of themes are in [22](22-ppt-binary-io.md) and [23](23-odp-io.md).

### 5.1 Theme part

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-THM-001 | `Theme` MUST map to `a:theme@name` with children in order `a:themeElements`, `a:objectDefaults`, `a:extraClrSchemeLst`, `a:custClrLst`, `a:extLst`; writers MUST always write `a:objectDefaults` and `a:extraClrSchemeLst`, empty when there is no content, as PowerPoint does. | P0 | M1 | R |
| SR-THM-002 | `ColorScheme` MUST map to `a:clrScheme@name` with children `a:dk1`, `a:lt1`, `a:dk2`, `a:lt2`, `a:accent1`..`a:accent6`, `a:hlink`, `a:folHlink` in this order, each holding one color choice element. | P0 | M1 | R |
| SR-THM-003 | `FontScheme` MUST map to `a:fontScheme@name` with `a:majorFont` and `a:minorFont`, each holding `a:latin`, `a:ea`, `a:cs` (`@typeface@panose@pitchFamily@charset`), then `a:font@script@typeface` entries in order, then `a:extLst`. | P0 | M1 | R |
| SR-THM-004 | `FormatScheme` MUST map to `a:fmtScheme@name` with `a:fillStyleLst` (fill elements), `a:lnStyleLst` (`a:ln`), `a:effectStyleLst` (`a:effectStyle` with an effect list or DAG, `a:scene3d`, `a:sp3d`) and `a:bgFillStyleLst` (fill elements), in this order. | P0 | M1 | R |
| SR-THM-005 | `ObjectDefaults` MUST map to `a:spDef`, `a:lnDef` and `a:txDef` (`a:spPr`, `a:bodyPr`, `a:lstStyle`, `a:style`, `a:extLst`). | P1 | M1 | R |
| SR-THM-006 | `ExtraColorSchemes` MUST map to `a:extraClrSchemeLst/a:extraClrScheme` with `a:clrScheme` and an optional `a:clrMap`. | P1 | M1 | R |
| SR-THM-007 | `CustomColors` MUST map to `a:custClrLst/a:custClr@name` with one color choice element each. | P2 | M1 | R |
| SR-THM-008 | `ThemeFamily` MUST map to `thm15:themeFamily@name@id@vid` in the theme's extension list, using the ext URI recorded in the chapter 21 extension table (observed in PowerPoint files; [MS-ODRAWXML] publishes the namespace only). | P2 | M1 | R |
| SR-THM-009 | `a:themeElements/a:extLst` and unknown children of every theme element MUST be preserved at their anchors. | P0 | M1 | R |

### 5.2 Theme override part

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-THM-020 | `ThemeOverride` MUST map to `a:themeOverride` with optional `a:clrScheme`, `a:fontScheme` and `a:fmtScheme` children in this order. | P0 | M1 | R |
| SR-THM-021 | An override part that fails to parse MUST be preserved as an unchanged part and ignored for resolution, with `PS0806`. | P1 | M1 | R |

### 5.3 Color maps

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-THM-030 | Master, notes-master and handout-master `ColorMap` MUST map to `p:clrMap@bg1@tx1@bg2@tx2@accent1@accent2@accent3@accent4@accent5@accent6@hlink@folHlink` with `ST_ColorSchemeIndex` tokens `dk1`, `lt1`, `dk2`, `lt2`, `accent1`..`accent6`, `hlink`, `folHlink`. | P0 | M1 | R |
| SR-THM-031 | `ColorMapOverride` MUST map to `p:clrMapOvr` holding `a:masterClrMapping` (null) or `a:overrideClrMapping` with the twelve attributes. | P0 | M1 | R |
| SR-THM-032 | Writers MUST write `p:clrMapOvr` with `a:masterClrMapping` on every slide, layout and notes slide whose override is null, as PowerPoint does. | P1 | M1 | R |
| SR-THM-033 | `a:extraClrScheme/a:clrMap` MUST use the same attribute mapping as `p:clrMap`. | P1 | M1 | R |

### 5.4 Style references and theme fonts

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-THM-040 | `ShapeStyleReference` MUST map to `p:style` with `a:lnRef@idx`, `a:fillRef@idx`, `a:effectRef@idx` and `a:fontRef@idx` in this order, each with an optional color choice child. | P0 | M1 | R |
| SR-THM-041 | `FontReference.Collection` MUST map `a:fontRef@idx` tokens `major`, `minor` and `none`. | P0 | M1 | R |
| SR-THM-042 | Matrix indexes MUST be read as unsigned integers; a fill index of 1000 MUST resolve as no fill with `PS0804`. | P1 | M1 | U |
| SR-THM-043 | Theme font tokens `+mj-lt`, `+mn-lt`, `+mj-ea`, `+mn-ea`, `+mj-cs` and `+mn-cs` in `@typeface` MUST be compared ordinally and kept as written. | P0 | M1 | R |

### 5.5 Theme files

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-THM-050 | `.thmx` files MUST be read as OPC packages whose main part is a theme manager part (`a:themeManager`) relating to a theme part, or directly a theme part; PPTX-family packages MUST yield the first slide master's theme. | P1 | M1 | U |
| SR-THM-051 | `Theme.Save` MUST write a package with the theme manager part as main part, the theme part related from it, and no thumbnail unless a thumbnail service is supplied (chapter 21 thumbnail rules). | P2 | M1 | R |

## 6. Behaviour and algorithms

### 6.1 Effective theme composition

For a page P, let M be its master (a slide's layout's master; a layout's master; a notes slide's notes master; masters are their own). For each component C in {colors, fonts, formats}, independently:

1. If P is a slide and its theme override has C, use it (level `Slide`).
2. Else, if P is a slide or a layout and the layout's theme override has C, use it (level `Layout`).
3. Else, if P is a notes slide and its theme override has C, use it (level `Slide`).
4. Else use C of M's theme (level `Master`).

Step 2 for slides is the proposed default of open question 1, confirmed by TR-THM-006.

### 6.2 Effective color map

1. Slide: `Slide.ColorMapOverride ?? Layout.ColorMapOverride ?? Master.ColorMap`.
2. Layout: `Layout.ColorMapOverride ?? Master.ColorMap`.
3. Notes slide: `NotesSlide.ColorMapOverride ?? NotesMaster.ColorMap`.
4. Masters, the notes master and the handout master use their own map.

Master and layout shapes drawn on a slide use the slide's effective map and theme (RR-THM-001).

### 6.3 Color resolution

The effective theme is chapter 04's `IColorContext`; `ColorResolver` applies it:

1. `schemeClr` names `bg1`, `tx1`, `bg2`, `tx2`, `accent1`..`accent6`, `hlink`, `folHlink` map through the effective color map to a slot; `dk1`, `lt1`, `dk2`, `lt2` are slots already.
2. The slot's `ColorSpec` comes from the effective color scheme.
3. `phClr` returns the placeholder color in scope. Scope is set by `WithPlaceholderColor` from the style reference color (line, fill, effect, background) or the font reference color (text). The placeholder color itself resolves with steps 1–2; a `phClr` inside it resolves as `tx1` (`PS0809`).
4. Transforms apply as chapter 04 specifies (slot color's own transforms first, then the referencing element's).
5. System colors follow `SystemColors` (prefer `lastClr`).

### 6.4 Style matrix indexes

| Reference | Index 0 | Index n ≥ 1 |
|---|---|---|
| `a:fillRef`, `p:bgRef` | No fill | n ≤ 999: `FillStyles[n − 1]`; n = 1000: no fill with `PS0804`; n ≥ 1001: `BackgroundFillStyles[n − 1001]` |
| `a:lnRef` | No line | `LineStyles[n − 1]` |
| `a:effectRef` | No effect | `EffectStyles[n − 1]` |

Indexes past the end of a list resolve to its last entry with `PS0804` (open question 2). The returned style is the model value; callers resolve its colors through `WithPlaceholderColor(reference.Color)`, so `phClr` binds without copying the style.

### 6.5 Theme font resolution

1. `+mj-lt` and `+mn-lt` return the major or minor Latin typeface.
2. `+mj-ea`, `+mn-ea`, `+mj-cs` and `+mn-cs` return the major or minor East Asian or complex-script typeface when it is not empty.
3. Otherwise, when the caller passes the script of the text (determined by chapter 12, FR-LYT-062), the collection's script font for that ISO 15924 code is returned.
4. Otherwise the result is null and chapter 12 falls back.
5. The font scheme is the one of the effective theme of the page the text is drawn on; text in master and layout shapes drawn on a slide uses the slide's effective theme.

### 6.6 Applying a theme

1. Clone the theme; set each target master's `Theme`; when `ApplyThemeOptions.Variant` is given, apply it (FR-THM-084).
2. Keep layouts, shapes, color maps and declared colors; scheme references re-resolve because the version changes.
3. Clear theme overrides on dependent pages only when `ClearOverrides` is true.
4. The notes and handout masters are changed only when listed explicitly.

### 6.7 Applying a design

1. Import the template's masters with their layouts and themes through the chapter 07 importer (`KeepSourceFormatting` for masters).
2. For each slide, pick the imported layout with the same type and name, else the same type, else the first layout, and call `ApplyLayout` (chapter 07 §6.3).
3. Remove the old masters that no slide uses and whose `Preserve` is false.
4. Copy the template's slide size only when `ApplyDesignOptions.UseTemplateSlideSize` is true, scaling with chapter 07 §6.4.

## 7. Rendering rules

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| RR-THM-001 | Scene construction MUST resolve every color on a page with that page's effective theme and color map, including master and layout shapes drawn on a slide. | P0 | M2 | V |
| RR-THM-002 | Fills, lines and effects taken from the style matrix MUST be drawn with `phClr` bound to the reference color. | P0 | M2 | V |
| RR-THM-003 | Backgrounds with `p:bgRef` MUST draw the background style selected by FR-THM-145 with the reference color. | P0 | M2 | V |
| RR-THM-004 | Text without a declared color MUST use the `fontRef` color of its shape's style when the chapter 11 chain reaches the style level. | P0 | M2 | V |
| RR-THM-005 | Theme font references MUST be resolved with section 6.5 before chapter 12 font matching and fallback. | P0 | M2 | V |
| RR-THM-006 | Charts MUST resolve colors with their own theme override when present, otherwise with the effective theme of the page holding them. | P1 | M4 | V |
| RR-THM-007 | Notes pages and handouts MUST use the notes master's and the handout master's themes and maps. | P0 | M3 | V |

## 8. Errors, limits and security

### 8.1 Diagnostics

| Code | Name | Severity | When |
|---|---|---|---|
| PS0801 | ThemeMissing | warning | A master had no theme part; the default theme was used |
| PS0802 | ColorSchemeIncomplete | warning | Color slots were missing and filled from the default theme |
| PS0803 | ColorMapRepaired | warning | Color-map attributes were missing or invalid; defaults were used |
| PS0804 | StyleIndexOutOfRange | warning | A style matrix index was undefined or past the end of its list |
| PS0805 | FontSchemeIncomplete | warning | A major or minor Latin typeface was missing |
| PS0806 | ThemeOverrideIgnored | warning | A theme override part could not be parsed and was preserved unused |
| PS0807 | FormatSchemeShortList | warning | A format-scheme list had fewer than three entries |
| PS0808 | ScriptCodeInvalid | info | A script font used a code that is not a four-letter ISO 15924 code |
| PS0809 | PlaceholderColorMissing | info | `phClr` was resolved without a placeholder color in scope |
| PS0810 | ThemeShared | info | One theme part was related from several masters and was split |

With `RepairPolicy.Strict` (chapter 07), PS0801–PS0807 become `CorruptDocumentException`.

### 8.2 Limits

| Limit | Default |
|---|---|
| `MaxScriptFontsPerCollection` | 512 |
| `MaxFormatStylesPerList` | 1000 |
| `MaxExtraColorSchemes` | 256 |
| `MaxCustomColors` | 1024 |

Limits are registered with chapter 05; exceeding one throws `ResourceLimitExceededException`.

### 8.3 Security

Theme files and template packages passed to `Theme.Load` and `ApplyDesign` are untrusted input: they go through the chapter 06 secure package and XML readers, the chapter 05 limits and the chapter 21 reader with its repair catalog.

## 9. Non-functional requirements

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| NFR-THM-001 | `GetEffectiveTheme()` MUST return a cached snapshot in under 1 µs and compose a new one in under 50 µs. | P1 | M1 | B |
| NFR-THM-002 | Resolving 100000 scheme colors with two transforms each MUST take under 20 ms. | P1 | M1 | B |
| NFR-THM-003 | Parsing a 40 KB theme part MUST take under 2 ms and allocate under 256 KB. | P2 | M1 | B |
| NFR-THM-004 | `ApplyTheme` on a 500-slide deck MUST take under 20 ms because no shape is rewritten. | P1 | M1 | B |

## 10. Test and acceptance

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| TR-THM-001 | Every requirement in sections 4, 5, 7 and 12 MUST be cited by at least one test. | P0 | M1 | U |
| TR-THM-002 | Theme fixtures authored by the team in PowerPoint and LibreOffice (all components, variants, custom colors, family, overrides) MUST round-trip without semantic diff. | P0 | M1 | R |
| TR-THM-003 | Swatch decks covering every slot, mapped name, inverted maps, overrides and every color transform MUST render within CIEDE2000 1.0 of PowerPoint's renders per swatch. | P0 | M2 | V |
| TR-THM-004 | Style-matrix fixtures with indexes 0..3, 1001..1003, 1000 and out-of-range values, with and without reference colors, MUST match PowerPoint renders (SSIM ≥ 0.98). | P0 | M2 | V |
| TR-THM-005 | Theme-font fixtures in Latin, Japanese, Korean, Simplified and Traditional Chinese, Arabic, Hebrew, Thai and Vietnamese text with empty East Asian and complex-script slots MUST resolve the typefaces PowerPoint uses (recorded from PowerPoint's PDF export on the Windows runner). | P0 | M2 | U, M |
| TR-THM-006 | Inheritance fixtures MUST establish whether slides inherit layout theme overrides and color-map overrides; the result MUST be recorded in sections 6.1 and 6.2 before E08 closes. | P0 | M1 | V |
| TR-THM-007 | The default themes MUST pass the thresholds of FR-THM-181 and FR-THM-182 in a unit test, validate against the schemas and open in PowerPoint without repair. | P0 | M1 | U, C, M |
| TR-THM-008 | `ApplyTheme` and `ApplyDesign` results MUST match PowerPoint's Design-tab results on the fixture decks (SSIM ≥ 0.97). | P1 | M2 | V |
| TR-THM-009 | The theme and theme-override readers MUST be fuzzed with the chapter 36 harness with no crash or unbounded resource use. | P1 | M1 | F |

Epic exit: TR-THM-001..009 pass and every type in section 11 is mapped.

## 11. Feature coverage matrix

| Aspose.Slides type | PowerSharp equivalent | Requirements | Pri | Notes |
|---|---|---|---|---|
| `Theme.Theme`, `Theme.ITheme` | `Theme` | FR-THM-001..005 | P0 | |
| `Theme.MasterTheme`, `Theme.IMasterTheme` | `Theme` owned by a master (`SlideMaster.Theme`), with `ExtraColorSchemes` and `Name` | FR-THM-003, FR-THM-100 | P0 | |
| `Theme.OverrideTheme`, `Theme.IOverrideTheme` | `ThemeOverride` | FR-THM-101..103 | P0 | Init methods → `InitializeFromInherited` |
| `Theme.IThemeEffectiveData` | `EffectiveTheme` | FR-THM-104..107 | P0 | |
| `Theme.ColorScheme`, `Theme.IColorScheme` | `ColorScheme` | FR-THM-020..024 | P0 | |
| `Theme.IColorSchemeEffectiveData` | `EffectiveTheme.GetColorScheme()` (`EffectiveColorScheme`) | FR-THM-106 | P0 | |
| `ColorSchemeIndex` | `ThemeColorSlot` | FR-THM-020, SR-THM-030 | P0 | |
| `Theme.FontScheme`, `Theme.IFontScheme` | `FontScheme`, `ThemeFontCollection` | FR-THM-040..044 | P0 | Collection types of chapter 12 are not reused |
| `Theme.IFontSchemeEffectiveData` | `EffectiveTheme.Fonts`, `ResolveTypeface` | FR-THM-043, FR-THM-146 | P0 | |
| `Theme.FormatScheme`, `Theme.IFormatScheme` | `FormatScheme` | FR-THM-060..064 | P0 | |
| `Theme.IFormatSchemeEffectiveData` | `EffectiveTheme.GetFillStyle`, `GetLineStyle`, `GetEffectStyle`, `GetBackgroundStyle` | FR-THM-141..143 | P0 | |
| `Theme.FillFormatCollection`, `Theme.IFillFormatCollection` | `FormatScheme.FillStyles`, `BackgroundFillStyles` | FR-THM-060, FR-THM-061 | P0 | |
| `Theme.IFillFormatCollectionEffectiveData` | `EffectiveTheme.GetFillStyle`, `GetBackgroundStyle` | FR-THM-141, FR-THM-145 | P0 | |
| `Theme.LineFormatCollection`, `Theme.ILineFormatCollection` | `FormatScheme.LineStyles` | FR-THM-060 | P0 | |
| `Theme.ILineFormatCollectionEffectiveData` | `EffectiveTheme.GetLineStyle` | FR-THM-142 | P0 | |
| `Theme.EffectStyle`, `Theme.IEffectStyle` | `EffectStyle` | FR-THM-062 | P0 | |
| `Theme.EffectStyleCollection`, `Theme.IEffectStyleCollection` | `FormatScheme.EffectStyles` | FR-THM-060 | P0 | |
| `Theme.IEffectStyleEffectiveData`, `Theme.IEffectStyleCollectionEffectiveData` | `EffectiveTheme.GetEffectStyle` | FR-THM-142 | P0 | |
| `Theme.ExtraColorScheme`, `Theme.IExtraColorScheme` | `ExtraColorScheme` | FR-THM-082, FR-THM-084 | P1 | |
| `Theme.ExtraColorSchemeCollection`, `Theme.IExtraColorSchemeCollection` | `ExtraColorSchemeCollection` | FR-THM-082 | P1 | |
| `Theme.BaseThemeManager`, `Theme.IThemeManager` | `Theme` properties on masters and `GetEffectiveTheme()` on pages | IR-THM-001, FR-THM-104 | P0 | No manager objects |
| `Theme.MasterThemeManager`, `Theme.IMasterThemeManager` | `SlideMaster.Theme`, `NotesMaster.Theme`, `HandoutMaster.Theme`, `Presentation.ApplyTheme` | FR-THM-100, FR-THM-162 | P0 | Master-level override flag → assigning a different theme |
| `Theme.BaseOverrideThemeManager`, `Theme.IOverrideThemeManager` | `ThemeOverride` properties on pages | FR-THM-101 | P0 | Applying an extra color scheme → `ApplyColorVariant` or an override's colors |
| `Theme.SlideThemeManager` | `Slide.ThemeOverride` | FR-THM-101 | P0 | |
| `Theme.LayoutSlideThemeManager` | `SlideLayout.ThemeOverride` | FR-THM-101 | P1 | |
| `Theme.NotesSlideThemeManager` | `NotesSlide.ThemeOverride` | FR-THM-101 | P1 | |
| `Theme.ChartThemeManager` | Chart `ThemeOverride` (chart part mapping in chapter 16) | FR-THM-101, RR-THM-006 | P1 | |
| `Theme.IThemeable`, `Theme.IMasterThemeable`, `Theme.IOverrideThemeable` | `SlideBase.GetEffectiveTheme()` | FR-THM-104 | P0 | |
| `ShapeStyle`, `IShapeStyle` | `ShapeStyleReference` (chapter 09 `Shape.Style`) | FR-THM-140..144 | P0 | |
| `FontCollectionIndex` | `ThemeFontCollectionIndex` | FR-THM-144, SR-THM-041 | P0 | |

## 12. AI surface

### 12.1 DeckView and TemplateView fields

| Detail level | Fields contributed by this chapter |
|---|---|
| `Outline` | The deck's `themes` with their names, when a theme was renamed or there are several masters |
| `Style` | Per master: `theme.colors` {slot: hex}, `theme.mapped` {bg1, tx1, bg2, tx2: slot}, `theme.fonts` {major, minor: {latin, eastAsian, complexScript}}; per element effective colors as {slot name or null, hex} (chapter 38) and style references {line, fill, effect: index; font: collection} |
| `Full` | Format scheme summary (per list: fill kinds, line widths and dashes, effect kinds), extra color scheme names, custom colors, theme family, per page `themeOverride` {colors, fonts, formats present} and `colorMapOverride` |

`TemplateView` (38 §5.2) takes the theme colors (slot names and hex) and fonts of each master from this chapter.

### 12.2 Operations

Color parameters use the chapter 04 color literal syntax. Targets default to all masters when omitted.

| Operation | Parameters | Validation and errors |
|---|---|---|
| `applyTheme` | `theme` = {builtIn: name}, {blob} or {deck: handle}; `masters?` refs; `variant?` name; `clearOverrides?` (false) | Source not a theme or deck (PSA0801); unknown built-in name, hint lists names (PSA0802) |
| `applyDesign` | `template` = {blob} or {deck: handle}; `useTemplateSlideSize?` (false) | PSA0801 |
| `setThemeColors` | `master?`; `colors` {dark1 … followedHyperlink: color}; `name?` | Invalid literal or scheme reference (PSA0803) |
| `setThemeFonts` | `master?`; `major?`, `minor?` {latin, eastAsian, complexScript, scripts {code: typeface or null}}; `name?` | Script code not four letters (PSA0804) |
| `setThemeFormatStyle` | `master?`; `list` = fill, line, effect, backgroundFill; `index` 1..n; `value` (chapter 10 fill, line or effect schema) | Index outside the list (PSA0805) |
| `applyColorVariant` | `master?`; `variant` = name or index | Unknown variant (PSA0806) |
| `setColorMap` | `target` (master, slide, layout or notes ref); `map` = "default", "inverted", "master" (remove override) or {bg1: slot …} | "master" on a master, or a mapping missing names (PSA0807) |
| `setThemeOverride`, `clearThemeOverride` | `target` (slide, layout or notes ref); `colors?`, `fonts?` (same shapes as above, or "inherit") | Target kind not allowed (PSA0808) |
| `setShapeStyle` | `shape` ref; `line?`, `fill?`, `effect?` {index, color?}; `font?` {collection: major, minor or none; color?}; or null to remove | Index past the list, hint gives list sizes (PSA0809); shape kind without a style (PSA0810) |
| `renameTheme` | `master`, `name` | Schema only |
| `convertColorsToTheme` | `scope` refs; `maxDeltaE` 0..10 (default 2) | PSA3806 |

### 12.3 Lint rules

| Rule | Severity | Checks | Suggested fix |
|---|---|---|---|
| PSL0801 | warning | Effective theme pairs tx1/bg1 and tx2/bg2 below 4.5:1 contrast (WCAG 1.4.3) | `setThemeColors` with colors adjusted by chapter 04 `AdjustForContrast` |
| PSL0802 | info | Accent colors closer than CIEDE2000 10 (configurable) to each other | None |
| PSL0803 | warning | Text in a script whose effective theme font is empty and has no script entry (script from the chapter 11 UCD tables) | `setThemeFonts` adding a script font from `FontOptions` defaults |
| PSL0804 | info | Literal colors within CIEDE2000 2 of a theme color | `convertColorsToTheme` |
| PSL0805 | info | Slides use masters with more than one distinct theme | `applyTheme` with the most used theme |
| PSL0806 | info | Theme overrides on slides or layouts | `clearThemeOverride` |

### 12.4 Requirements

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-THM-200 | `Describe` MUST emit the fields of section 12.1 at the stated levels. | P0 | M1 | U |
| FR-THM-201 | Every operation of section 12.2 MUST have a schema, validator and applier on the shared engine with the listed errors. | P0 | M1 | U |
| FR-THM-202 | Lint rules PSL0801–PSL0806 MUST run in the core package with configurable thresholds and fixes that clear or reduce their findings. | P1 | M1 | U |
| FR-THM-203 | Enhancement: `convertColorsToTheme` MUST replace literal colors within `maxDeltaE` of a theme color by scheme references with the transforms that reproduce the literal value within 0.5 CIEDE2000, so that decks become re-themable. | P1 | M1 | U |
| FR-THM-204 | `TemplateView` MUST include the theme colors and fonts of each master. | P0 | M2 | U |

## 13. Open questions

1. Do slides inherit theme overrides and color-map overrides from their layout? Proposed: yes (sections 6.1, 6.2). Decides: E08 with TR-THM-006.
2. Style indexes past the end of a list: answered, the last entry (PowerPoint 16.0 build 20625, T08.12.02; fill, line, effect and background lists; 1000 in a fill reference stays no fill, 1000 in a line or effect reference is past the end).
3. `phClr` with no placeholder color in scope: in a style that a reference without a color takes, black (PowerPoint 16.0 build 20625, T08.12.02; the first dark color of the fixture theme is not black). `phClr` outside a style reference is not measured and stays `tx1` (FR-THM-124).
4. Default theme typefaces. Proposed: "Arial" for major and minor Latin (widely installed, metric-compatible open alternatives exist) and team-chosen script fonts per script. Decides: owner. Tracked as D-027.
5. Unify `ThemeFont` with chapter 11's `TextFont` (both `CT_TextFont`). Proposed: keep separate types until API review. Decides: API review.
6. Built-in themes for 1.0. Proposed: "PowerSharp" with a light and a dark variant; more themes are M6 content work. Decides: owner. Tracked as D-028.
7. Theme model, found by T08.01.01. The chapter gives no default colours or name for a new ColorScheme or Theme, yet INV-THM-2 needs all 12 slots filled; a neutral placeholder palette (dk1 and lt1 as windowText and window system colours, the rest sRGB) and empty names are used until S08.07 supplies BuiltInThemes.Default. The §3.3 sketch lists only CopyFrom on ColorScheme, but the Done-when needs a deep Clone, so a public Clone is added. CopyFrom copies only the name and slots, as FR-THM-023 says, not preserved content.
8. Font and format schemes, found by T08.01.02 and T08.01.03. With no line or effect model types yet, all four format-scheme lists hold preserved entries per FR-THM-064 until S08.04 changes the entry type. ExtraColorScheme has no Map until ColorMap (T08.02.01), and ObjectDefaults holds preserved payloads until ShapeDefaults (T08.05.01). Adding a colour variant stores a clone. ThemeFont's charset and pitch family are unsigned bytes holding the file's signed bits. Duplicate script codes from a file are all kept. Relationship ids inside style-list entries, such as a blip fill's r:embed, are not rewritten on clone or import; the theme writer and importer must handle them.
9. Theme ownership, found by T08.01.04. A slide has no layout binding yet (T07.09.01), so InitializeFromInherited on a slide's override throws until FindInherited gains that case. It also throws for a detached override, a layout without a master and a notes slide without a notes master; the spec does not say. Override components follow the attach-or-throw rule rather than being cloned on assignment, since FR-THM-100 asks for clones only for master themes. Loading separate master copies and skipping empty override parts belong to T08.01.05 and T08.01.06.
10. Theme part reader, found by T08.01.05. Chapter 08 has no diagnostic for a missing a:fmtScheme, and does not say how unknown attributes on elements without a model node (themeElements, the style lists, colour slots, fonts, custClr) are kept; they are dropped. A missing colour slot keeps the neutral palette until the default theme of S08.07 exists. charset and pitchFamily accept -128 to 255. A custom colour without a colour is dropped with PS0410. The reader keeps its own extension row for the theme family. Loading through the PPTX reader is T08.01.07.
11. Theme part writer, found by T08.01.06. Root attributes in an ignorable namespace are stored before other unknown attributes and so change order on a round trip. Preserved fragments keep redundant xmlns:a declarations. A system colour read without lastClr gains one under SR-CORE-004. The spec is silent on whether a:theme@name and a:fmtScheme@name are always written; both are, empty when unset. The writer does not report which relationship ids the part references, which T08.01.07 may need to drop unreferenced relationships.
12. Theme override parts, found by T08.01.07. No whole-package load or save calls these components yet; the orchestrator must bind masters, read overrides per page, treat read and unusable theme parts as modelled, plan themes in master order, pass the planned part to the master mappers and remap ids on renames. An override whose only content is preserved XML counts as empty under FR-THM-102 and writes no part, so that content is lost. A page's second themeOverride relationship is not modelled. A shared theme part is read once per master, so its reader diagnostics may repeat. Spec 21 does not say how PS0806 and PS0810 interact with the repair policy; PS0801 to PS0807 throw under Strict and PS0810 is information.
13. Effective theme, found by T08.02.01 to T08.02.07 and T08.01.09. Open question 1 is answered by PowerPoint 16.0: a slide inherits the theme and the color map override of its layout, even when it has a:masterClrMapping itself, and its own override wins; sections 6.1 and 6.2 do not say so yet. Question 8 is settled for pictures; other internal relationships of a theme are not carried to a new owner. Explain returns ThemeColorExplanation, because FR-THM-107 asks for more than ColorResolution holds. FR-THM-106 speaks of eight mapped names, but all names of SchemeColor are exposed. A page without a master gets the theme of a new master.
14. Style references, found by T08.03.01 to T08.03.05. The getters for the style matrix return StyleMatrixEntry, the kept entry with its color context, instead of typed fills, lines and effects, because the lists of the theme are untyped until S08.04, which has to change these signatures. PictureFrame has a Style as well, because p:pic allows p:style. Unknown attributes of the four reference elements are not kept in place, and an idx above the largest int is clamped. Style references in DeckView and setShapeStyle (FR-THM-200, FR-THM-201) do not exist yet.
15. Format scheme, found by T08.04.01 to T08.04.05. The placeholderColor argument of the four getters does not change the value they return; callers bind it with WithPlaceholderColor (section 6.4). A picture fill of a theme can only be set with an image of the presentation that owns the theme. A new picture renumbers the relationship identifiers of the theme part, so r:embed of other entries changes although their content does not. Entries are parsed on first use, so warnings of their readers are not among the diagnostics of the load.
16. Themes, found by T08.05.01 to T08.06.04. A change inside the object defaults does not clear Theme.Family (FR-THM-005). ApplyExternalTheme takes no load options. NFR-THM-004 is not measured, and it is not checked what the reader loses in alternate content of theme entries. The look of the default theme and template waits for the review of the owner (docs/design/default-theme.md and default-template.md, D-027, D-028).

