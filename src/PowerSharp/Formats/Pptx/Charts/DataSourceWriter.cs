// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Charts;
using PowerSharp.Formats.Pptx.Charts.Extensions;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>Writes where the names, categories and values of a series come from, each reference with its cache (SR-CHM-042, SR-CHM-044, FR-CHM-067).</summary>
/// <remarks>
/// What the read kept inside a source belongs to the content that was read; it is written only as long as the model holds that content. A refresh of the caches from the workbook (T16.23.03) happens before the part is
/// written, on the model.
/// </remarks>
internal static class DataSourceWriter
{
    private static readonly string[] s_references = ["numRef", "strRef", "multiLvlStrRef"];
    private static readonly ChartSchema s_source = new("numRef|numLit|strRef|strLit|multiLvlStrRef");
    private static readonly ChartSchema s_numberReference = new("f", "numCache");
    private static readonly ChartSchema s_textReference = new("f", "strCache");
    private static readonly ChartSchema s_levelReference = new("f", "multiLvlStrCache");

    /// <summary>Adds the element of a dimension, such as <c>c:cat</c> or <c>c:val</c>.</summary>
    /// <param name="children">The children of the element that has the dimension.</param>
    /// <param name="name">The local name of the element.</param>
    /// <param name="values">The values, or <see langword="null"/>.</param>
    public static void Add(ChartChildren children, string name, ChartValues? values)
    {
        ArgumentNullException.ThrowIfNull(children);
        if (values is null || (values.Source == ChartValueSource.None && !children.WasRead(name)))
        {
            return;
        }

        ChartValueContent content = values.Content;
        ChartElement? kept = ReferenceEquals(content, values.ReadContent ?? ChartValueContent.Empty) ? values : null;
        children.Element(name, kept, s_source, own =>
        {
            string formula = content.Formula ?? string.Empty;
            switch (GetElement(content))
            {
                case ChartSourceElement.NumberReference:
                    own.Inline("numRef", s_numberReference, reference =>
                    {
                        AddFormula(reference, values, kept, formula);
                        CacheWriter.AddNumbers(reference, "numCache", content, kept);
                    });
                    break;
                case ChartSourceElement.NumberLiteral:
                    CacheWriter.AddNumbers(own, "numLit", content, kept);
                    break;
                case ChartSourceElement.StringReference:
                    own.Inline("strRef", s_textReference, reference =>
                    {
                        AddFormula(reference, values, kept, formula);
                        CacheWriter.AddTexts(reference, "strCache", content, kept);
                    });
                    break;
                case ChartSourceElement.StringLiteral:
                    CacheWriter.AddTexts(own, "strLit", content, kept);
                    break;
                case ChartSourceElement.MultiLevelReference:
                    own.Inline("multiLvlStrRef", s_levelReference, reference =>
                    {
                        AddFormula(reference, values, kept, formula);
                        CacheWriter.AddLevels(reference, content, kept);
                    });
                    break;
                default:
                    break;
            }
        });
    }

    /// <summary>Adds the <c>c:strRef</c> of a text.</summary>
    /// <param name="children">The children of <c>c:tx</c>.</param>
    /// <param name="text">The text, which is a reference.</param>
    public static void AddTextReference(ChartChildren children, ChartText text)
    {
        ArgumentNullException.ThrowIfNull(children);
        ArgumentNullException.ThrowIfNull(text);
        ChartValueContent content = text.ReadContent ?? ChartValueContent.OfTexts(text.Formula, text.HasCache ? 1 : 0, text.HasCache ? [text.PlainText] : []);
        children.Inline("strRef", s_textReference, reference =>
        {
            AddFormula(reference, text, text.ReadContent is null ? null : text, text.Formula ?? string.Empty);
            CacheWriter.AddTexts(reference, "strCache", content, text.ReadContent is null ? null : text);
        });
    }

    // PowerPoint writes the formula of a hidden series only in the extension of the reference. The range that an unedited reference has there as well stays.
    private static void AddFormula(ChartChildren reference, ChartElement owner, ChartElement? kept, string formula)
    {
        bool isHidden = owner.Parent is ChartSeries { IsFiltered: true };
        bool hadFormula = reference.WasRead("f");
        string? read = null;
        foreach (string name in s_references)
        {
            read ??= C15SeriesExtensions.GetFormula(kept?.KeptChildren.GetValueOrDefault(name));
        }

        if (!isHidden || hadFormula)
        {
            reference.Content("f", formula);
            reference.ReferenceFormula = hadFormula ? read : null;
        }
        else
        {
            reference.ReferenceFormula = formula;
        }
    }

    // The element of the file, or the one that fits an edited content.
    private static ChartSourceElement GetElement(ChartValueContent content)
    {
        if (content.Element != ChartSourceElement.None)
        {
            return content.Element;
        }

        bool isNumeric = content.Numbers is not null;
        return content.Source switch
        {
            ChartValueSource.None => ChartSourceElement.None,
            ChartValueSource.Reference => isNumeric ? ChartSourceElement.NumberReference : content.LevelCount > 1 ? ChartSourceElement.MultiLevelReference : ChartSourceElement.StringReference,
            _ => isNumeric ? ChartSourceElement.NumberLiteral : ChartSourceElement.StringLiteral,
        };
    }
}
