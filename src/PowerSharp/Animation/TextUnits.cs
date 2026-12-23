// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Animation;

/// <summary>Counts the words and letters of an animated text as PowerPoint does, to know how long an effect takes that goes through them (corpus/animation/presets/README.md).</summary>
internal static class TextUnits
{
    /// <summary>Counts the parts of the text that an effect goes through.</summary>
    /// <param name="effect">The effect; it is on a page.</param>
    /// <param name="unit">The parts.</param>
    /// <returns>Their number, 0 when the effect animates no text.</returns>
    public static int Count(TimeNode effect, IterationUnit unit)
    {
        if (unit == IterationUnit.Element || BehaviorTargets.Resolve(effect) is not ShapeTarget target || effect.FindAncestor<SlideBase>()?.Shapes.FindById(target.ShapeId) is not AutoShape { TextBody: { } body })
        {
            return 0;
        }

        IEnumerable<Paragraph> paragraphs = target.Sub switch
        {
            null => body.Paragraphs,
            ParagraphRangeSubTarget range => body.Paragraphs.Skip((int)Math.Min(range.Start, int.MaxValue)).Take((int)Math.Min((long)range.End - range.Start + 1, int.MaxValue)),
            _ => [],
        };
        return paragraphs.Select(AgentText.GetText).Sum(text => unit == IterationUnit.Word ? CountWords(text) : CountLetters(text));
    }

    /// <summary>Counts words. Signs around a word are a part of their own, and signs inside it, as in "a-b" and "3.5", are not.</summary>
    /// <param name="text">The text.</param>
    /// <returns>Their number.</returns>
    public static int CountWords(string text)
    {
        int count = 0;
        bool? wasSign = null;
        for (int i = 0; i < text.Length; i++)
        {
            if (char.IsWhiteSpace(text[i]))
            {
                wasSign = null;
                continue;
            }

            bool isInside = text[i] is '-' or '\'' or '\u2019' or '.' or ',' && wasSign == false && i + 1 < text.Length && !IsSign(text[i + 1]) && !char.IsWhiteSpace(text[i + 1]);
            bool isSign = IsSign(text[i]) && !isInside;
            count += isSign == wasSign ? 0 : 1;
            wasSign = isSign;
        }

        return count;
    }

    private static int CountLetters(string text)
    {
        int count = 0;
        TextElementEnumerator elements = StringInfo.GetTextElementEnumerator(text);
        while (elements.MoveNext())
        {
            count += char.IsWhiteSpace(text[elements.ElementIndex]) ? 0 : 1;
        }

        return count;
    }

    private static bool IsSign(char character)
    {
        return char.IsPunctuation(character) || char.IsSymbol(character);
    }
}
