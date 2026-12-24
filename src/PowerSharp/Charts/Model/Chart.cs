// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using PowerSharp.Primitives.Values;
using PowerSharp.Themes;

namespace PowerSharp.Charts;

/// <summary>
/// A chart: the options of the chart space (<c>c:chartSpace</c>) and of the chart in it (<c>c:chart</c>), the plot area, the titles, the legend and the data (spec 16 section 3.3).
/// </summary>
/// <remarks>
/// <para>What the model does not hold, such as pivot content and print settings, is in <see cref="ModelNode.Preserved"/> of its element and survives a save (FR-CHM-007, FR-CHM-009).</para>
/// <para>
/// The members of spec 16 section 3.3 that other tasks own are added by them: the traits of the type (T16.18.01), type changes (T16.18.07), the style parts (S16.13), user shapes (S16.15), effective values (S16.16), summaries
/// (S16.27) and specifications (S16.28).
/// </para>
/// </remarks>
public sealed partial class Chart : ChartElement
{
    private bool _isChanged;
    private ChartTitle? _title;
    private bool _autoTitleDeleted;
    private Legend? _legend;
    private View3D? _view3D;
    private ChartSurface? _floor;
    private ChartSurface? _sideWall;
    private ChartSurface? _backWall;
    private ChartElementFormat? _format;
    private ChartTextFormat? _textFormat;
    private ChartStyle _style;
    private string? _styleToken;
    private ThemeOverride? _themeOverride;
    private ChartUserShapes? _userShapes;
    private ColorMap? _colorMapOverride;
    private ChartProtection? _protection;
    private bool _date1904;
    private string? _editingLanguage;
    private bool _roundedCorners = true;
    private bool _plotVisibleOnly = true;
    private BlanksDisplay _displayBlanksAs;
    private bool _showDataLabelsOverMaximum;
    private bool? _displayNotAvailableAsBlank;

    /// <summary>Initializes a detached chart with an empty plot area and the values that a chart part without options has (spec 16 table 5.14.1).</summary>
    /// <param name="kind">The kind.</param>
    internal Chart(ChartKind kind = ChartKind.Classic)
    {
        Kind = kind;
        PlotArea = Adopt(new PlotArea());
        Data = Adopt(new ChartData());
    }

    /// <summary>Gets the frame that holds the chart.</summary>
    /// <exception cref="InvalidOperationException">The chart has no frame yet.</exception>
    public ChartFrame Frame => Parent as ChartFrame ?? throw new InvalidOperationException("The chart is not in a frame.");

    /// <summary>Gets the kind of part that the chart is stored in.</summary>
    public ChartKind Kind { get; }

    /// <summary>
    /// Gets the type of the chart: the common type of its plotted series, <see cref="ChartType.Combination"/> when they differ, or <see cref="ChartType.Unknown"/> for a chart without series and for a configuration that no
    /// type stands for (spec 16 section 6.4).
    /// </summary>
    public ChartType Type => ChartTypeDeriver.GetType(this);

    /// <summary>Gets what the type of the chart has and allows.</summary>
    public ChartTypeTraits Traits => ChartTypes.GetTraits(Type);

    /// <summary>Gets the source of the data.</summary>
    public ChartData Data { get; }

    /// <summary>Gets the plot area with the chart groups and the axes.</summary>
    public PlotArea PlotArea { get; }

    /// <summary>
    /// Gets the plotted series of all groups in plot order: by <see cref="ChartSeries.Order"/>, then by the position of the group and of the series in it. Filtered series are left out (FR-CHM-002). The list is made on each
    /// read of the property and does not follow later changes.
    /// </summary>
    public IReadOnlyList<ChartSeries> Series => [.. PlotArea.GroupList.SelectMany(static group => group.SeriesList).Where(static series => !series.IsFiltered).OrderBy(static series => series.Order)];

    /// <summary>Gets the title (<c>c:title</c>), or <see langword="null"/> when the chart has no title element; see <see cref="GetEffectiveTitle"/> for the text that shows.</summary>
    public ChartTitle? Title => _title;

    /// <summary>Gets or sets a value indicating whether the automatic title was removed (<c>c:autoTitleDeleted</c>). When it is <see langword="false"/>, a chart with one series and no title shows the name of the series.</summary>
    public bool AutoTitleDeleted
    {
        get => _autoTitleDeleted;
        set => ModelProperty.Set(this, ref _autoTitleDeleted, value);
    }

    /// <summary>Gets the legend, or <see langword="null"/> when the chart has none.</summary>
    public Legend? Legend => _legend;

    /// <summary>Gets the view of a 3D chart. Its members are <see langword="null"/> when the file has none.</summary>
    public View3D View3D => Part(ref _view3D, static () => new View3D());

