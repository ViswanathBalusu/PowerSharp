// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Fonts.OpenType;
using PowerSharp.Text.Unicode;

namespace PowerSharp.Text.Shaping;

/// <summary>
/// The Arabic shaper (chapter 12 sections 6.10.1 to 6.10.3, FR-LYT-170): joining forms for the scripts that join cursively, and the
/// mark reordering of UTR #53, on top of the default shaper.
/// </summary>
/// <remarks>
/// <para>
/// It serves the scripts chapter 12 section 6.10.2 lists for it (<see cref="Handles"/>): Arabic, Syriac, N'Ko, Mongolian, Mandaic,
/// Manichaean, Psalter Pahlavi, Adlam, Hanifi Rohingya, Sogdian, Old Uyghur and Chorasmian.
/// </para>
/// <para>
/// Features (<see cref="AddFeatures"/>), in the shaper's part of the plan, each in its own GSUB stage as the Microsoft Arabic and Syriac
/// specifications apply them one by one: <c>isol</c>, <c>fina</c>, <c>fin2</c>, <c>fin3</c>, <c>medi</c>, <c>med2</c> and <c>init</c>,
/// each only on the characters the joining analysis gave that form (<see cref="ArabicJoining"/>), then <c>rlig</c>, <c>rclt</c>,
/// <c>calt</c> and <c>mset</c>. The default plan puts <c>ccmp</c> and <c>locl</c> before them and the optional ligatures <c>clig</c> and
/// <c>liga</c> after them (chapter 12 section 6.10.3); positioning is the default stage (<c>kern</c>, <c>mark</c>, <c>mkmk</c>,
/// <c>curs</c>, <c>dist</c>). The run's feature settings apply as for the default shaper (<see cref="FeatureSettings"/>); the joining
/// features, <c>rlig</c>, <c>calt</c> and <c>mset</c> are never switched off.
/// </para>
/// <para>
/// Preprocessing: after normalization every maximal run of characters with a non-zero Canonical_Combining_Class is put in canonical
/// order and reordered by the Arabic Mark Transient Reordering Algorithm of UTR #53 (<see cref="ReorderMarks"/>); after mapping and
/// mirroring the joining analysis, which takes the text around the item into account, gives each character the mask of its joining
/// feature and makes the boundaries between joined characters unsafe to break (FR-LYT-150).
/// </para>
/// </remarks>
internal sealed class ArabicShaper : ScriptShaper
{
    /// <summary>The Canonical_Combining_Class of shadda (UTR #53, table 1).</summary>
    private const byte ShaddaClass = 33;

    /// <summary>The Canonical_Combining_Class of the marks below.</summary>
    private const byte BelowClass = 220;

    /// <summary>The Canonical_Combining_Class of the marks above.</summary>
    private const byte AboveClass = 230;

    /// <summary>The longest run of marks whose order flags live on the stack.</summary>
    private const int StackRunLimit = 256;

    /// <summary>The ISO 15924 codes of the scripts of the Arabic shaper (chapter 12 section 6.10.2).</summary>
    private static readonly ScriptTag[] s_scripts =
    [
        ScriptTag.Parse("Arab"),
        ScriptTag.Parse("Syrc"),
        ScriptTag.Parse("Nkoo"),
        ScriptTag.Parse("Mong"),
        ScriptTag.Parse("Mand"),
        ScriptTag.Parse("Mani"),
        ScriptTag.Parse("Phlp"),
        ScriptTag.Parse("Adlm"),
        ScriptTag.Parse("Rohg"),
        ScriptTag.Parse("Sogd"),
        ScriptTag.Parse("Ougr"),
        ScriptTag.Parse("Chrs"),
    ];

    /// <summary>The joining features, indexed by <see cref="JoiningForm"/> (none for <see cref="JoiningForm.None"/>).</summary>
    private static readonly uint[] s_joiningFeatures =
    [
        0,
        SfntTag.Make("isol"),
        SfntTag.Make("fina"),
        SfntTag.Make("fin2"),
        SfntTag.Make("fin3"),
        SfntTag.Make("medi"),
        SfntTag.Make("med2"),
        SfntTag.Make("init"),
    ];

    /// <summary>The joining forms in the order their features apply (chapter 12 section 6.10.3).</summary>
    private static readonly JoiningForm[] s_featureOrder =
    [
        JoiningForm.Isolated,
        JoiningForm.Final,
        JoiningForm.Final2,
        JoiningForm.Final3,
        JoiningForm.Medial,
        JoiningForm.Medial2,
        JoiningForm.Initial,
    ];

    private static readonly uint s_mset = SfntTag.Make("mset");

    private ArabicShaper()
    {
    }

    /// <summary>Gets the shaper.</summary>
    public static ArabicShaper Instance { get; } = new();

