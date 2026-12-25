// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace PowerSharp.Ai.Translation;

/// <summary>A mark that came back, with its new text.</summary>
/// <param name="Mark">The mark of the segment.</param>
/// <param name="Text">The translation of a run; empty for the other kinds, whose text the model does not decide.</param>
internal sealed record TranslatedMark(SegmentMark Mark, string Text);

/// <summary>Reads the translation of a segment and refuses one that drops, repeats or invents a mark (FR-AIS-041, T39.11.02).</summary>
/// <remarks>The order of the marks may change, because the order of words does. The errors are for the model, which gets them with its answer.</remarks>
internal static partial class RunIdValidator
{
    private const int MaxErrors = 20;

    [GeneratedRegex("""\G<(?<name>r|f|br|x) id="(?<id>[0-9]{1,9})"\s*(?:/>|>(?<text>[^<]*)</\k<name>>)""", RegexOptions.CultureInvariant)]
    private static partial Regex Element();

    [GeneratedRegex("&(?:(?<name>amp|lt|gt|quot|apos)|#x(?<hex>[0-9A-Fa-f]{1,6})|#(?<number>[0-9]{1,7}));", RegexOptions.CultureInvariant)]
    private static partial Regex Entity();

    /// <summary>Reads the answer to a call that asked for several segments.</summary>
    /// <param name="segments">The segments that were asked for.</param>
    /// <param name="answer">The answer, which fits its schema.</param>
    /// <param name="translations">The marks of each segment, in the order of the segments; empty when there are errors.</param>
    /// <returns>The errors; none when each segment is there once with each of its marks.</returns>
    internal static IReadOnlyList<string> Read(IReadOnlyList<TranslationSegment> segments, JsonElement answer, out IReadOnlyList<IReadOnlyList<TranslatedMark>> translations)
    {
        ArgumentNullException.ThrowIfNull(segments);
        translations = [];
        var errors = new List<string>();
        var texts = new Dictionary<int, string>();
        var known = segments.Select(static segment => segment.Id).ToHashSet();
        foreach (JsonElement item in answer.GetProperty("segments").EnumerateArray())
        {
            int id = item.GetProperty("id").GetInt32();
            if (!known.Contains(id))
            {
                errors.Add(string.Create(CultureInfo.InvariantCulture, $"segment {id}: nobody asked for it."));
            }
            else if (!texts.TryAdd(id, item.GetProperty("text").GetString()!))
            {
                errors.Add(string.Create(CultureInfo.InvariantCulture, $"segment {id}: it is there more than once."));
            }
        }

        var read = new List<IReadOnlyList<TranslatedMark>>(segments.Count);
        foreach (TranslationSegment segment in segments)
        {
            if (!texts.TryGetValue(segment.Id, out string? text))
            {
                errors.Add(Error(segment, "it is missing."));
                continue;
            }

            errors.AddRange(Read(segment, text, out IReadOnlyList<TranslatedMark> marks));
            read.Add(marks);
        }

        if (errors.Count == 0)
        {
            translations = read;
        }

        return errors.Count > MaxErrors ? errors[..MaxErrors] : errors;
    }

