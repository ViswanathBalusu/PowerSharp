// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Threading;

namespace PowerSharp.AgentInterface.Lint.Rules;

/// <summary>
/// The lint rules of the core package that need no rendering (spec 38 section 7, FR-AIX-050): the generic rules of chapter 38 and the
/// core rules of the chapters whose model is in this assembly. The module is the one place where core rules are listed.
/// </summary>
/// <remarks>
/// To add rules, write them in a file of this folder with an <c>All</c> list of <see cref="ILintRule"/>, as <see cref="TitleRules"/> has, and
/// add that list to <see cref="Rules"/>: one line, nothing is discovered by reflection (NFR-AIX-003). The registry refuses two rules with
/// the same code, so a duplicate fails at the first use of <see cref="LintRuleRegistry.Core"/>.
/// </remarks>
internal sealed class CoreLintModule : ILintRuleModule
{
    private CoreLintModule()
    {
    }

    /// <summary>Gets the one instance.</summary>
    internal static CoreLintModule Instance => LazyInitializer.EnsureInitialized(ref field, static () => new CoreLintModule());

    /// <inheritdoc/>
    public string Name => "PowerSharp";

    /// <inheritdoc/>
    public IReadOnlyList<ILintRule> Rules { get; } =
    [
        .. TitleRules.All,
        .. DocumentRules.All,
        .. ReadingOrderRule.All,
        .. ExternalLinkRules.All,
        .. ContentRules.All,
        .. AccessibilityRules.All,
        .. SmartArt.SmartArtStructureRules.All,
        .. SmartArt.SmartArtContentRules.All,
        .. Equations.CoreMathRules.All,
        .. Tables.CoreTableRules.All,
        .. Shapes.ShapeRules.All,
        .. Style.StyleRules.All,
        .. Writing.TextRules.All,
        .. Charts.ChartLintRules.All,
        .. PackageRules.All,
        new MacroFormatRule(),
        new PreservedContentLossRule(),
        new LoadRepairsRule(),
        new StrictCompatibilityRule(),
        new ExternalRelationshipsRule(),
        .. SecurityLintRules.All,
        .. VbaLintRules.All,
        .. PptTargetLintRules.All,
        .. OdfTargetLintRules.All,
        .. Importing.ImportLintRules.All,
        .. ThemeRules.All,
        .. Animations.AnimationVolumeRules.All,
        .. Animations.TransitionRules.All,
        .. Animations.AnimationStructureRules.All,
        .. Animations.MorphRule.All,
        .. Animations.ReadingOrderRule.All,
        .. Fonts.CoreFontRules.All,
        new FontFamilyRule(),
        new PaletteRule(),
        new LogoLintRule(),
        new GridLintRule(),
        new TitlePositionLintRule(),
        new Pictures.MissingImageRule(),
        new Pictures.LinkedImageRule(),
        new Pictures.OversizedImageRule(),
        new Pictures.SvgFallbackRule(),
        new Pictures.CroppedDataRule(),
        new Pictures.LimitedFormatRule(),
        new RenderCostRule(),
        new OversizedPictureRule(),
        new DeckSizeRule(),
        .. CompressionRules.All,
        .. SecurityScanning.SecurityLintRules.All,
        .. Inspection.InspectionLintRules.All,
        new Disclosure.AiDisclosureRule(),
        new Localization.ManualBreakRule(),
        new Export.HiddenLinkTargetRule(),
        new Export.ForbiddenLinkSchemeRule(),
        new Export.MissingLanguageRule(),
        new Export.MissingDocumentTitleRule(),
        new Export.EmbeddedFilesForbiddenRule(),
        new Export.MediaNotExportedRule(),
        new Export.UnsupportedTransitionRule(),
        new Export.OfflineMediaRule(),
        new Export.MarkdownFlavorRule(),
    ];
}