    /// <summary>Tells whether a script is shaped by the Arabic shaper (chapter 12 section 6.10.2).</summary>
    /// <param name="script">The script of the item.</param>
    /// <returns><see langword="true"/> for the scripts listed in the class remarks.</returns>
    public static bool Handles(ScriptTag script)
    {
        foreach (ScriptTag candidate in s_scripts)
        {
            if (candidate == script)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Adds the joining features, each in its own stage and only for the glyphs the analysis marks, then <c>rlig</c>, <c>rclt</c>, <c>calt</c> and <c>mset</c>.</summary>
    /// <param name="builder">The builder, after the <c>ccmp</c> and <c>locl</c> stage.</param>
    public override void AddFeatures(FeaturePlanBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        foreach (JoiningForm form in s_featureOrder)
        {
            builder.AddFeature(s_joiningFeatures[(int)form], FeatureFlags.None);
            builder.AddGsubPause();
        }

        builder.AddFeature(FeatureTags.Rlig);
        builder.AddGsubPause();
        builder.AddFeature(FeatureTags.Rclt);
        builder.AddGsubPause();
        builder.AddFeature(FeatureTags.Calt);
        builder.AddGsubPause();
        builder.AddFeature(s_mset);
    }

    /// <summary>Reorders the marks for rendering (UTR #53); see <see cref="ReorderMarks"/>.</summary>
    /// <param name="buffer">The buffer, in logical order.</param>
    /// <param name="face">The face.</param>
    public override void AfterNormalization(ShapingBuffer buffer, FontFace face)
    {
        ReorderMarks(buffer);
    }

    /// <summary>Without the text around the item: the item is taken as all there is.</summary>
    /// <param name="buffer">The mapped buffer.</param>
    /// <param name="face">The face.</param>
    /// <param name="plan">The feature plan.</param>
    public override void SetupMasks(ShapingBuffer buffer, FontFace face, FeaturePlan plan)
    {
        SetJoiningMasks(buffer, plan, [], []);
    }

    /// <summary>Runs the joining analysis, with the text around the item as context, and gives every glyph the mask of its joining feature.</summary>
    /// <param name="buffer">The mapped buffer, one glyph per character.</param>
    /// <param name="face">The face.</param>
    /// <param name="plan">The feature plan.</param>
    /// <param name="context">The text the item lies in, at <see cref="ShapingBuffer.TextStart"/> for <see cref="ShapingBuffer.TextLength"/> code units.</param>
    public override void SetupMasks(ShapingBuffer buffer, FontFace face, FeaturePlan plan, ReadOnlySpan<char> context)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        int start = Math.Min(buffer.TextStart, context.Length);
        int end = Math.Min(start + buffer.TextLength, context.Length);
        SetJoiningMasks(buffer, plan, context[..start], context[end..]);
    }

    /// <summary>
    /// Reorders the marks of the buffer for rendering (UTR #53, section 3.2): in every maximal run of characters with a non-zero
    /// Canonical_Combining_Class, after canonical ordering, the modifier combining marks that begin the marks of class 220 come first,
    /// then those that begin the marks of class 230, then the shaddas (class 33), then the other marks in canonical order.
    /// </summary>
    /// <param name="buffer">The buffer, outside a substitution pass.</param>
    /// <remarks>
    /// Every entry gets its <see cref="GlyphInfo.CombiningClass"/>. A run whose characters belong to several clusters has its clusters
    /// merged when its order changes. U+034F COMBINING GRAPHEME JOINER has class 0, so it ends a run and keeps the marks around it in the
    /// order written, as UTR #53 intends.
    /// </remarks>
    internal static void ReorderMarks(ShapingBuffer buffer)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        Span<GlyphInfo> info = buffer.Info;
        foreach (ref GlyphInfo glyph in info)
        {
            glyph.CombiningClass = UnicodeTables.GetCanonicalCombiningClass(glyph.CodePoint);
        }

        int start = 0;
        while (start < info.Length)
        {
            if (info[start].CombiningClass == 0)
            {
                start++;
                continue;
            }

            int end = start + 1;
            while (end < info.Length && info[end].CombiningClass != 0)
            {
                end++;
            }

            if (end - start > 1 && ReorderRun(info[start..end]))
            {
                buffer.MergeClusters(start, end);
            }

            start = end;
        }
    }

    /// <summary>
    /// Tells whether a character has the property Modifier_Combining_Mark (UTR #53 section 3.1; PropList.txt of UCD 17.0.0, the version
    /// the tables are generated from). UTR #53 keeps the set stable: characters join it only when they are encoded.
    /// </summary>
    /// <param name="codePoint">The character.</param>
    /// <returns><see langword="true"/> for U+0654, U+0655, U+0658, U+06DC, U+06E3, U+06E7, U+06E8, U+08CA, U+08CB, U+08CD to U+08CF, U+08D3 and U+08F3.</returns>
    internal static bool IsModifierCombiningMark(int codePoint)
    {
        return codePoint is 0x0654 or 0x0655 or 0x0658 or 0x06DC or 0x06E3 or 0x06E7 or 0x06E8
            or 0x08CA or 0x08CB or (>= 0x08CD and <= 0x08CF) or 0x08D3 or 0x08F3;
    }

