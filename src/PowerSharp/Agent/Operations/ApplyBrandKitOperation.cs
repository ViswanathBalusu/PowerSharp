// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Lint.Rules;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Unicode;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Themes;

namespace PowerSharp.AgentInterface.Operations.Brand;

/// <summary>
/// Makes slides follow a brand kit (spec 40 section 12, FR-ENH-103): replaces fonts that are not allowed, snaps colors within the kit's
/// tolerance to the palette, snaps shape edges to the grid and moves titles to their place. What stays off brand is warned about
/// (<c>PSA4013</c>).
/// </summary>
public sealed record ApplyBrandKitOperation() : DeckOperation("applyBrandKit")
{
    /// <summary>Gets the brand kit as JSON: fonts, palette, tolerances, grid, logos and titles, lengths in points.</summary>
    public required JsonElement Kit { get; init; }

    /// <summary>Gets the refs of the slides or elements to fix, or <see langword="null"/> for every slide.</summary>
    public IReadOnlyList<string>? Targets { get; init; }
}

/// <summary>The operations of the brand kit.</summary>
internal sealed class BrandOperationModule : IOperationModule
{
    private BrandOperationModule()
    {
    }

    internal static BrandOperationModule Instance => LazyInitializer.EnsureInitialized(ref field, static () => new BrandOperationModule());

    public string Name => "PowerSharp.Brand";

    public IReadOnlyList<OperationDescriptor> Operations { get; } =
    [
        new OperationDescriptor<ApplyBrandKitOperation>(
            "applyBrandKit", "Deck", OperationFlags.Destructive | OperationFlags.Idempotent, BrandOperationJsonContext.Default.ApplyBrandKitOperation,
            static () => Schema("applyBrandKit"), ApplyBrandKitOperations.Validate, ApplyBrandKitOperations.Apply),
    ];

    private static JsonElement Schema(string name)
    {
        return AgentSchemas.TryGetText("operations/" + name, out string? text)
            ? JsonElement.Parse(text)
            : throw new InvalidOperationException("The schema of operation '" + name + "' is not embedded in the assembly.");
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(ApplyBrandKitOperation))]
internal sealed partial class BrandOperationJsonContext : JsonSerializerContext;

/// <summary>What the schema of <c>applyBrandKit</c> says beyond its types.</summary>
internal static class BrandSchemaConstraints
{
    internal static SchemaConstraints AddTo(SchemaConstraints core)
    {
        SchemaConstraint[] constraints =
        [
            new(typeof(ApplyBrandKitOperation), null, """{ "examples": [ { "op": "applyBrandKit", "kit": { "allowedFonts": [ "Aptos" ], "palette": [ "accent1", "#1F3864" ], "gridSpacing": 8 } } ] }"""),
            new(typeof(ApplyBrandKitOperation), "kit", """{ "type": "object", "description": "allowedFonts, palette (#RRGGBB or theme color names), colorTolerance (CIEDE2000, default 3), minFontSize, gridSpacing and snapTolerance in points, logos [imageSha256, required, placements [layout, area, minSize, maxSize]] and titles [layout, bounds, tolerance]; all optional." }"""),
            new(typeof(ApplyBrandKitOperation), "targets", """{ "minItems": 1, "description": "Refs of slides or of elements on slides; every slide when absent." }"""),
        ];

        return SchemaConstraints.Create(core.Definitions, [.. core.Constraints, .. constraints]);
    }
}

internal static class BrandSuggestion
{
    // The operation that lint suggests for one element, or null when the kit has a color that JSON cannot write.
    internal static DeckOperation[]? Apply(BrandKit kit, ElementRef target)
    {
        return BrandKitJson.Write(kit) is { } json ? [new ApplyBrandKitOperation { Kit = json, Targets = [target.ToString()] }] : null;
    }
}

internal static class ApplyBrandKitOperations
{
    private static readonly string[] s_rules = ["PSL4001", "PSL4002", "PSL4003", "PSL4004", "PSL4005"];

    public static void Validate(ApplyBrandKitOperation operation, ValidationContext context)
    {
        if (!BrandKitJson.TryRead(operation.Kit, out _, out string pointer, out string message))
        {
            context.Report("PSA4006", "/kit" + pointer, "The brand kit is invalid. " + message);
        }

        if (operation.Targets is not { } targets)
        {
            return;
        }

        if (targets.Count == 0)
        {
            context.Report(PsaCodes.ValueOutOfRange, "/targets", "A list of targets names at least one ref; omit targets to fix every slide.", null, ["1 or more refs"], "0", "Omit targets or give refs.");
        }

        for (int i = 0; i < targets.Count; i++)
        {
            _ = context.TryResolveTarget(targets[i], "/targets/" + i.ToString(CultureInfo.InvariantCulture), out ModelNode? _);
        }
    }

    public static void Apply(ApplyBrandKitOperation operation, ApplyContext context)
    {
        _ = BrandKitJson.TryRead(operation.Kit, out BrandKit? kit, out _, out _);
        if (kit is null)
        {
            return;
        }

        Presentation presentation = context.Presentation;
        ElementRef[]? targets = null;
        if (operation.Targets is { } texts)
        {
            targets = new ElementRef[texts.Count];
            for (int i = 0; i < targets.Length; i++)
            {
                targets[i] = ElementRef.Of(context.ResolveReference<ModelNode>(texts[i]));
            }
        }

        RefScopeSet? scope = targets is null ? null : new RefScopeSet(presentation, targets);
        var allowed = new HashSet<string>(kit.AllowedFonts, StringComparer.OrdinalIgnoreCase);
        foreach (Slide slide in presentation.Slides)
        {
            context.Scope.Cancellation.ThrowIfCancellationRequested();
            if (ElementRef.TryOf(slide, out ElementRef? slideRef))
            {
                new SlideFixer(context, kit, slide, slideRef, scope, allowed).Run();
            }
        }

        ReportRemaining(context, kit, targets);
    }

