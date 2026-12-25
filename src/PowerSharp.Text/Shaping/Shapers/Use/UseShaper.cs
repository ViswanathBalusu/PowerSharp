// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Fonts.OpenType;
using PowerSharp.Text.Unicode;

namespace PowerSharp.Text.Shaping;

/// <summary>The marks the Universal Shaping Engine gives a glyph between its stages.</summary>
[Flags]
internal enum UseGlyphFlags : byte
{
    /// <summary>No mark.</summary>
    None = 0,

    /// <summary>The glyph is the output of <c>rphf</c>: it reorders after the base as a reph.</summary>
    Reph = 1 << 3,

    /// <summary>The glyph is the output of <c>pref</c>: it reorders before the first spacing glyph of the cluster.</summary>
    Pref = 1 << 4,
}

/// <summary>
/// The Universal Shaping Engine (chapter 12 sections 6.10.2 and 6.10.3, FR-LYT-175), after the Microsoft specification "Creating and
/// supporting OpenType fonts for the Universal Shaping Engine": character classes with the specification's overrides, split vowels,
/// cluster validation with dotted circles, the GSUB feature groups with the reordering of reph, pre-base forms, pre-base vowels and
/// pre-base vowel modifiers between them, the topographical features, and the positioning features.
/// </summary>
/// <remarks>
/// <para>
/// <b>Characters.</b> After normalization the shaper decomposes every dependent vowel (Indic_Syllabic_Category Vowel_Dependent) with a
/// canonical decomposition into its full decomposition, when the face maps every part (the specification requires fonts to have the
/// parts; a face without them keeps the composite), classifies the characters (<see cref="UseCategories"/>), finds the clusters
/// (<see cref="UseClusterMachine"/>) and puts a dotted circle (U+25CC) before the mark of each defective cluster, but only one in a
/// grapheme cluster.
/// </para>
/// <para>
/// <b>Features</b>, as GSUB stages: <c>locl</c> and <c>ccmp</c> (the default first stage), <c>nukt</c> and <c>akhn</c>; then <c>rphf</c>
/// alone, for the first three glyphs of each cluster; then <c>pref</c> alone; then <c>rkrf</c>, <c>abvf</c>, <c>blwf</c>, <c>half</c>,
/// <c>pstf</c>, <c>vatu</c> and <c>cjct</c>; then the reordering; then <c>isol</c>, <c>init</c>, <c>medi</c> and <c>fina</c> by the joining
/// of the clusters; then <c>abvs</c>, <c>blws</c>, <c>haln</c>, <c>pres</c>, <c>psts</c> with the default <c>rlig</c>, <c>rclt</c>,
/// <c>calt</c>, <c>clig</c> and <c>liga</c>. <c>abvm</c> and <c>blwm</c> join the positioning features. The specification applies
/// <c>nukt</c> and <c>akhn</c> together with <c>locl</c> and <c>ccmp</c>; the default plan ends that stage before the shaper's features,
/// so they run in the next stage, in the same order. The lookups of a stage apply over the whole item; the specification's application
/// "one cluster at a time" is the font's to keep in its contexts.
/// </para>
/// <para>
/// <b>Reordering</b>, in each standard, virama-terminated or defective cluster, in the specification's order: a reph (a glyph
/// <c>rphf</c> substituted among the first three of the cluster, or a first character of class <c>R</c>) moves after the base that
/// follows it, before the first post-base glyph and never past an explicit virama (a halant or reordering killer GSUB has not
/// substituted); the first glyph <c>pref</c> substituted moves before the first spacing glyph of the cluster, or the first after the
/// last explicit virama before it; the pre-base vowels (class <c>VPre</c>; of a vowel a font splits, the first glyph only) move before
/// that glyph, so before the base and the pre-base form; the pre-base vowel modifiers (<c>VMPre</c>) before those. A cluster whose
/// glyphs moved has its clusters merged.
/// </para>
/// <para>
/// The data of a glyph lives in <see cref="GlyphInfo.Indic"/>, which the Indic shaper never sees for these scripts:
/// <see cref="IndicGlyphData.Category"/> holds the <see cref="UseCategory"/>, <see cref="IndicGlyphData.Syllable"/> the serial number
/// of the cluster and <see cref="IndicGlyphData.Flags"/> the <see cref="UseClusterType"/> (low three bits) and the
/// <see cref="UseGlyphFlags"/>. <see cref="GlyphProperties.SubstitutedLately"/> tells which glyphs <c>rphf</c> and <c>pref</c>
/// substituted, also by the same glyph, as fonts do to have a form reordered.
/// </para>
/// </remarks>
internal sealed class UseShaper : ScriptShaper
{
    private const int DottedCircle = 0x25CC;
    private const int ZeroWidthNonJoiner = 0x200C;
    private const int ZeroWidthJoiner = 0x200D;