    /// <summary>Reorders one run of marks; see <see cref="ReorderMarks"/>.</summary>
    /// <returns><see langword="true"/> when the order changed.</returns>
    private static bool ReorderRun(Span<GlyphInfo> run)
    {
        int length = run.Length;
        long[] keys = ArrayPool<long>.Shared.Rent(length);
        int[] order = ArrayPool<int>.Shared.Rent(length);
        bool[]? rentedTaken = length > StackRunLimit ? ArrayPool<bool>.Shared.Rent(length) : null;
        Span<bool> taken = rentedTaken is null ? stackalloc bool[StackRunLimit] : rentedTaken;
        taken = taken[..length];
        taken.Clear();
        try
        {
            // Canonical ordering: a stable sort by combining class (UAX #15), the index breaking ties.
            Span<long> sorted = keys.AsSpan(0, length);
            for (int i = 0; i < length; i++)
            {
                sorted[i] = ((long)run[i].CombiningClass << 32) | (uint)i;
            }

            sorted.Sort();

            // The leading modifier combining marks of the class 220 and the class 230 sequences, then the shaddas, then the rest.
            Span<int> target = order.AsSpan(0, length);
            int written = 0;
            TakeLeadingModifiers(run, sorted, BelowClass, target, taken, ref written);
            TakeLeadingModifiers(run, sorted, AboveClass, target, taken, ref written);
            for (int k = 0; k < length; k++)
            {
                int index = (int)(uint)sorted[k];
                if (!taken[k] && run[index].CombiningClass == ShaddaClass)
                {
                    taken[k] = true;
                    target[written++] = index;
                }
            }

            for (int k = 0; k < length; k++)
            {
                if (!taken[k])
                {
                    target[written++] = (int)(uint)sorted[k];
                }
            }

            bool changed = false;
            for (int i = 0; i < length && !changed; i++)
            {
                changed = target[i] != i;
            }

            if (changed)
            {
                GlyphInfo[] copy = ArrayPool<GlyphInfo>.Shared.Rent(length);
                run.CopyTo(copy);
                for (int i = 0; i < length; i++)
                {
                    run[i] = copy[target[i]];
                }

                ArrayPool<GlyphInfo>.Shared.Return(copy);
            }

            return changed;
        }
        finally
        {
            ArrayPool<long>.Shared.Return(keys);
            ArrayPool<int>.Shared.Return(order);
            if (rentedTaken is not null)
            {
                ArrayPool<bool>.Shared.Return(rentedTaken);
            }
        }
    }

    /// <summary>Appends the modifier combining marks that begin the sequence of a combining class, in canonical order, to the target order.</summary>
    private static void TakeLeadingModifiers(ReadOnlySpan<GlyphInfo> run, ReadOnlySpan<long> sorted, byte combiningClass, Span<int> target, Span<bool> taken, ref int written)
    {
        int k = 0;
        while (k < sorted.Length && run[(int)(uint)sorted[k]].CombiningClass != combiningClass)
        {
            k++;
        }

        for (; k < sorted.Length; k++)
        {
            int index = (int)(uint)sorted[k];
            if (run[index].CombiningClass != combiningClass || !IsModifierCombiningMark(run[index].CodePoint))
            {
                break;
            }

            taken[k] = true;
            target[written++] = index;
        }
    }

    /// <summary>Runs the joining analysis on the buffer and gives each glyph the mask of its joining feature.</summary>
    private static void SetJoiningMasks(ShapingBuffer buffer, FeaturePlan plan, ReadOnlySpan<char> before, ReadOnlySpan<char> after)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        ArgumentNullException.ThrowIfNull(plan);
        Span<GlyphInfo> info = buffer.Info;
        int length = info.Length;
        if (length == 0)
        {
            return;
        }

        Span<uint> masks = stackalloc uint[s_joiningFeatures.Length];
        for (int form = 1; form < masks.Length; form++)
        {
            masks[form] = plan.GetMask(s_joiningFeatures[form]);
        }

        int[] codePoints = ArrayPool<int>.Shared.Rent(length);
        JoiningForm[] forms = ArrayPool<JoiningForm>.Shared.Rent(length);
        int[] joinedTo = ArrayPool<int>.Shared.Rent(length);
        try
        {
            for (int i = 0; i < length; i++)
            {
                codePoints[i] = info[i].CodePoint;
            }

            ArabicJoining.Analyze(codePoints.AsSpan(0, length), before, after, forms.AsSpan(0, length), joinedTo.AsSpan(0, length));
            for (int i = 0; i < length; i++)
            {
                JoiningForm form = forms[i];
                if (form != JoiningForm.None)
                {
                    info[i].Mask |= masks[(int)form];
                }

                // Two joined characters: cutting between them would change the forms of both (FR-LYT-150).
                if (joinedTo[i] >= 0)
                {
                    SafeToBreak.Mark(buffer, joinedTo[i], i + 1, applied: true);
                }
            }

            // Mongolian free variation selectors belong to the form of their letter (FR-LYT-171).
            MongolianSupport.InheritFormMasks(buffer);
        }
        finally
        {
            ArrayPool<int>.Shared.Return(codePoints);
            ArrayPool<JoiningForm>.Shared.Return(forms);
            ArrayPool<int>.Shared.Return(joinedTo);
        }
    }
}
