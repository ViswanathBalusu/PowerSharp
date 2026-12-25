// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Fonts.OpenType;
using PowerSharp.Text.Fonts.OpenType.Layout;

namespace PowerSharp.Text.Shaping;

/// <summary>How a feature of a <see cref="FeaturePlanBuilder"/> applies.</summary>
[Flags]
internal enum FeatureFlags
{
    /// <summary>The feature applies only to the glyphs a shaper marks with the feature's mask (Arabic joining forms, <c>rtlm</c>).</summary>
    None = 0,

    /// <summary>The feature applies to every glyph: its lookups carry <see cref="FeaturePlan.GlobalMask"/>.</summary>
    Global = 1,

    /// <summary>
    /// ZWJ and ZWNJ take part in the input sequences of the feature's substitution lookups and are not passed over: in the Indic scripts
    /// they ask for a form (Unicode Standard section 12.1), so a consonant, ZWJ and halant do not form what a consonant and halant do.
    /// </summary>
    ManualJoiners = 2,
}

/// <summary>
/// Work a script shaper does on the buffer at a pause between two GSUB stages (<see cref="FeaturePlanBuilder.AddGsubPause(GsubPauseHandler)"/>),
/// such as the final reordering of the Indic shaper after its basic shaping features (chapter 12 FR-LYT-173).
/// </summary>
/// <param name="buffer">The buffer, with the stages before the pause applied.</param>
/// <param name="face">The face.</param>
/// <param name="plan">The plan being applied.</param>
internal delegate void GsubPauseHandler(ShapingBuffer buffer, FontFace face, FeaturePlan plan);

/// <summary>One lookup of a stage of a <see cref="FeaturePlan"/>.</summary>
/// <param name="LookupIndex">The index of the lookup in the lookup list of the table.</param>
/// <param name="Mask">The glyph mask: the lookup applies to a glyph when the glyph's mask has one of these bits.</param>
/// <param name="FeatureTag">The tag of the (first) feature that brought the lookup in, for diagnostics.</param>
/// <param name="ManualJoiners">Whether the lookup does not pass over joiners (<see cref="FeatureFlags.ManualJoiners"/>).</param>
internal readonly record struct PlannedLookup(ushort LookupIndex, uint Mask, uint FeatureTag, bool ManualJoiners = false);

/// <summary>One stage of a <see cref="FeaturePlan"/>: lookups that run together, in lookup-list order (chapter 12 section 6.10.1, step 5).</summary>
/// <param name="Index">The index of the stage in its table, from 0.</param>
/// <param name="Lookups">The lookups in increasing lookup index, each once.</param>
internal sealed record FeatureStage(int Index, IReadOnlyList<PlannedLookup> Lookups);

/// <summary>The script and language system a plan chose in one table.</summary>
/// <param name="ScriptTag">The script tag found, such as <c>dev2</c> or <c>DFLT</c>; 0 when the table is absent or has neither the requested scripts nor <c>DFLT</c>.</param>
/// <param name="LanguageTag">The language system tag found, <see cref="LanguageSystemTags.DefaultLanguageTag"/> for the default language system, 0 when the script has neither.</param>
internal readonly record struct LanguageSystemSelection(uint ScriptTag, uint LanguageTag)
{
    /// <summary>Gets a value indicating whether a language system was found, so the table contributes features.</summary>
    public bool Found => LanguageTag != 0;
}

/// <summary>
/// Collects the features of a shaper, in stage order, and resolves them against a face into a <see cref="FeaturePlan"/>
/// (chapter 12 sections 6.10.1 and 6.10.3, FR-LYT-144, FR-LYT-145).
/// </summary>
/// <remarks>
/// A feature added between two pauses of a table belongs to the same stage of that table; <see cref="AddGsubPause()"/> and
/// <see cref="AddGposPause"/> start the next stage. A feature added twice keeps its first stages and is global when either addition
/// is. A disabled feature is left out, unless it is the required feature of the language system.
/// </remarks>
internal sealed class FeaturePlanBuilder
{
    private readonly List<RequestedFeature> _features = [];
    private readonly HashSet<uint> _disabled = [];
    private readonly Dictionary<int, GsubPauseHandler> _gsubPauses = [];
    private int _gsubStage;
    private int _gposStage;

