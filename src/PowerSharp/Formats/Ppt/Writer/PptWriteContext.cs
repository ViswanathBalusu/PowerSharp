// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Ppt.Tables;
using PowerSharp.Primitives.Operations;
using PowerSharp.Shapes;
using PowerSharp.Tables;

namespace PowerSharp.Formats.Ppt.Writer;

/// <summary>What the writers of a save share: the presentation, the options, the plan of the pages, the fonts, the text styles and the shape identifiers.</summary>
internal sealed class PptWriteContext : IDisposable
{
    private readonly Dictionary<PptPageEntry, TextStyleLevels> _styles = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<PptPageEntry, (uint Title, uint Body)> _masterShapes = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<uint, Shape> _shapesOfMasters = [];
    private readonly Dictionary<Table, TableGroupWriter> _tables = new(ReferenceEqualityComparer.Instance);
    private readonly TextMasterStyleWriter _styleWriter;

    /// <summary>Initializes a new instance of the <see cref="PptWriteContext"/> class.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="options">The options of the save.</param>
    /// <param name="scope">The operation.</param>
    /// <param name="plan">The pages.</param>
    /// <param name="stage">Writes the content that is not document, page or text.</param>
    /// <param name="services">The services of the other packages, or <see langword="null"/> for none.</param>
    /// <param name="losses">Receives what the writers cannot write, or <see langword="null"/> for the diagnostics of the scope.</param>
    /// <param name="forms">What stands for the shapes without records, or <see langword="null"/> to find it here.</param>
    internal PptWriteContext(Presentation presentation, PptSaveOptions options, OperationScope scope, PptWritePlan plan, PptContentStage stage, LayoutServices? services = null, PptWriteLosses? losses = null, FrameForms? forms = null)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(stage);
        Presentation = presentation;
        Options = options;
        Scope = scope;
        Plan = plan;
        Stage = stage;
        Services = services ?? LayoutServices.None;
        Losses = losses ?? new PptWriteLosses(scope.Diagnostics);
        Forms = forms ?? new FrameForms(presentation, services, options.LossPolicy, scope.Cancellation);
        Keeper = new RoundTripKeeper(scope);
        var converter = new TextValueConverter(Fonts, stage.GetBulletPicture, options.LossPolicy == ConversionLossPolicy.DropAndReport);
        Text = new PptTextWriter(converter, stage, Forms.GetText);
        _styleWriter = new TextMasterStyleWriter(presentation, converter);
        foreach (PptPageEntry page in plan.Of(PptPageRole.MainMaster, PptPageRole.HandoutMaster))
        {
            Fonts.AddHints(page.Page.GetEffectiveTheme().Fonts);
        }