    /// <summary>A transparent character (Joining_Type T) that stands for the characters after the first of a cluster in the joining analysis.</summary>
    private const int TransparentStandIn = 0x0300;

    /// <summary>The most parts of a full canonical decomposition of a dependent vowel.</summary>
    private const int MaxSplitParts = 4;

    private const int TypeMask = 0b111;

    private static readonly uint s_isol = SfntTag.Make("isol");
    private static readonly uint s_medi = SfntTag.Make("medi");
    private static readonly uint s_fina = SfntTag.Make("fina");

    private UseShaper()
    {
    }

    /// <summary>Gets the shared shaper.</summary>
    public static UseShaper Instance { get; } = new();

    /// <inheritdoc />
    public override MarkAdvances MarkAdvances => MarkAdvances.ZeroBeforePositioning;

    /// <summary>Tells whether the specification lists a script (its table of registered tags).</summary>
    /// <param name="script">The script.</param>
    /// <returns><see langword="true"/> for a script of the Universal Shaping Engine.</returns>
    public static bool Handles(ScriptTag script)
    {
        return UseCategories.IsUseScript(script);
    }

    /// <inheritdoc />
    public override void AddFeatures(FeaturePlanBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        // Basic cluster formation: the rest of the pre-processing group, then the reordering group one feature at a time, then the
        // orthographic unit group, then the reordering.
        builder.AddFeature(IndicFeatureTags.Nukt);
        builder.AddFeature(IndicFeatureTags.Akhn);
        builder.AddGsubPause(PrepareRphf);
        builder.AddFeature(IndicFeatureTags.Rphf, FeatureFlags.None);
        builder.AddGsubPause(FindReph);
        builder.AddFeature(IndicFeatureTags.Pref);
        builder.AddGsubPause(FindPref);
        builder.AddFeature(IndicFeatureTags.Rkrf);
        builder.AddFeature(IndicFeatureTags.Abvf);
        builder.AddFeature(IndicFeatureTags.Blwf);
        builder.AddFeature(IndicFeatureTags.Half);
        builder.AddFeature(IndicFeatureTags.Pstf);
        builder.AddFeature(IndicFeatureTags.Vatu);
        builder.AddFeature(IndicFeatureTags.Cjct);
        builder.AddGsubPause(ReorderPause);

        // Topographical features, then the standard typographic presentation features together with the default ones.
        builder.AddFeature(s_isol, FeatureFlags.None);
        builder.AddFeature(IndicFeatureTags.Init, FeatureFlags.None);
        builder.AddFeature(s_medi, FeatureFlags.None);
        builder.AddFeature(s_fina, FeatureFlags.None);
        builder.AddGsubPause();
        builder.AddFeature(IndicFeatureTags.Abvs);
        builder.AddFeature(IndicFeatureTags.Blws);
        builder.AddFeature(IndicFeatureTags.Haln);
        builder.AddFeature(IndicFeatureTags.Pres);
        builder.AddFeature(IndicFeatureTags.Psts);
        builder.AddFeature(FeatureTags.Rlig);
        builder.AddFeature(FeatureTags.Rclt);
        builder.AddFeature(FeatureTags.Calt);
        builder.AddFeature(FeatureTags.Clig);
        builder.AddFeature(FeatureTags.Liga);
        builder.AddFeature(IndicFeatureTags.Abvm);
        builder.AddFeature(IndicFeatureTags.Blwm);
    }