    /// <summary>Adds a feature to the current stage of both tables.</summary>
    /// <param name="tag">The feature tag.</param>
    /// <param name="flags">How the feature applies.</param>
    public void AddFeature(uint tag, FeatureFlags flags = FeatureFlags.Global)
    {
        for (int i = 0; i < _features.Count; i++)
        {
            if (_features[i].Tag == tag)
            {
                _features[i] = _features[i] with { Flags = _features[i].Flags | flags };
                return;
            }
        }

        _features.Add(new RequestedFeature(tag, flags, _gsubStage, _gposStage));
    }

    /// <summary>Leaves a feature out of the plan (FR-LYT-148 and the kerning threshold use this); required features stay.</summary>
    /// <param name="tag">The feature tag.</param>
    public void DisableFeature(uint tag)
    {
        _disabled.Add(tag);
    }

    /// <summary>Ends the current GSUB stage.</summary>
    public void AddGsubPause()
    {
        _gsubStage++;
    }

    /// <summary>Ends the current GSUB stage with work on the buffer, which runs after the lookups of the stage and before those of the next.</summary>
    /// <param name="handler">The work.</param>
    public void AddGsubPause(GsubPauseHandler handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        _gsubPauses[_gsubStage] = handler;
        _gsubStage++;
    }

    /// <summary>Ends the current GPOS stage.</summary>
    public void AddGposPause()
    {
        _gposStage++;
    }

    /// <summary>Resolves the features against the GSUB and GPOS tables of a face.</summary>
    /// <param name="face">The face.</param>
    /// <param name="script">The script of the item.</param>
    /// <param name="language">The language of the item.</param>
    /// <returns>The plan.</returns>
    /// <param name="coordinates">The variation instance, which chooses the feature variations.</param>
    public FeaturePlan Build(FontFace face, ScriptTag script, LanguageSystemTag language, in VariationCoordinates coordinates = default)
    {
        ArgumentNullException.ThrowIfNull(face);
        Span<uint> scriptTags = stackalloc uint[ScriptTag.MaxOpenTypeTags];
        scriptTags = scriptTags[..script.CopyOpenTypeTags(scriptTags)];
        var masks = new Dictionary<uint, uint>();
        int nextBit = 1;
        FeatureStage[] gsub = Resolve(face.Gsub, scriptTags, language.TagValues, _gsubStage + 1, true, coordinates, masks, ref nextBit, out LanguageSystemSelection gsubSelection);
        FeatureStage[] gpos = Resolve(face.Gpos, scriptTags, language.TagValues, _gposStage + 1, false, coordinates, masks, ref nextBit, out LanguageSystemSelection gposSelection);
        return new FeaturePlan(gsubSelection, gposSelection, gsub, gpos, masks, _gsubPauses.Count == 0 ? null : new Dictionary<int, GsubPauseHandler>(_gsubPauses));
    }

    private FeatureStage[] Resolve(
        OpenTypeLayoutTable? table,
        ReadOnlySpan<uint> scriptTags,
        ReadOnlySpan<uint> languageTags,
        int stageCount,
        bool substitution,
        in VariationCoordinates coordinates,
        Dictionary<uint, uint> masks,
        ref int nextBit,
        out LanguageSystemSelection selection)
    {
        var stages = new List<PlannedLookup>[stageCount];
        for (int i = 0; i < stageCount; i++)
        {
            stages[i] = [];
        }

        LangSysTable? langSys = Select(table, scriptTags, languageTags, out selection);
        if (table is not null && langSys is not null)
        {
            FeatureList features = table.Features;
            var instance = InstanceFeatures.Of(table, coordinates);
            foreach (RequestedFeature feature in _features)
            {
                if (_disabled.Contains(feature.Tag) || FindFeature(features, instance, langSys, feature.Tag) is not { } featureTable)
                {
                    continue;
                }

                uint mask = MaskOf(feature, masks, ref nextBit);
                if (mask != 0)
                {
                    AddLookups(table, featureTable, stages[substitution ? feature.GsubStage : feature.GposStage], mask, feature.Tag, (feature.Flags & FeatureFlags.ManualJoiners) != 0);
                }
            }

            AddRequiredFeature(table, instance, langSys, stages, substitution);
        }

        var result = new FeatureStage[stageCount];
        for (int i = 0; i < stageCount; i++)
        {
            result[i] = new FeatureStage(i, Merge(stages[i]));
        }

        return result;
    }