    /// <summary>Reads a translation.</summary>
    /// <param name="segment">The segment that was asked for.</param>
    /// <param name="markup">The answer.</param>
    /// <param name="marks">The marks in the order of the answer; empty when there are errors.</param>
    /// <returns>The errors; none when the answer has each mark of the segment once.</returns>
    internal static IReadOnlyList<string> Read(TranslationSegment segment, string markup, out IReadOnlyList<TranslatedMark> marks)
    {
        ArgumentNullException.ThrowIfNull(segment);
        ArgumentNullException.ThrowIfNull(markup);
        marks = [];
        var errors = new List<string>();
        var found = new List<TranslatedMark>();
        var known = segment.Marks.ToDictionary(static mark => mark.Id);
        var seen = new HashSet<int>();
        int position = 0;
        while (position < markup.Length)
        {
            if (char.IsWhiteSpace(markup[position]))
            {
                // Line ends are layout of the answer. A space can be the one between two words, which would run together without it.
                if (markup[position] == ' ' && found is [.., { Mark.Kind: SegmentMarkKind.Run } last] && !last.Text.EndsWith(' '))
                {
                    found[^1] = last with { Text = last.Text + " " };
                }

                position++;
                continue;
            }

            Match element = Element().Match(markup, position);
            if (!element.Success)
            {
                // What follows cannot be told apart any more, so the marks that seem to be missing are not named.
                return [Error(segment, "there is text outside of the marks, a mark inside another one, or a mark that is not closed. Put all text into the <r> marks.")];
            }

            position += element.Length;
            int id = int.Parse(element.Groups["id"].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture);
            if (!known.TryGetValue(id, out SegmentMark? mark))
            {
                errors.Add(Error(segment, string.Create(CultureInfo.InvariantCulture, $"the mark {id} does not belong to this segment.")));
            }
            else if (!seen.Add(id))
            {
                errors.Add(Error(segment, string.Create(CultureInfo.InvariantCulture, $"the mark {id} is there more than once.")));
            }
            else if (element.Groups["name"].Value != TranslationSegment.NameOf(mark.Kind))
            {
                errors.Add(Error(segment, string.Create(CultureInfo.InvariantCulture, $"the mark {id} must be a <{TranslationSegment.NameOf(mark.Kind)}>.")));
            }
            else
            {
                string text = mark.Kind == SegmentMarkKind.Run ? Entity().Replace(element.Groups["text"].Value, Unescape) : string.Empty;
                if (!IsText(text))
                {
                    errors.Add(Error(segment, string.Create(CultureInfo.InvariantCulture, $"the text of the mark {id} has a line break or a control character. Line breaks are only where the <br> marks are.")));
                }

                if (HasNewOverride(mark, text))
                {
                    errors.Add(Error(segment, string.Create(CultureInfo.InvariantCulture, $"the text of the mark {id} has a character that changes the direction of text. Leave it out.")));
                }

                found.Add(new TranslatedMark(mark, text));
            }
        }

        foreach (SegmentMark mark in segment.Marks)
        {
            if (!seen.Contains(mark.Id))
            {
                errors.Add(Error(segment, string.Create(CultureInfo.InvariantCulture, $"the mark {mark.Id} is missing.")));
            }
        }

        if (errors.Count == 0 && found.All(static mark => string.IsNullOrWhiteSpace(mark.Text)))
        {
            errors.Add(Error(segment, "the translation has no text."));
        }

        if (errors.Count == 0)
        {
            marks = found;
        }

        return errors;
    }

    private static string Error(TranslationSegment segment, string message)
    {
        return "segment " + segment.Id.ToString(CultureInfo.InvariantCulture) + ": " + message;
    }

    private static string Unescape(Match entity)
    {
        if (entity.Groups["name"] is { Success: true } name)
        {
            return name.Value switch { "amp" => "&", "lt" => "<", "gt" => ">", "quot" => "\"", _ => "'" };
        }

        int value = entity.Groups["hex"] is { Success: true } hex
            ? int.Parse(hex.ValueSpan, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture)
            : int.Parse(entity.Groups["number"].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture);

        // What is no character is left as it is, as text.
        return Rune.TryCreate(value, out Rune rune) ? rune.ToString() : entity.Value;
    }

    // An embedding or an override makes text look different from what it is. A language needs none, so only the source can bring one.
    private static bool HasNewOverride(SegmentMark mark, string text)
    {
        return text.AsSpan().ContainsAnyInRange('\u202A', '\u202E') && !mark.Text.AsSpan().ContainsAnyInRange('\u202A', '\u202E');
    }

    // What a run can hold (FR-TXT-003, FR-TXT-004).
    private static bool IsText(string text)
    {
        ReadOnlySpan<char> rest = text;
        while (!rest.IsEmpty)
        {
            if (Rune.DecodeFromUtf16(rest, out Rune rune, out int length) != OperationStatus.Done
                || (Rune.IsControl(rune) && rune.Value != '\t')
                || rune.Value is 0x2028 or 0x2029 or 0xFFFE or 0xFFFF)
            {
                return false;
            }

            rest = rest[length..];
        }

        return true;
    }
}