    // What the brand rules still find is what the operation cannot or may not fix.
    private static void ReportRemaining(ApplyContext context, BrandKit kit, ElementRef[]? targets)
    {
        var rules = new Dictionary<string, LintRuleSettings>(StringComparer.Ordinal);
        foreach (string rule in s_rules)
        {
            rules.Add(rule, new LintRuleSettings { Enabled = true });
        }

        var options = new LintOptions { BrandKit = kit, Rules = rules, OnlyEnabledRules = true, Scope = targets };
        foreach (LintFinding finding in new DeckLinter().Lint(context.Presentation, options, context.Scope.Cancellation).Findings)
        {
            string target = finding.Ref.ToString();
            context.ReportWarning("PSA4013", string.Empty, finding.RuleId + " stays on " + target + ". " + finding.Message, target);
        }
    }

    private sealed class SlideFixer(ApplyContext context, BrandKit kit, Slide slide, ElementRef slideRef, RefScopeSet? scope, HashSet<string> allowed)
    {
        private readonly EffectiveTheme _theme = slide.GetEffectiveTheme();

        public void Run()
        {
            SnapToGrid();
            MoveTitle();
            var snapper = new ColorSnapper(kit, _theme);
            foreach (Shape shape in BrandContent.Shapes(slide))
            {
                FixShape(shape, snapper);
            }
        }

        private ElementRef RefOf(Shape shape)
        {
            return shape.Id == 0 ? slideRef : slideRef.Append(RefStep.Shape(shape.Id));
        }

        private bool Covers(ElementRef reference)
        {
            return scope is null || scope.Contains(reference);
        }

        private void SnapToGrid()
        {
            if (kit.GridSpacing.Emu <= 0)
            {
                return;
            }

            foreach (Shape shape in new List<Shape>(GridSnapper.Judged(slide, kit)))
            {
                if (Covers(RefOf(shape))
                    && GridSnapper.WorstOffset(shape.GetSlideBounds(BoundsKind.Frame), kit.GridSpacing.Emu).Offset > GridSnapper.DefaultMaxOffset
                    && GridSnapper.TrySnap(shape, kit, out Rect2D snapped))
                {
                    Move(shape, snapped);
                }
            }
        }

        private void MoveTitle()
        {
            if (TitleRepositioner.TryFind(slide, kit, out Shape? title, out TitleRule? rule)
                && !title.IsHidden
                && Covers(RefOf(title))
                && !BrandContent.IsPositionLocked(title)
                && TitleRepositioner.Offset(title, rule) > rule.Tolerance.Emu)
            {
                Move(title, rule.Bounds);
            }
        }

        private void Move(Shape shape, Rect2D bounds)
        {
            ElementRef reference = RefOf(shape);
            context.ReportChanging(reference);
            var connectors = ConnectorChanges.Capture(context, [shape.Tree!], [shape]);
            shape.Transform = new DeclaredTransform(new Point2D(bounds.X, bounds.Y), new Size2D(bounds.Width, bounds.Height), null, null, null);
            context.ReportChanged(reference);
            connectors.Report(context);
        }

        private void FixShape(Shape shape, ColorSnapper snapper)
        {
            ElementRef shapeRef = RefOf(shape);
            bool changed = false;
            if (shape is AutoShape or Connector && Covers(shapeRef))
            {
                (Fill? fill, LineProperties? line) = Views.StyleContributor.FormatOf(shape, _theme);
                Fill? snappedFill = snapper.Snap(fill);
                Fill? snappedLine = snapper.Snap(line?.Fill);
                if (snappedFill is not null || snappedLine is not null)
                {
                    Changing();
                    ShapeFormat format = shape is AutoShape auto ? auto.Format : ((Connector)shape).Format;
                    if (snappedFill is not null)
                    {
                        format.Fill = snappedFill;
                    }

                    if (snappedLine is not null)
                    {
                        format.UpdateLine(declared => declared with { Fill = snappedLine });
                    }
                }
            }

            bool heading = shape.Placeholder is { Type: PlaceholderType.Title or PlaceholderType.CenteredTitle };
            foreach ((string text, EffectiveRunProperties effective, ElementRef target, InlineItem item) in new List<(string, EffectiveRunProperties, ElementRef, InlineItem)>(BrandContent.Text(shape, shapeRef)))
            {
                if (!Covers(target) || (item as Run)?.Properties is not { } properties && (properties = (item as TextField)?.Properties!) is null)
                {
                    continue;
                }

                if (allowed.Count > 0)
                {
                    foreach ((FontSlot slot, _, _) in FontFixer.Disallowed(text, effective, allowed))
                    {
                        Changing();
                        FontFixer.Set(properties, slot, FontFixer.Replacement(slot, heading, _theme, kit, allowed));
                    }
                }

                if (snapper.Snap(effective.Fill) is { } color)
                {
                    Changing();
                    properties.Fill = color;
                }
            }

            if (changed)
            {
                context.ReportChanged(shapeRef);
            }

            void Changing()
            {
                if (!changed)
                {
                    context.ReportChanging(shapeRef);
                    changed = true;
                }
            }
        }
    }
}