    /// <summary>
    /// Chooses the language system (FR-LYT-144): the first requested script tag the table has, else <c>DFLT</c>; in that script the first
    /// requested language system tag it has, else its default language system.
    /// </summary>
    private static LangSysTable? Select(OpenTypeLayoutTable? table, ReadOnlySpan<uint> scriptTags, ReadOnlySpan<uint> languageTags, out LanguageSystemSelection selection)
    {
        selection = default;
        if (table is null)
        {
            return null;
        }

        ScriptList scripts = table.Scripts;
        ScriptTable? script = null;
        uint scriptTag = 0;
        foreach (uint tag in scriptTags)
        {
            script = scripts.Find(tag);
            if (script is not null)
            {
                scriptTag = tag;
                break;
            }
        }

        if (script is null)
        {
            script = scripts.Find(FeaturePlan.DefaultScriptTag);
            scriptTag = script is null ? 0 : FeaturePlan.DefaultScriptTag;
        }

        if (script is null)
        {
            return null;
        }

        foreach (uint tag in languageTags)
        {
            if (script.FindLanguage(tag) is { } language)
            {
                selection = new LanguageSystemSelection(scriptTag, tag);
                return language;
            }
        }

        selection = new LanguageSystemSelection(scriptTag, script.DefaultLanguage is null ? 0 : LanguageSystemTags.DefaultLanguageTag);
        return script.DefaultLanguage;
    }

    private static FeatureTable? FindFeature(FeatureList features, in InstanceFeatures instance, LangSysTable langSys, uint tag)
    {
        foreach (ushort index in langSys.FeatureIndices)
        {
            if (features.GetTag(index) == tag)
            {
                return instance.GetFeature(index);
            }
        }

        return null;
    }

    /// <summary>Gets the mask of a feature found in a table; a non-global feature gets its own bit, shared by both tables.</summary>
    private static uint MaskOf(RequestedFeature feature, Dictionary<uint, uint> masks, ref int nextBit)
    {
        if ((feature.Flags & FeatureFlags.Global) != 0)
        {
            return FeaturePlan.GlobalMask;
        }

        if (masks.TryGetValue(feature.Tag, out uint mask))
        {
            return mask;
        }

        if (nextBit >= 32)
        {
            // Every bit is taken: the feature cannot be told apart from others, so it is left out.
            return 0;
        }

        mask = 1u << nextBit++;
        masks.Add(feature.Tag, mask);
        return mask;
    }

    /// <summary>
    /// Adds the lookups of the required feature of the language system for every glyph: to the stage of the requested feature of the same
    /// tag, else to the first stage. Disabling never removes it (FR-LYT-148).
    /// </summary>
    private void AddRequiredFeature(OpenTypeLayoutTable table, in InstanceFeatures instance, LangSysTable langSys, List<PlannedLookup>[] stages, bool substitution)
    {
        if (langSys.RequiredFeatureIndex < 0 || instance.GetFeature(langSys.RequiredFeatureIndex) is not { } required)
        {
            return;
        }

        uint tag = table.Features.GetTag(langSys.RequiredFeatureIndex);
        int stage = 0;
        foreach (RequestedFeature feature in _features)
        {
            if (feature.Tag == tag)
            {
                stage = substitution ? feature.GsubStage : feature.GposStage;
                break;
            }
        }

        AddLookups(table, required, stages[stage], FeaturePlan.GlobalMask, tag);
    }

