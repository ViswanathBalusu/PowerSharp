# The sources of the effect presets

The catalog of `EffectPresets` comes from the XML files in `src/PowerSharp/Animation/Presets` (spec 20 sections 3.6 and 6.4, T20.10.01). Each file has the presets of one class. After a change, run

```bash
dotnet run tools/PresetCompiler/PresetCompiler.cs
```

It checks the files against `presets.xsd` and the rules below, and writes `EffectPresets.g.cs`, which is committed. With `-- --check` it writes nothing and fails when the committed file is out of date; `PresetCompilerTests` does the same, so a build of the repository cannot pass with an old catalog. Raise `catalogVersion` in every file when presets or their values change.

## Presets

```xml
<presets xmlns="https://powersharp.dev/schemas/effect-presets" class="entr" catalogVersion="2"
         application="PowerPoint 16.0 build 20625" date="2026-12-22" author="PowerSharp team">
  <preset id="22" type="Wipe" name="wipe" displayName="Wipe" defaultSubtype="4" defaultDuration="500">
    <subtype id="8" name="Left" source="animations-entrance/wipe-left"><let name="filter" value="wipe(left)"/></subtype>
    ...
    <template>
      <set attr="style.visibility" to="visible" dur="1" delay="0" fill="hold"/>
      <animEffect transition="in" filter="{filter}" dur="{dur}"/>
    </template>
  </preset>
</presets>
```

| Attribute | Meaning |
|---|---|
| `class` | The value of `presetClass`: `entr`, `exit`, `emph`, `path`, `mediacall` or `verb` |
| `application`, `date`, `author` | Who made the decks of the file, when and with what ([preset-capture.md](preset-capture.md)) |
| `id`, `defaultSubtype` | `presetID`, and the `presetSubtype` that the application takes without a choice |
| `type` | The members of `EffectType` that stand for the preset |
| `name`, `displayName`, `aliases` | The name for `FindByName`, the one for people, and other names |
| `defaultDuration` | Milliseconds, or `indefinite`; left out when it is not known |
| `color`, `angle`, `amount`, `path` | The defaults of what one can choose: a color of the scheme, degrees, percent, a motion path |
| `source` | The deck of the corpus group `team-authored` and the name of the slide, or the section of a specification. A subtype has its own, or that of its preset |

A `subtype` has the number, the member of `EffectSubtype` and the values of its variables (`let`). `template="false"` says that no deck shows how the application writes it: the catalog then gives the name, and nobody can create the effect. A preset without a `template` is one that the catalog only names.

## Templates

A `template` holds the behaviors in document order. `fill` is that of the effect (`hold` when it is left out, `none` for no attribute), `accel` and `decel` are percent. `iterate` has the unit (`wd` or `lt`) and the percent of the duration or the milliseconds (`25ms`) between two parts, for presets that go through the text by themselves. `group="false"` is for effects that get no `grpId` and no entry in the build list.

| Element | Must have | Can have |
|---|---|---|
| `set` | `attr`, `to` | |
| `anim` | `attr`, and one of three forms: `from` and `to` (the values at 0% and 100%); keyframes; or some of `fromValue`, `toValue` and `byValue`, which are the attributes of the behavior | `calc` (`discrete`), `type` (`str` or `clr`) |
| `animEffect` | `filter` | `transition`, `prLst` |
| `animClr` | `attr` | `to` (a color), or `by` (hue in degrees, saturation and luminance in percent, `120 0 -25`) |
| `animRot` | `attr`, `by` (degrees) | |
| `animScale` | `by` (percent), or `to` with or without `from` (width and height in percent, `80 100`) | |
| `animMotion` | `attr`, `path` | |
| `cmd` | `type` (`call` for a media command, `verb` for an OLE verb), `cmd` | |

Each needs `dur` and can have `delay`, `fill`, `autoRev`, `tmFilter`, `accel`, `decel`, `additive`, `override`, `rctx`, and `when` with the numbers of the subtypes that have the behavior. The attributes of PowerPoint that rarely or never differ (`calcmode="lin"`, `valueType="num"`, `clrSpc="rgb"`, `dir="cw"`, `origin="layout"`, `pathEditMode="relative"`) are not in the sources; the expander sets them.

A keyframe is an element of `anim`: `<frame at="50" value="#ppt_y" formula="#ppt_y+(sin(-2*pi*(1-$))*(1-#ppt_y))"/>`, with the time in percent.

## Placeholders

A value is a literal, or text that ends with one placeholder.

| Placeholder | Value |
|---|---|
| `{dur}`, `{dur*0.5}`, `{dur-1}` | The duration of the effect, a part of it, or milliseconds more or less; rounded half to even |
| `{name}` | The `let` of the subtype with that name |
| `{color}`, `{angle}`, `{path}`, `{font}` | What was chosen, or the default of the preset (`color`, `angle`, `path`, `font`) |
| `{amount}`, `{opacity}` | The amount, and 1 minus the amount |

The target of every behavior is that of the effect. The IDs are given when the effect joins a timing, and the order of the attributes is that of the writer, which is the one of the schema.

## The mirror table

`mirror-table.xml` says what `SlideTiming.Mirror` puts in place of what when the slide is mirrored. Each `axis` (`horizontal` when left and right change places, `vertical` when top and bottom do) has `subtypes` pairs by name, the names of the subtypes that stay the `same`, and `presets` pairs by `presetID` for motion paths that are the mirror image of each other. A new name of a subtype must be added to both axes. Both subtypes of a pair must be in every preset that has one of them, with the same behaviors.

## What the compiler refuses

Anything that breaks the schema; an unknown placeholder; a parameter without its default on the preset; a variable that a subtype served by the behavior lacks; an attribute that the element does not take or needs and lacks; an `anim` with none or two of its forms; a scale that is no width and height; keyframes of another element than `anim`; a default subtype that is none of the subtypes; two subtypes with one number or name; a template without `defaultDuration`; a subtype without a source; two files of one class; and files with different versions. The message has the file and the line, and the exit code is 2.