    /// <summary>Gets the floor of a 3D chart. A 2D chart keeps it without using it.</summary>
    public ChartSurface Floor => Part(ref _floor, static () => new ChartSurface());

    /// <summary>Gets the side wall of a 3D chart. A 2D chart keeps it without using it.</summary>
    public ChartSurface SideWall => Part(ref _sideWall, static () => new ChartSurface());

    /// <summary>Gets the back wall of a 3D chart. A 2D chart keeps it without using it.</summary>
    public ChartSurface BackWall => Part(ref _backWall, static () => new ChartSurface());

    /// <summary>Gets the format of the chart area (<c>c:chartSpace/c:spPr</c>).</summary>
    public ChartElementFormat Format => Part(ref _format, static () => new ChartElementFormat());

    /// <summary>Gets the text format that the text of the chart inherits (<c>c:chartSpace/c:txPr</c>).</summary>
    public ChartTextFormat TextFormat => Part(ref _textFormat, static () => new ChartTextFormat());

    /// <summary>Gets or sets the numbered style (<c>c14:style</c>, <c>c:style</c>). A number of a file that is out of range is written back as it is and counts as <see cref="ChartStyle.Default"/> (FR-CHM-004).</summary>
    public ChartStyle Style
    {
        get => _style;
        set
        {
            if (value == _style && _styleToken is null)
            {
                return;
            }

            ModelProperty.WillSet(this, ref _styleToken);
            _styleToken = null;
            ModelProperty.WillSet(this, ref _style);
            _style = value;
            OnChanged(ChangeKind.Property);
        }
    }

    /// <summary>Gets the theme components that the chart brings along (<c>themeOverride</c> part), or <see langword="null"/>.</summary>
    /// <remarks>A save writes the part only when the override was changed; else the part is copied as it was read.</remarks>
    public ThemeOverride? ThemeOverride => _themeOverride;

    /// <summary>Gets the shapes drawn on the chart (<c>c:userShapes</c>), or <see langword="null"/> when it has none. <see cref="GetOrCreateUserShapes"/> gives it some.</summary>
    public ChartUserShapes? UserShapes => _userShapes;

    // What a save writes for the theme override as read.
    internal byte[] ThemeOverrideAsRead { get; set; } = [];

    /// <summary>Gets or sets the color map of the chart (<c>c:clrMapOvr</c>), or <see langword="null"/> when that of the page applies.</summary>
    /// <exception cref="InvalidOperationException">The map belongs to another element; assign a clone.</exception>
    public ColorMap? ColorMapOverride
    {
        get => _colorMapOverride;
        set => SetPart(ref _colorMapOverride, value);
    }

    /// <summary>Gets or sets the locks of the user interface, or <see langword="null"/> when the chart declares none.</summary>
    public ChartProtection? Protection
    {
        get => _protection;
        set => ModelProperty.Set(this, ref _protection, value);
    }

    /// <summary>Gets or sets a value indicating whether dates count from 1904 (<c>c:date1904</c>).</summary>
    public bool Date1904
    {
        get => _date1904;
        set
        {
            // The flag and the workbook change as one.
            using var batch = ChangeBatch.Begin(this);
            if (ModelProperty.Set(this, ref _date1904, value))
            {
                Data.ApplyDateSystem();
            }
        }
    }

    /// <summary>Gets or sets the language that the chart was edited in (<c>c:lang</c>), or <see langword="null"/>. The text of a file is kept as it is.</summary>
    /// <exception cref="ArgumentException">The value is not a well-formed language tag of BCP 47.</exception>
    public string? EditingLanguage
    {
        get => _editingLanguage;
        set
        {
            if (value is not null && !LanguageTag.IsWellFormed(value))
            {
                throw new ArgumentException("The value is not a well-formed language tag (BCP 47).", nameof(value));
            }

            _ = ModelProperty.Set(this, ref _editingLanguage, value);
        }
    }

    /// <summary>Gets or sets a value indicating whether the chart area has rounded corners (<c>c:roundedCorners</c>). It is <see langword="true"/> for a file without the element, as PowerPoint reads it.</summary>
    public bool RoundedCorners
    {
        get => _roundedCorners;
        set => ModelProperty.Set(this, ref _roundedCorners, value);
    }

    /// <summary>Gets or sets a value indicating whether hidden cells are left out (<c>c:plotVisOnly</c>).</summary>
    public bool PlotVisibleOnly
    {
        get => _plotVisibleOnly;
        set => ModelProperty.Set(this, ref _plotVisibleOnly, value);
    }

    /// <summary>Gets or sets how missing values are drawn (<c>c:dispBlanksAs</c>).</summary>
    public BlanksDisplay DisplayBlanksAs
    {
        get => _displayBlanksAs;
        set => SetEnum(ref _displayBlanksAs, value);
    }