    private static void AddLookups(OpenTypeLayoutTable table, FeatureTable feature, List<PlannedLookup> stage, uint mask, uint tag, bool manualJoiners = false)
    {
        foreach (ushort lookupIndex in feature.LookupIndices)
        {
            // A lookup that cannot be parsed was reported (PS1202) and is left out of the plan.
            if (table.GetLookup(lookupIndex) is not null)
            {
                stage.Add(new PlannedLookup(lookupIndex, mask, tag, manualJoiners));
            }
        }
    }

    /// <summary>Sorts lookups by index and merges repeats into one entry with the union of their masks.</summary>
    private static PlannedLookup[] Merge(List<PlannedLookup> lookups)
    {
        // A stable sort: for equal indexes the first feature stays first.
        PlannedLookup[] sorted = [.. lookups];
        int[] order = new int[sorted.Length];
        for (int i = 0; i < order.Length; i++)
        {
            order[i] = i;
        }

        Array.Sort(order, (a, b) => sorted[a].LookupIndex != sorted[b].LookupIndex ? sorted[a].LookupIndex.CompareTo(sorted[b].LookupIndex) : a.CompareTo(b));
        var merged = new List<PlannedLookup>(sorted.Length);
        foreach (int i in order)
        {
            PlannedLookup lookup = sorted[i];
            if (merged.Count > 0 && merged[^1].LookupIndex == lookup.LookupIndex)
            {
                merged[^1] = merged[^1] with { Mask = merged[^1].Mask | lookup.Mask };
                continue;
            }

            merged.Add(lookup);
        }

        return [.. merged];
    }

    /// <summary>A feature as added: its tag, flags and the stages it belongs to.</summary>
    private readonly record struct RequestedFeature(uint Tag, FeatureFlags Flags, int GsubStage, int GposStage);
}

/// <summary>
/// The features shaping applies to an item, resolved against one face (chapter 12 sections 6.10.1 and 6.10.3, FR-LYT-144,
/// FR-LYT-145): the language system chosen in GSUB and in GPOS, and the lookups of each stage with the glyph mask they apply to.
/// </summary>
/// <remarks>
/// <para>
/// The language system is chosen per table: the first OpenType script tag of the item's script the table has (the new Indic tags
/// such as <c>dev2</c> before the old ones), else <c>DFLT</c>; in that script the first language system tag of the item's language
/// it has, else the default language system. A table that has neither the script nor <c>DFLT</c>, or whose script has neither the
/// language nor a default language system, contributes no lookup. The required feature of the chosen language system always applies.
/// </para>
/// <para>
/// Every glyph starts with <see cref="GlobalMask"/>; the lookups of global features carry it. A non-global feature found in the face
/// gets a bit of its own (<see cref="GetMask"/>), which the stage that knows which glyphs it applies to sets on them, as the mirroring
/// stage does for <c>rtlm</c>. Feature variations of variable fonts (FR-LYT-151) are not applied yet.
/// </para>
/// </remarks>
internal sealed class FeaturePlan
{
    /// <summary>The mask bit every glyph has; the lookups of global features carry it.</summary>
    public const uint GlobalMask = 1;

    /// <summary>The script tag <c>DFLT</c>.</summary>
    public const uint DefaultScriptTag = 0x44464C54;

    private readonly Dictionary<uint, uint> _masks;
    private readonly Dictionary<int, GsubPauseHandler>? _gsubPauses;

    /// <summary>Initializes a plan.</summary>
    /// <param name="gsub">The language system chosen in GSUB.</param>
    /// <param name="gpos">The language system chosen in GPOS.</param>
    /// <param name="substitutionStages">The GSUB stages.</param>
    /// <param name="positioningStages">The GPOS stages.</param>
    /// <param name="masks">The masks of the non-global features found.</param>
    /// <param name="gsubPauses">The work at the end of GSUB stages, by stage index; <see langword="null"/> for none.</param>
    internal FeaturePlan(
        LanguageSystemSelection gsub,
        LanguageSystemSelection gpos,
        IReadOnlyList<FeatureStage> substitutionStages,
        IReadOnlyList<FeatureStage> positioningStages,
        Dictionary<uint, uint> masks,
        Dictionary<int, GsubPauseHandler>? gsubPauses = null)
    {
        Gsub = gsub;
        Gpos = gpos;
        SubstitutionStages = substitutionStages;
        PositioningStages = positioningStages;
        _masks = masks;
        _gsubPauses = gsubPauses;
    }