    /// <inheritdoc />
    public override void AfterNormalization(ShapingBuffer buffer, FontFace face)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        ArgumentNullException.ThrowIfNull(face);
        if (buffer.Count == 0)
        {
            return;
        }

        SplitVowels(buffer, face);
        if (Analyze(buffer))
        {
            InsertDottedCircles(buffer);
        }
    }

    /// <inheritdoc />
    public override void SetupMasks(ShapingBuffer buffer, FontFace face, FeaturePlan plan)
    {
        SetupMasks(buffer, face, plan, []);
    }

    /// <inheritdoc />
    public override void SetupMasks(ShapingBuffer buffer, FontFace face, FeaturePlan plan, ReadOnlySpan<char> context)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        ArgumentNullException.ThrowIfNull(plan);
        if (buffer.Count == 0)
        {
            return;
        }

        // Mapping may have changed the characters (a variation sequence, a composite the face lacks): classify and find the clusters again.
        Analyze(buffer);
        int start = Math.Min(buffer.TextStart, context.Length);
        int end = Math.Min(start + buffer.TextLength, context.Length);
        SetJoiningMasks(buffer, plan, context[..start], context[end..]);
    }

    /// <summary>Gets the class of a glyph.</summary>
    /// <param name="info">The glyph.</param>
    /// <returns>The class of its character (for a ligature, of its first component).</returns>
    internal static UseCategory CategoryOf(in GlyphInfo info)
    {
        return (UseCategory)(byte)info.Indic.Category;
    }

    /// <summary>Gets the kind of cluster of a glyph.</summary>
    /// <param name="info">The glyph.</param>
    /// <returns>The kind.</returns>
    internal static UseClusterType ClusterTypeOf(in GlyphInfo info)
    {
        return (UseClusterType)((byte)info.Indic.Flags & TypeMask);
    }

    /// <summary>Gets the marks of a glyph.</summary>
    /// <param name="info">The glyph.</param>
    /// <returns>The marks.</returns>
    internal static UseGlyphFlags FlagsOf(in GlyphInfo info)
    {
        return (UseGlyphFlags)((byte)info.Indic.Flags & ~TypeMask);
    }

    /// <summary>
    /// Classifies the characters of the buffer and finds the clusters: each glyph gets its class, the serial number of its cluster and the
    /// kind of the cluster, and loses its marks.
    /// </summary>
    /// <param name="buffer">The buffer, one glyph per character.</param>
    /// <returns><see langword="true"/> when a defective cluster needs a dotted circle.</returns>
    internal static bool Analyze(ShapingBuffer buffer)
    {
        Span<GlyphInfo> infos = buffer.Info;
        int count = infos.Length;
        UseCategory[] categories = ArrayPool<UseCategory>.Shared.Rent(count);
        int[] codePoints = ArrayPool<int>.Shared.Rent(count);
        try
        {
            for (int i = 0; i < count; i++)
            {
                codePoints[i] = infos[i].CodePoint;
                categories[i] = UseCategories.Get(infos[i].CodePoint);
            }

            bool broken = false;
            byte serial = 0;
            int start = 0;
            while (start < count)
            {
                int end = UseClusterMachine.FindClusterEnd(categories.AsSpan(0, count), codePoints.AsSpan(0, count), start, out UseClusterType type);
                serial = serial == byte.MaxValue ? (byte)1 : (byte)(serial + 1);
                broken |= type == UseClusterType.Broken;
                for (int i = start; i < end; i++)
                {
                    ref IndicGlyphData data = ref infos[i].Indic;
                    data.Category = (IndicCategory)(byte)categories[i];
                    data.Syllable = serial;
                    data.Flags = (IndicFlags)(byte)type;
                    data.Position = 0;
                    data.SyllableType = 0;
                }

                start = end;
            }

            return broken;
        }
        finally
        {
            ArrayPool<UseCategory>.Shared.Return(categories);
            ArrayPool<int>.Shared.Return(codePoints);
        }
    }

    /// <summary>Reorders the glyphs of every cluster after the basic cluster formation features (see the class remarks).</summary>
    /// <param name="buffer">The buffer, outside a substitution pass.</param>
    internal static void Reorder(ShapingBuffer buffer)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        Span<GlyphInfo> infos = buffer.Info;
        int start = 0;
        while (start < infos.Length)
        {
            int end = ClusterEnd(infos, start);
            if (ClusterTypeOf(infos[start]) is UseClusterType.Standard or UseClusterType.ViramaTerminated or UseClusterType.Broken
                && ReorderCluster(infos[start..end]))
            {
                buffer.MergeClusters(start, end);
            }

            start = end;
        }
    }

    /// <summary>Reorders the glyphs of one cluster.</summary>
    /// <param name="cluster">The glyphs of the cluster.</param>
    /// <returns><see langword="true"/> when a glyph moved.</returns>
    internal static bool ReorderCluster(Span<GlyphInfo> cluster)
    {
        bool moved = MoveReph(cluster);
        int pref = -1;
        for (int i = 0; i < cluster.Length; i++)
        {
            if ((FlagsOf(cluster[i]) & UseGlyphFlags.Pref) != 0)
            {
                pref = i;
                break;
            }
        }

        if (pref > 0)
        {
            int target = FirstSpacing(cluster, LastExplicitViramaBefore(cluster, pref) + 1, pref);
            if (target >= 0 && target < pref)
            {
                Move(cluster, pref, target);
                moved = true;
            }
        }

        moved |= MovePreBase(cluster, modifiers: false);
        moved |= MovePreBase(cluster, modifiers: true);
        return moved;
    }

    /// <summary>Gets a value indicating whether a glyph is an explicit virama: a halant or reordering killer that GSUB has not substituted.</summary>
    /// <param name="info">The glyph.</param>
    /// <returns><see langword="true"/> for an explicit virama.</returns>
    internal static bool IsExplicitVirama(in GlyphInfo info)
    {
        return CategoryOf(info) is UseCategory.Halant or UseCategory.ReorderingKiller
            && (info.Properties & (GlyphProperties.Substituted | GlyphProperties.Ligature)) == 0;
    }

    /// <summary>The pause after the pre-processing features: limits <c>rphf</c> to the first three glyphs of each cluster.</summary>
    private static void PrepareRphf(ShapingBuffer buffer, FontFace face, FeaturePlan plan)
    {
        ArgumentNullException.ThrowIfNull(face);
        uint rphf = plan.GetMask(IndicFeatureTags.Rphf);
        Span<GlyphInfo> infos = buffer.Info;
        int start = 0;
        while (start < infos.Length)
        {
            int end = ClusterEnd(infos, start);
            for (int i = start; i < end; i++)
            {
                infos[i].Mask = i - start < 3 ? infos[i].Mask | rphf : infos[i].Mask & ~rphf;
            }

            start = end;
        }

        ForgetSubstitutions(buffer);
    }

    /// <summary>The pause after <c>rphf</c>: marks the glyph it substituted in each cluster as the reph.</summary>
    private static void FindReph(ShapingBuffer buffer, FontFace face, FeaturePlan plan)
    {
        ArgumentNullException.ThrowIfNull(face);
        uint rphf = plan.GetMask(IndicFeatureTags.Rphf);
        Span<GlyphInfo> infos = buffer.Info;
        if (rphf != 0)
        {
            int start = 0;
            while (start < infos.Length)
            {
                int end = ClusterEnd(infos, start);
                for (int i = start; i < Math.Min(end, start + 3); i++)
                {
                    if ((infos[i].Mask & rphf) != 0 && (infos[i].Properties & GlyphProperties.SubstitutedLately) != 0)
                    {
                        AddFlags(ref infos[i], UseGlyphFlags.Reph);
                        break;
                    }
                }

                start = end;
            }
        }

        ForgetSubstitutions(buffer);
    }

    /// <summary>The pause after <c>pref</c>: marks the first glyph it substituted in each cluster as the pre-base form.</summary>
    private static void FindPref(ShapingBuffer buffer, FontFace face, FeaturePlan plan)
    {
        ArgumentNullException.ThrowIfNull(face);
        ArgumentNullException.ThrowIfNull(plan);
        Span<GlyphInfo> infos = buffer.Info;
        int start = 0;
        while (start < infos.Length)
        {
            int end = ClusterEnd(infos, start);
            for (int i = start; i < end; i++)
            {
                if ((infos[i].Properties & GlyphProperties.SubstitutedLately) != 0)
                {
                    AddFlags(ref infos[i], UseGlyphFlags.Pref);
                    break;
                }
            }

            start = end;
        }
    }

    /// <summary>The pause after the orthographic unit features: the reordering.</summary>
    private static void ReorderPause(ShapingBuffer buffer, FontFace face, FeaturePlan plan)
    {
        // The marks of the glyphs tell all the reordering needs.
        ArgumentNullException.ThrowIfNull(face);
        ArgumentNullException.ThrowIfNull(plan);
        Reorder(buffer);
    }

    /// <summary>Clears the marks of the substitutions made so far, so that those of the next stage can be told.</summary>
    private static void ForgetSubstitutions(ShapingBuffer buffer)
    {
        foreach (ref GlyphInfo info in buffer.Info)
        {
            info.Properties &= ~GlyphProperties.SubstitutedLately;
        }
    }

    private static void AddFlags(ref GlyphInfo info, UseGlyphFlags flags)
    {
        info.Indic.Flags = (IndicFlags)((byte)info.Indic.Flags | (byte)flags);
    }

    private static int ClusterEnd(ReadOnlySpan<GlyphInfo> infos, int start)
    {
        byte serial = infos[start].Indic.Syllable;
        int end = start + 1;
        while (end < infos.Length && infos[end].Indic.Syllable == serial)
        {
            end++;
        }

        return end;
    }

    /// <summary>Moves the reph of a cluster after the base that follows it (see the class remarks).</summary>
    private static bool MoveReph(Span<GlyphInfo> cluster)
    {
        int reph = -1;
        for (int i = 0; i < Math.Min(3, cluster.Length); i++)
        {
            if ((FlagsOf(cluster[i]) & UseGlyphFlags.Reph) != 0)
            {
                reph = i;
                break;
            }
        }

        if (reph < 0 && CategoryOf(cluster[0]) == UseCategory.Repha)
        {
            reph = 0;
        }

        if (reph < 0)
        {
            return false;
        }

        bool basePassed = false;
        int target = cluster.Length;
        for (int j = reph + 1; j < cluster.Length; j++)
        {
            UseCategory category = CategoryOf(cluster[j]);
            if (IsExplicitVirama(cluster[j]) || (basePassed && IsPostBase(category)))
            {
                target = j;
                break;
            }

            basePassed |= category is UseCategory.Base or UseCategory.BaseOther or UseCategory.ConsWithStacker;
        }

        if (!basePassed || target - 1 <= reph)
        {
            return false;
        }

        Move(cluster, reph, target - 1);
        return true;
    }

    /// <summary>
    /// Moves the pre-base vowels, or the pre-base vowel modifiers, in their order, before the first spacing glyph after the last explicit
    /// virama before them (see <see cref="Anchor"/>).
    /// </summary>
    private static bool MovePreBase(Span<GlyphInfo> cluster, bool modifiers)
    {
        bool moved = false;
        int insert = -1;
        for (int j = 0; j < cluster.Length; j++)
        {
            if (modifiers ? CategoryOf(cluster[j]) != UseCategory.VowelModPre : !IsPreBaseVowel(cluster[j]))
            {
                continue;
            }

            int target = insert >= 0 ? insert : Anchor(cluster, j);
            if (target < j)
            {
                Move(cluster, j, target);
                moved = true;
                insert = target + 1;
            }
            else
            {
                insert = j + 1;
            }
        }

        return moved;
    }

    /// <summary>
    /// The place a pre-base glyph at an index moves to: the first glyph after the last explicit virama before it that is spacing, is the
    /// pre-base form, or is a pre-base vowel (so a pre-base vowel modifier goes before those).
    /// </summary>
    private static int Anchor(ReadOnlySpan<GlyphInfo> cluster, int index)
    {
        int from = LastExplicitViramaBefore(cluster, index) + 1;
        for (int k = from; k < index; k++)
        {
            if ((cluster[k].Properties & GlyphProperties.Mark) == 0 || (FlagsOf(cluster[k]) & UseGlyphFlags.Pref) != 0 || IsPreBaseVowel(cluster[k]))
            {
                return k;
            }
        }

        return from;
    }

    private static int FirstSpacing(ReadOnlySpan<GlyphInfo> cluster, int from, int before)
    {
        for (int k = from; k < before; k++)
        {
            if ((cluster[k].Properties & GlyphProperties.Mark) == 0)
            {
                return k;
            }
        }

        return -1;
    }

    private static int LastExplicitViramaBefore(ReadOnlySpan<GlyphInfo> cluster, int index)
    {
        for (int k = index - 1; k >= 0; k--)
        {
            if (IsExplicitVirama(cluster[k]))
            {
                return k;
            }
        }

        return -1;
    }

    /// <summary>A pre-base vowel: class <c>VPre</c>, or the first glyph of a split vowel with a pre-base part the font decomposed.</summary>
    private static bool IsPreBaseVowel(in GlyphInfo info)
    {
        return CategoryOf(info) is UseCategory.VowelPre or UseCategory.VowelPreAbove or UseCategory.VowelPreAbovePost or UseCategory.VowelPrePost
            && ((info.Properties & GlyphProperties.Multiplied) == 0 || info.LigatureComponent == 0);
    }

    /// <summary>The classes after the base and its conjuncts: medials, vowels, vowel modifiers and finals.</summary>
    private static bool IsPostBase(UseCategory category)
    {
        int slot = UseClusterMachine.Slot(category);
        return slot >= 10;
    }

    private static void Move(Span<GlyphInfo> cluster, int from, int to)
    {
        GlyphInfo moving = cluster[from];
        if (to < from)
        {
            cluster[to..from].CopyTo(cluster[(to + 1)..]);
        }
        else
        {
            cluster[(from + 1)..(to + 1)].CopyTo(cluster[from..]);
        }

        cluster[to] = moving;
    }

    /// <summary>Decomposes the dependent vowels with a canonical decomposition whose parts the face maps.</summary>
    private static void SplitVowels(ShapingBuffer buffer, FontFace face)
    {
        Span<int> parts = stackalloc int[MaxSplitParts];
        bool any = false;
        foreach (ref readonly GlyphInfo info in buffer.Info)
        {
            if (TrySplit(info.CodePoint, face, parts, out _))
            {
                any = true;
                break;
            }
        }

        if (!any)
        {
            return;
        }

        buffer.ClearOutput();
        while (buffer.Index < buffer.Count)
        {
            if (TrySplit(buffer.Current.CodePoint, face, parts, out int count) && buffer.CanGrow(count - 1))
            {
                for (int i = 0; i < count; i++)
                {
                    ref GlyphInfo part = ref buffer.OutputGlyph(0);
                    part.CodePoint = parts[i];
                    part.CombiningClass = UnicodeData.GetCanonicalCombiningClass(parts[i]);
                }

                buffer.SkipGlyph();
            }
            else
            {
                buffer.NextGlyph();
            }
        }

        buffer.SwapBuffers();
    }

    /// <summary>Gets the full canonical decomposition of a dependent vowel, when it has at least two parts and the face maps them all.</summary>
    private static bool TrySplit(int codePoint, FontFace face, Span<int> parts, out int count)
    {
        count = 0;
        if (UnicodeData.GetIndicSyllabicCategory(codePoint) != UcdIndicSyllabicCategory.VowelDependent
            || !Decompose(codePoint, parts, ref count)
            || count < 2)
        {
            return false;
        }

        for (int i = 0; i < count; i++)
        {
            if (!face.TryGetGlyph(parts[i], out _))
            {
                return false;
            }
        }

        return true;
    }

    private static bool Decompose(int codePoint, Span<int> parts, ref int count)
    {
        if (!UnicodeData.TryGetCanonicalDecomposition(codePoint, out ReadOnlySpan<int> mapping))
        {
            if (count >= parts.Length)
            {
                return false;
            }

            parts[count++] = codePoint;
            return true;
        }

        foreach (int part in mapping)
        {
            if (!Decompose(part, parts, ref count))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Puts a dotted circle before the mark of every defective cluster, in the mark's cluster.</summary>
    private static void InsertDottedCircles(ShapingBuffer buffer)
    {
        // The marks of one grapheme cluster, such as the parts of a split vowel, stand on one circle.
        int last = -1;
        buffer.ClearOutput();
        while (buffer.Index < buffer.Count)
        {
            ref GlyphInfo current = ref buffer.Current;
            if (ClusterTypeOf(current) == UseClusterType.Broken && current.Cluster != last && buffer.CanGrow(1))
            {
                last = current.Cluster;
                ref GlyphInfo circle = ref buffer.OutputGlyph(0);
                circle.CodePoint = DottedCircle;
                circle.CombiningClass = 0;
                circle.Indic.Category = (IndicCategory)(byte)UseCategories.Get(DottedCircle);
            }

            buffer.NextGlyph();
        }

        buffer.SwapBuffers();
    }

    /// <summary>
    /// Gives the glyphs of each cluster the mask of its topographical feature: the joining analysis runs on the first character of each
    /// cluster, the other characters standing in as transparent, and ZWJ and ZWNJ as themselves.
    /// </summary>
    private static void SetJoiningMasks(ShapingBuffer buffer, FeaturePlan plan, ReadOnlySpan<char> before, ReadOnlySpan<char> after)
    {
        Span<GlyphInfo> infos = buffer.Info;
        uint isol = plan.GetMask(s_isol);
        uint init = plan.GetMask(IndicFeatureTags.Init);
        uint medi = plan.GetMask(s_medi);
        uint fina = plan.GetMask(s_fina);
        if ((isol | init | medi | fina) == 0)
        {
            return;
        }

        int length = infos.Length;
        int[] codePoints = ArrayPool<int>.Shared.Rent(length);
        JoiningForm[] forms = ArrayPool<JoiningForm>.Shared.Rent(length);
        int[] joinedTo = ArrayPool<int>.Shared.Rent(length);
        try
        {
            for (int i = 0; i < length; i++)
            {
                int codePoint = infos[i].CodePoint;
                bool first = i == 0 || infos[i - 1].Indic.Syllable != infos[i].Indic.Syllable;
                codePoints[i] = first || codePoint is ZeroWidthJoiner or ZeroWidthNonJoiner ? codePoint : TransparentStandIn;
            }

            ArabicJoining.Analyze(codePoints.AsSpan(0, length), before, after, forms.AsSpan(0, length), joinedTo.AsSpan(0, length));
            uint mask = 0;
            for (int i = 0; i < length; i++)
            {
                if (i == 0 || infos[i - 1].Indic.Syllable != infos[i].Indic.Syllable)
                {
                    mask = forms[i] switch
                    {
                        JoiningForm.Isolated => isol,
                        JoiningForm.Final or JoiningForm.Final2 or JoiningForm.Final3 => fina,
                        JoiningForm.Medial or JoiningForm.Medial2 => medi,
                        JoiningForm.Initial => init,
                        _ => 0,
                    };
                }

                infos[i].Mask |= mask;
            }
        }
        finally
        {
            ArrayPool<int>.Shared.Return(codePoints);
            ArrayPool<JoiningForm>.Shared.Return(forms);
            ArrayPool<int>.Shared.Return(joinedTo);
        }
    }
}