    /// <summary>Gets or sets a value indicating whether values above the maximum of the axis have labels (<c>c:showDLblsOverMax</c>).</summary>
    public bool ShowDataLabelsOverMaximum
    {
        get => _showDataLabelsOverMaximum;
        set => ModelProperty.Set(this, ref _showDataLabelsOverMaximum, value);
    }

    /// <summary>Gets or sets a value indicating whether <c>#N/A</c> is drawn like a missing value (<c>c16r3:dispNaAsBlank</c>), or <see langword="null"/> when the chart does not say.</summary>
    public bool? DisplayNotAvailableAsBlank
    {
        get => _displayNotAvailableAsBlank;
        set => ModelProperty.Set(this, ref _displayNotAvailableAsBlank, value);
    }

    /// <summary>Gets a value indicating whether the chart belongs to a pivot table (<c>c:pivotSource</c>). It is drawn from its caches like any other chart (FR-CHM-007).</summary>
    public bool IsPivotChart { get; internal set; }

    /// <summary>Gets a value indicating whether the chart part could be read. When it could not, the chart is empty and the part is kept as it is.</summary>
    public bool IsReadable { get; internal set; } = true;

    /// <summary>Gets a value indicating whether the chart was edited since it was read. A transaction that is rolled back puts the old value back.</summary>
    internal bool IsChanged => _isChanged;

    /// <summary>Gets or sets the parts of the file that the chart was read from, or <see langword="null"/>.</summary>
    internal Formats.Pptx.Charts.ChartPartSet? Parts { get; set; }

    /// <summary>Gets or sets the nodes that hold preserved content since the read, for the inventory of the presentation.</summary>
    internal ImmutableArray<ModelNode> PreservedHolders { get; set; } = [];

    /// <summary>Gets the style value of the file that is out of range, for the writer, or <see langword="null"/>.</summary>
    internal string? StyleToken => _styleToken;

    /// <inheritdoc/>
    internal override string DiagnosticName => "Chart";