    /// <summary>Gets the language system chosen in GSUB.</summary>
    public LanguageSystemSelection Gsub { get; }

    /// <summary>Gets the language system chosen in GPOS.</summary>
    public LanguageSystemSelection Gpos { get; }

    /// <summary>Gets the GSUB stages in order (chapter 12 section 6.10.1, step 5).</summary>
    public IReadOnlyList<FeatureStage> SubstitutionStages { get; }

    /// <summary>Gets the GPOS stages in order (chapter 12 section 6.10.1, step 6).</summary>
    public IReadOnlyList<FeatureStage> PositioningStages { get; }

    /// <summary>Gets the mask of a feature.</summary>
    /// <param name="featureTag">The feature tag.</param>
    /// <returns>The bit of a non-global feature found in the face; 0 for a feature the face does not have for the item, or a global one.</returns>
    public uint GetMask(uint featureTag)
    {
        return _masks.TryGetValue(featureTag, out uint mask) ? mask : 0;
    }

    /// <summary>Gets the work a shaper does after a GSUB stage (<see cref="FeaturePlanBuilder.AddGsubPause(GsubPauseHandler)"/>).</summary>
    /// <param name="stageIndex">The index of the stage.</param>
    /// <returns>The work, or <see langword="null"/> for none.</returns>
    public GsubPauseHandler? GetGsubPause(int stageIndex)
    {
        return _gsubPauses is not null && _gsubPauses.TryGetValue(stageIndex, out GsubPauseHandler? handler) ? handler : null;
    }

    /// <summary>
    /// Makes the plan of the default shaper (chapter 12 section 6.10.3): <c>ccmp</c> and <c>locl</c>, then the features of the script
    /// shaper, then <c>rlig</c>, <c>rclt</c>, <c>calt</c>, <c>clig</c> and <c>liga</c>, with <c>vert</c> and <c>vrt2</c> for vertical
    /// text, as GSUB stages, and <c>kern</c>, <c>mark</c>, <c>mkmk</c>, <c>curs</c> and <c>dist</c> as one GPOS stage. A right-to-left
    /// item also asks for <c>rtlm</c> in the first stage, for the glyphs the mirroring stage marks (chapter 12 section 6.8).
    /// </summary>
    /// <param name="face">The face.</param>
    /// <param name="script">The script of the item.</param>
    /// <param name="language">The language of the item.</param>
    /// <param name="direction">The direction of the item.</param>
    /// <param name="vertical"><see langword="true"/> for vertical text.</param>
    /// <param name="shaperFeatures">Adds the features of a script shaper (and its pauses) between the first and the last stage; <see langword="null"/> for none.</param>
    /// <returns>The plan.</returns>
    public static FeaturePlan CreateDefault(FontFace face, ScriptTag script, LanguageSystemTag language, TextDirection direction, bool vertical, Action<FeaturePlanBuilder>? shaperFeatures = null)
    {
        var builder = new FeaturePlanBuilder();
        AddDefaultFeatures(builder, direction, vertical, shaperFeatures, HasRequiredVariations(face));
        return builder.Build(face, script, language);
    }

