// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using PowerSharp.AgentInterface;

namespace PowerSharp.Agents;

/// <summary>
/// Says what a batch of the operation log did (FR-AGT-171). Only the names of the operations and the refs of slides are read, so no text of the deck and none of a model gets into
/// a summary.
/// </summary>
internal static class ChangeSummaryWriter
{
    private static readonly FrozenDictionary<string, ChangeKind> s_kinds = new Dictionary<ChangeKind, string>
    {
        [ChangeKind.SlidesAdded] = "addSlide duplicateSlide buildSlide importSlides startDeck",
        [ChangeKind.SlidesDeleted] = "deleteSlide",
        [ChangeKind.SlidesMoved] = "moveSlide moveSlidesToSection addSection renameSection deleteSection moveSection",
        [ChangeKind.SlidesHidden] = "setSlideHidden",
        [ChangeKind.Text] = "mergeTextBoxes setText insertText deleteText replaceText insertParagraph deleteParagraph moveParagraph mergeParagraphs splitParagraph insertField importXliff bindTemplate pseudoLocalize"
            + " insertMath setMath deleteMath convertLatexText convertMathToText",
        [ChangeKind.Notes] = "setNotes deleteNotes",
        [ChangeKind.AltText] = "setAltText setDecorative fixAltText",
        [ChangeKind.Arrangement] = "setBounds alignShapes distributeShapes setRotation setFlip setZOrder group ungroup scalePicture rerouteConnector fixReadingOrder mirrorForRtl",
        [ChangeKind.ElementsAdded] = "addShape addPicture addPlaceholder addTable addChart addChartShape addSmartArt addMedia addModel3D addOleObject addInk addZoom addActiveXControl"
            + " duplicateShape connectShapes convertTextToSmartArt importWorkbookTable importWorkbookChart",
        [ChangeKind.ElementsDeleted] = "deleteElement",
        [ChangeKind.Tables] = "setCells setCellFormat setColumnWidth setRowHeight insertRows insertColumns deleteRows deleteColumns mergeCells splitCell autoFitTable setTableStyle"
            + " setTableBackground fixTableHeaders",
        [ChangeKind.Charts] = "setChartData setChartExOptions setChartLayout setChartLines setChartOptions setChartStyle setChartText setChartTitle setChartType setAxis setLegend"
            + " setDataLabels setDataTable setErrorBars setPointFormat setPointValue setSeriesFormat setSeriesType addSeries deleteSeries moveSeries switchRowColumn refreshChartData"
            + " applyChartSummary removeTrendline setWorkbookCells embedWorkbook linkExternalWorkbook",
        [ChangeKind.Formatting] = "formatText highlightText copyFormat setFill setLine setEffects set3D setView3D setGeometry setCustomGeometry setShapeStyle setParagraphFormat setBullets"
            + " fixContrast setTextBodyFormat setTextStyle setAutofit fitText setBackground resetSlide setImageEffects cropImage replaceFont applyTypography setMathFormat setBlackWhiteMode setBackgroundGraphicsVisible",
        [ChangeKind.Design] = "applyLayout applyTheme applyDesign applyColorVariant applyBrandKit addLayout renameLayout deleteLayout deleteMaster removeUnusedLayouts removeUnusedMasters"
            + " renameTheme setThemeColors setThemeFonts setThemeFormatStyle setThemeOverride clearThemeOverride setColorMap convertColorsToTheme",
        [ChangeKind.Animation] = "setAnimation animateIntent moveAnimation removeAnimation clearAnimations setAnimationTiming setEffectBehaviors setMotionPath setTextBuild"
            + " normalizeTiming setTransition removeTransition applyTransitionToAll",
        [ChangeKind.Comments] = "addComment editComment deleteComment replyToComment resolveComment convertComments",
        [ChangeKind.Settings] = "setSlideSize resizeSlides setProperties setPresentationSettings setSlideShowSettings setViewProperties setFirstSlideNumber setHeaderFooter setLanguage"
            + " setTags addCustomShow updateCustomShow deleteCustomShow",
    }.SelectMany(static item => item.Value.Split(' ').Select(name => KeyValuePair.Create(name, item.Key))).ToFrozenDictionary(StringComparer.Ordinal);