        // The fonts of the default style come first, as in the files of PowerPoint.
        Defaults = _styleWriter.CreateDefaults();
    }

    /// <summary>Gets the presentation.</summary>
    internal Presentation Presentation { get; }

    /// <summary>Gets the options of the save.</summary>
    internal PptSaveOptions Options { get; }

    /// <summary>Gets the operation.</summary>
    internal OperationScope Scope { get; }

    /// <summary>Gets the pages.</summary>
    internal PptWritePlan Plan { get; }

    /// <summary>Gets the writer of the other content.</summary>
    internal PptContentStage Stage { get; }

    /// <summary>Gets the services of the other packages.</summary>
    internal LayoutServices Services { get; }

    /// <summary>Gets the receiver of the losses that the writers find.</summary>
    internal PptWriteLosses Losses { get; }

    /// <summary>Gets what stands for the shapes that the format has no records for.</summary>
    internal FrameForms Forms { get; }

    /// <summary>Gets the shapes of groups that the file does not get.</summary>
    internal HashSet<Shape> Omitted { get; } = new(ReferenceEqualityComparer.Instance);

    /// <summary>Gets what keeps the round-trip payloads that were read.</summary>
    internal RoundTripKeeper Keeper { get; }

    /// <summary>Gets the fonts that the records name.</summary>
    internal FontTableBuilder Fonts { get; } = new();

    /// <summary>Gets the writer of texts.</summary>
    internal PptTextWriter Text { get; }

    /// <summary>Gets the shape identifiers of the drawings.</summary>
    internal ShapeIdAllocator ShapeIds { get; } = new();

    /// <summary>Gets the default text style.</summary>
    internal TextStyleLevels Defaults { get; }

    /// <summary>Gives what the text of a page inherits in the file.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The values of its main master.</returns>
    internal TextStyleLevels GetStyles(PptPageEntry page)
    {
        ArgumentNullException.ThrowIfNull(page);
        PptPageEntry owner = page.Styles;
        if (!_styles.TryGetValue(owner, out TextStyleLevels? styles))
        {
            styles = owner.Page is SlideMaster master ? _styleWriter.Create(master) : Defaults;
            _styles.Add(owner, styles);
        }

        return styles;
    }

    /// <summary>Gets the identifiers that the shapes of the pages have in the file. The drawing of a page fills them in.</summary>
    internal Dictionary<Shape, uint> FileShapeIds { get; } = new(ReferenceEqualityComparer.Instance);

    /// <summary>Gets the shapes that stand for a table.</summary>
    /// <param name="table">The table.</param>
    /// <returns>The shapes, planned once for each table.</returns>
    internal TableGroupWriter GetTable(Table table)
    {
        ArgumentNullException.ThrowIfNull(table);
        if (!_tables.TryGetValue(table, out TableGroupWriter? group))
        {
            group = TableGroupWriter.Create(table);
            _tables.Add(table, group);
        }

        return group;
    }

    /// <summary>Writes the text records of the document environment.</summary>
    /// <param name="writer">The writer, in the environment.</param>
    internal void WriteEnvironmentText(RecordWriter writer)
    {
        _styleWriter.WriteEnvironment(writer, Defaults);
    }

    /// <summary>Gives the page that a slide or layout names as its master in the file.</summary>
    /// <param name="page">The page.</param>
    /// <returns>For a slide its content or title master, else the main master; <see langword="null"/> for none.</returns>
    internal PptPageEntry? GetMaster(PptPageEntry page)
    {
        ArgumentNullException.ThrowIfNull(page);
        return page.Role switch
        {
            PptPageRole.Slide => Plan.Find((page.Page as Slide)?.Layout) ?? page.Master,
            PptPageRole.Notes => Plan.FindSingle(PptPageRole.NotesMaster),
            PptPageRole.TitleMaster => page.Master,
            _ => null,
        };
    }

    /// <summary>Gets the shape that an identifier of <see cref="FindMasterShape"/> belongs to.</summary>
    /// <param name="shapeId">The identifier.</param>
    /// <returns>The shape, or <see langword="null"/>.</returns>
    internal Shape? GetMasterShape(uint shapeId)
    {
        return _shapesOfMasters.GetValueOrDefault(shapeId);
    }

    /// <summary>Notes the title and the body of a master, which the placeholders of its slides name.</summary>
    /// <param name="page">The master.</param>
    /// <param name="type">What the text of the shape is.</param>
    /// <param name="shapeId">The identifier of the shape.</param>
    /// <param name="shape">The shape.</param>
    internal void AddMasterShape(PptPageEntry page, PptTextType type, uint shapeId, Shape shape)
    {
        ArgumentNullException.ThrowIfNull(page);
        _shapesOfMasters[shapeId] = shape;
        (uint title, uint body) = _masterShapes.GetValueOrDefault(page);
        bool isTitle = type is PptTextType.Title or PptTextType.CenterTitle;
        _masterShapes[page] = isTitle ? (title == 0 ? shapeId : title, body) : type == PptTextType.Other ? (title, body) : (title, body == 0 ? shapeId : body);
    }

    /// <summary>Finds the shape of the master that a placeholder follows.</summary>
    /// <param name="page">The page of the placeholder.</param>
    /// <param name="type">What the text of the placeholder is.</param>
    /// <returns>The identifier, or 0 for none.</returns>
    internal uint FindMasterShape(PptPageEntry page, PptTextType type)
    {
        if (GetMaster(page) is not { } master)
        {
            return 0;
        }

        (uint title, uint body) = _masterShapes.GetValueOrDefault(master);
        return type is PptTextType.Title or PptTextType.CenterTitle ? title : body;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        Keeper.Dispose();
    }
}