    /// <summary>Tells whether the substitution table of a face has the required variation alternates (<c>rvrn</c>).</summary>
    /// <param name="face">The face.</param>
    /// <returns><see langword="true"/> when the plan of the face needs a stage for them.</returns>
    internal static bool HasRequiredVariations(FontFace face)
    {
        if (face.Gsub is not { } table)
        {
            return false;
        }

        FeatureList features = table.Features;
        for (int i = 0; i < features.Count; i++)
        {
            if (features.GetTag(i) == FeatureTags.Rvrn)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Adds the default features of chapter 12 section 6.10.3 to a builder; see <see cref="CreateDefault"/>.</summary>
    /// <param name="builder">The builder.</param>
    /// <param name="direction">The direction of the item.</param>
    /// <param name="vertical"><see langword="true"/> for vertical text.</param>
    /// <param name="shaperFeatures">The script shaper's features, or <see langword="null"/>.</param>
    /// <param name="requiredVariations"><see langword="true"/> for a face with an <c>rvrn</c> feature, which then has a stage of its own before all others.</param>
    public static void AddDefaultFeatures(FeaturePlanBuilder builder, TextDirection direction, bool vertical, Action<FeaturePlanBuilder>? shaperFeatures, bool requiredVariations = false)
    {
        ArgumentNullException.ThrowIfNull(builder);
        if (requiredVariations)
        {
            // The required variation alternates of a variable face come first (OpenType "rvrn").
            builder.AddFeature(FeatureTags.Rvrn);
            builder.AddGsubPause();
        }

        if (direction == TextDirection.RightToLeft)
        {
            builder.AddFeature(FeatureTags.Rtlm, FeatureFlags.None);
        }

        builder.AddFeature(FeatureTags.Ccmp);
        builder.AddFeature(FeatureTags.Locl);
        builder.AddGsubPause();
        shaperFeatures?.Invoke(builder);
        builder.AddGsubPause();
        builder.AddFeature(FeatureTags.Rlig);
        builder.AddFeature(FeatureTags.Rclt);
        builder.AddFeature(FeatureTags.Calt);
        builder.AddFeature(FeatureTags.Clig);
        builder.AddFeature(FeatureTags.Liga);
        if (vertical)
        {
            builder.AddFeature(FeatureTags.Vert);
            builder.AddFeature(FeatureTags.Vrt2);
        }

        builder.AddFeature(FeatureTags.Kern);
        builder.AddFeature(FeatureTags.Mark);
        builder.AddFeature(FeatureTags.Mkmk);
        builder.AddFeature(FeatureTags.Curs);
        builder.AddFeature(FeatureTags.Dist);
    }
}

/// <summary>The feature tags the shaping stages name (OpenType feature registry).</summary>
internal static class FeatureTags
{
    /// <summary><c>calt</c>, contextual alternates.</summary>
    public static readonly uint Calt = SfntTag.Make("calt");

    /// <summary><c>ccmp</c>, glyph composition and decomposition.</summary>
    public static readonly uint Ccmp = SfntTag.Make("ccmp");

    /// <summary><c>clig</c>, contextual ligatures.</summary>
    public static readonly uint Clig = SfntTag.Make("clig");

    /// <summary><c>curs</c>, cursive positioning.</summary>
    public static readonly uint Curs = SfntTag.Make("curs");

    /// <summary><c>rvrn</c>: required variation alternates.</summary>
    public static readonly uint Rvrn = SfntTag.Make("rvrn");

    /// <summary><c>dist</c>, distances.</summary>
    public static readonly uint Dist = SfntTag.Make("dist");

    /// <summary><c>kern</c>, kerning.</summary>
    public static readonly uint Kern = SfntTag.Make("kern");

    /// <summary><c>liga</c>, standard ligatures.</summary>
    public static readonly uint Liga = SfntTag.Make("liga");

    /// <summary><c>locl</c>, localized forms.</summary>
    public static readonly uint Locl = SfntTag.Make("locl");

    /// <summary><c>mark</c>, mark positioning.</summary>
    public static readonly uint Mark = SfntTag.Make("mark");

    /// <summary><c>mkmk</c>, mark-to-mark positioning.</summary>
    public static readonly uint Mkmk = SfntTag.Make("mkmk");

    /// <summary><c>rclt</c>, required contextual alternates.</summary>
    public static readonly uint Rclt = SfntTag.Make("rclt");

    /// <summary><c>rlig</c>, required ligatures.</summary>
    public static readonly uint Rlig = SfntTag.Make("rlig");

    /// <summary><c>rtlm</c>, right-to-left mirrored forms.</summary>
    public static readonly uint Rtlm = SfntTag.Make("rtlm");

    /// <summary><c>vert</c>, vertical alternates.</summary>
    public static readonly uint Vert = SfntTag.Make("vert");

    /// <summary><c>vrt2</c>, vertical alternates and rotation.</summary>
    public static readonly uint Vrt2 = SfntTag.Make("vrt2");
}