    private static readonly FrozenDictionary<ChangeKind, string> s_words = new Dictionary<ChangeKind, string>
    {
        [ChangeKind.Other] = "changed the deck",
        [ChangeKind.SlidesAdded] = "added slides",
        [ChangeKind.SlidesDeleted] = "deleted slides",
        [ChangeKind.SlidesMoved] = "moved slides",
        [ChangeKind.SlidesHidden] = "hid or showed slides",
        [ChangeKind.Text] = "changed text",
        [ChangeKind.Notes] = "changed notes",
        [ChangeKind.AltText] = "changed alternative text",
        [ChangeKind.Arrangement] = "moved or resized elements",
        [ChangeKind.ElementsAdded] = "added elements",
        [ChangeKind.ElementsDeleted] = "deleted elements",
        [ChangeKind.Tables] = "changed tables",
        [ChangeKind.Charts] = "changed charts",
        [ChangeKind.Formatting] = "changed formatting",
        [ChangeKind.Design] = "changed the design",
        [ChangeKind.Animation] = "changed animations",
        [ChangeKind.Comments] = "changed comments",
        [ChangeKind.Settings] = "changed settings of the deck",
    }.ToFrozenDictionary();

    // The members of operations that name a slide, or something on one.
    private static readonly string[] s_targets = ["target", "targets", "slide", "slides", "shape", "shapes", "after", "before"];

    /// <summary>Reads what a batch did.</summary>
    /// <param name="operationsJson">The operations as the log has them.</param>
    internal static (IReadOnlyList<ChangeKind> Kinds, string Summary, IReadOnlyList<ElementRef> Slides, int? Snapshot) Read(string operationsJson)
    {
        using var document = JsonDocument.Parse(operationsJson);
        var kinds = new SortedSet<ChangeKind>(Comparer<ChangeKind>.Create(static (a, b) => Rank(a).CompareTo(Rank(b))));
        var slides = new List<ElementRef>();
        foreach (JsonElement operation in document.RootElement.EnumerateArray())
        {
            string? name = operation.TryGetProperty("op", out JsonElement op) ? op.GetString() : null;
            if (name == "importSlides" && operation.TryGetProperty("source", out JsonElement source) && source.TryGetProperty("handle", out JsonElement handle)
                && WorkspaceSnapshots.NumberOf(handle.GetString()) is { } number)
            {
                // The rest of the batch is what it takes to restore the snapshot.
                return ([ChangeKind.Restored], string.Create(CultureInfo.InvariantCulture, $"Restored snapshot {number}."), [], number);
            }

            _ = kinds.Add(name is not null && s_kinds.TryGetValue(name, out ChangeKind kind) ? kind : ChangeKind.Other);
            foreach (string member in s_targets)
            {
                if (operation.TryGetProperty(member, out JsonElement value))
                {
                    AddSlides(value, slides);
                }
            }
        }

        if (kinds.Count == 0)
        {
            _ = kinds.Add(ChangeKind.Other);
        }

        string text = string.Join(", ", kinds.Select(static kind => s_words[kind]));
        return ([.. kinds], char.ToUpperInvariant(text[0]) + text[1..] + ".", slides, null);
    }

    // What is not known says least and comes last.
    private static int Rank(ChangeKind kind)
    {
        return kind == ChangeKind.Other ? int.MaxValue : (int)kind;
    }

    private static void AddSlides(JsonElement value, List<ElementRef> slides)
    {
        if (value.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement item in value.EnumerateArray().Where(static item => item.ValueKind == JsonValueKind.String))
            {
                AddSlides(item, slides);
            }
        }
        else if (value.ValueKind == JsonValueKind.String && slides.Count < ChangeEntry.MaxSlides && ElementRef.TryParse(value.GetString(), out ElementRef? reference)
            && reference.Scope.Kind is RefScopeKind.Slide or RefScopeKind.Notes)
        {
            var slide = new ElementRef(RefScope.Slide(reference.Scope.Id));
            if (!slides.Contains(slide))
            {
                slides.Add(slide);
            }
        }
    }
}