    /// <summary>Gives the chart a title with a text, in the place of the one it has.</summary>
    /// <param name="text">The text; a line break starts a new paragraph.</param>
    /// <returns>The title.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    public ChartTitle SetTitle(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        using var batch = ChangeBatch.Begin(this);
        ChartTitle title = ShowAutomaticTitle();
        title.SetText(text);
        return title;
    }

    /// <summary>Gives the chart a title element whose text is automatic (spec 16 section 6.7), or makes the text of its title automatic.</summary>
    /// <returns>The title.</returns>
    public ChartTitle ShowAutomaticTitle()
    {
        using var batch = ChangeBatch.Begin(this);
        AutoTitleDeleted = false;
        if (_title is null)
        {
            SetPart(ref _title, new ChartTitle());
        }
        else
        {
            _title.SetAutomatic();
        }

        return _title!;
    }

    /// <summary>Removes the title, also the automatic one (FR-CHM-122).</summary>
    public void RemoveTitle()
    {
        using var batch = ChangeBatch.Begin(this);
        SetPart(ref _title, null);
        AutoTitleDeleted = true;
    }

    /// <summary>Gets the text of the title that shows (spec 16 section 6.7).</summary>
    /// <returns>The text, or <see langword="null"/> when no title shows.</returns>
    public string? GetEffectiveTitle()
    {
        if (_title is not null)
        {
            return _title.GetEffectiveText();
        }

        // An extended chart has a title only when the file has the element.
        IReadOnlyList<ChartSeries> series = _autoTitleDeleted || Kind == ChartKind.Extended ? [] : Series;
        return series.Count == 1 ? series[0].GetEffectiveName() : null;
    }

    /// <summary>Gets the shapes drawn on the chart, and gives the chart an empty drawing first when it has none. A save makes the part of the drawing once it has a shape.</summary>
    /// <returns>The user shapes.</returns>
    /// <exception cref="InvalidOperationException">The chart is an extended one, which has no user shapes, or the chart or its drawing part could not be read.</exception>
    public ChartUserShapes GetOrCreateUserShapes()
    {
        if (_userShapes is null)
        {
            if (Kind == ChartKind.Extended)
            {
                throw new InvalidOperationException("An extended chart cannot have user shapes.");
            }

            if (!IsReadable || Parts?.Find(Formats.Pptx.Charts.ChartPartFamily.ChartUserShapes)?.Part is not null)
            {
                throw new InvalidOperationException("The " + (IsReadable ? "drawing of the chart" : "chart") + " could not be read, so it is kept as it is and takes no shapes.");
            }

            SetPart(ref _userShapes, new ChartUserShapes { Source = Formats.Pptx.Charts.ChartDrawingSource.CreateNew(ChartLimits.Of(this)) });
        }

        return _userShapes!;
    }

    /// <summary>Shows the legend.</summary>
    /// <param name="position">Where it is.</param>
    /// <returns>The legend.</returns>
    public Legend ShowLegend(LegendPosition position = LegendPosition.Right)
    {
        ModelProperty.ThrowIfUndefined(position, nameof(position));
        if (_legend is null)
        {
            SetPart(ref _legend, new Legend(position));
        }
        else
        {
            _legend.Position = position;
        }

        return _legend!;
    }

    /// <summary>Removes the legend.</summary>
    public void HideLegend()
    {
        SetPart(ref _legend, null);
    }

    /// <summary>Keeps a style value of the file that is out of range. The style is then <see cref="ChartStyle.Default"/>.</summary>
    /// <param name="token">The value as written.</param>
    internal void LoadStyleToken(string token)
    {
        _style = ChartStyle.Default;
        _styleToken = token;
    }

    /// <summary>Takes the language of the file, whatever it is.</summary>
    /// <param name="language">The text.</param>
    internal void LoadEditingLanguage(string? language)
    {
        _editingLanguage = language;
    }

    /// <summary>Takes the title of the file.</summary>
    /// <param name="title">The title.</param>
    internal void LoadTitle(ChartTitle? title)
    {
        SetPart(ref _title, title);
    }

    /// <summary>Takes the legend of the file.</summary>
    /// <param name="legend">The legend.</param>
    internal void LoadLegend(Legend? legend)
    {
        SetPart(ref _legend, legend);
    }

    internal void LoadUserShapes(ChartUserShapes? userShapes)
    {
        SetPart(ref _userShapes, userShapes);
    }

    /// <summary>Takes the theme override of the file.</summary>
    /// <param name="themeOverride">The override.</param>
    internal void LoadThemeOverride(ThemeOverride? themeOverride)
    {
        SetPart(ref _themeOverride, themeOverride);
    }

    /// <summary>Tells the chart that it holds what its part holds. The reader calls it last.</summary>
    internal void MarkLoaded()
    {
        _isChanged = false;
    }

    internal void SetChanged()
    {
        // Undoing a change restores the flag itself: the notifications of the restored values must not set it again.
        if (!_isChanged && PresentationVersion.Find(this) is not { IsReplaying: true })
        {
            ModelJournal.UnversionedFieldChanging(this, ref _isChanged);
            _isChanged = true;
        }
    }

    internal override ChartElement Copy(ChartCloner cloner)
    {
        var copy = new Chart(Kind, cloner.Clone(PlotArea), cloner.Clone(Data))
        {
            _isChanged = _isChanged,
            _autoTitleDeleted = _autoTitleDeleted,
            _style = _style,
            _styleToken = _styleToken,
            _protection = _protection,
            _date1904 = _date1904,
            _editingLanguage = _editingLanguage,
            _roundedCorners = _roundedCorners,
            _plotVisibleOnly = _plotVisibleOnly,
            _displayBlanksAs = _displayBlanksAs,
            _showDataLabelsOverMaximum = _showDataLabelsOverMaximum,
            _displayNotAvailableAsBlank = _displayNotAvailableAsBlank,
            IsPivotChart = IsPivotChart,
            IsOffice2007 = IsOffice2007,
            HasOffice2010Style = HasOffice2010Style,
            IsReadable = IsReadable,
            Parts = Parts,
            ThemeOverrideAsRead = ThemeOverrideAsRead,
        };
        CopyExtended(copy, cloner);
        copy._title = cloner.Child(copy, _title);
        copy._legend = cloner.Child(copy, _legend);
        copy._view3D = cloner.Child(copy, _view3D);
        copy._floor = cloner.Child(copy, _floor);
        copy._sideWall = cloner.Child(copy, _sideWall);
        copy._backWall = cloner.Child(copy, _backWall);
        copy._format = cloner.Child(copy, _format);
        copy._textFormat = cloner.Child(copy, _textFormat);
        CopyStyleParts(cloner, copy);
        copy._userShapes = cloner.Child(copy, _userShapes);
        if (_colorMapOverride is not null)
        {
            copy._colorMapOverride = copy.Adopt(_colorMapOverride.Clone());
        }

        if (_themeOverride is not null)
        {
            copy._themeOverride = copy.Adopt(ChartCloner.CopyThemeOverride(_themeOverride));
        }

        return copy;
    }

    private Chart(ChartKind kind, PlotArea plotArea, ChartData data)
    {
        Kind = kind;
        PlotArea = Adopt(plotArea);
        Data = Adopt(data);
    }
}
