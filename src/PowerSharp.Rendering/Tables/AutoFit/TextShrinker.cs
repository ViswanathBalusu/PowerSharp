// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.Equations;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Tables;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering.Tables;

/// <summary>Makes all text of a table smaller by one factor until the table is not higher than a target (FR-TBL-151).</summary>
internal sealed class TextShrinker
{
    // The scale falls from 1 in steps of 5%; whole steps keep it exact.
    private const int Steps = 20;
    private const long SizeUnit = 127;

    private readonly Table _table;
    private readonly long _minimum;
    private readonly List<Entry> _entries = [];

    private TextShrinker(Table table, Length minimum)
    {
        _table = table;
        _minimum = minimum.Emu;
        for (int row = 0; row < table.Rows.Count; row++)
        {
            for (int column = 0; column < table.Columns.Count; column++)
            {
                if (table[row, column].TextBody is { } body)
                {
                    AddEntries(body);
                }
            }
        }
    }

    internal static TextShrinkResult Shrink(Table table, long targetHeight, Length minimum, IFontProvider fonts, CancellationToken cancellationToken)
    {
        Length height = GetHeight(table, fonts, cancellationToken);
        if (height.Emu <= targetHeight + RowHeightSolver.Tolerance)
        {
            return new TextShrinkResult(Ratio.One, true, height);
        }

        var shrinker = new TextShrinker(table, minimum);
        int best = Steps;

        // The trials are no edits: only the final sizes are written as one change.
        DerivedUpdate? trial = table.Presentation is { } presentation ? DerivedUpdate.Begin(presentation) : null;
        try
        {
            for (int step = Steps - 1; step > 0 && height.Emu > targetHeight + RowHeightSolver.Tolerance && shrinker.CanShrink(best); step--)
            {
                shrinker.Write(step);
                height = GetHeight(table, fonts, cancellationToken);
                best = step;
            }
        }
        finally
        {
            shrinker.Restore();
            trial?.Dispose();
        }

        if (best < Steps)
        {
            using var batch = ChangeBatch.Begin(table);
            shrinker.Write(best);
        }

        return new TextShrinkResult(Ratio.FromFraction((double)best / Steps), height.Emu <= targetHeight + RowHeightSolver.Tolerance, height);
    }

    private static Length GetHeight(Table table, IFontProvider fonts, CancellationToken cancellationToken)
    {
        return TableLayoutEngine.Build(table, CellTextMeasurer.Create(fonts, cancellationToken: cancellationToken), cancellationToken).Layout.Size.Height;
    }

    private void AddEntries(TextBody body)
    {
        foreach (Paragraph paragraph in body.Paragraphs)
        {
            foreach (InlineItem item in paragraph.Items)
            {
                switch (item)
                {
                    case Run run:
                        Add(run.Properties, run.GetEffective().Size);
                        break;
                    case TextField field:
                        Add(field.Properties, field.GetEffective().Size);
                        break;
                    case LineBreak lineBreak:
                        Add(lineBreak.Properties, lineBreak.GetEffective().Size);
                        break;
                    case MathItem math:
                        // What has no size of its own follows the text around the equation.
                        math.ApplyFormat(properties =>
                        {
                            if (properties.Size is { } size)
                            {
                                Add(properties, size);
                            }
                        });
                        break;
                    default:
                        break;
                }
            }

            Add(paragraph.EndProperties, paragraph.GetEffectiveEndProperties().Size);
        }
    }

    private void Add(RunProperties properties, Length size)
    {
        _entries.Add(new Entry(properties, properties.Size, size.Emu));
    }

    private bool CanShrink(int step)
    {
        return _entries.Exists(entry => GetSize(entry, step) > Math.Min(_minimum, entry.Size));
    }

    // Text that is smaller than the minimum already keeps its size.
    private long GetSize(Entry entry, int step)
    {
        long scaled = (long)Math.Round((decimal)entry.Size * step / (Steps * SizeUnit), MidpointRounding.AwayFromZero) * SizeUnit;
        return Math.Max(scaled, Math.Min(_minimum, entry.Size));
    }

    private void Write(int step)
    {
        foreach (Entry entry in _entries)
        {
            entry.Properties.Size = new Length(GetSize(entry, step));
        }
    }

    private void Restore()
    {
        foreach (Entry entry in _entries)
        {
            entry.Properties.Size = entry.Declared;
        }
    }

    private readonly record struct Entry(RunProperties Properties, Length? Declared, long Size);
}
