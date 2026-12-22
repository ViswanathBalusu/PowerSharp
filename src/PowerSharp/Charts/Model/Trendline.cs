// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;

namespace PowerSharp.Charts;

/// <summary>The type of a trendline (<c>c:trendlineType</c>).</summary>
public enum TrendlineType
{
    /// <summary>Exponential.</summary>
    Exponential = 0,

    /// <summary>Linear.</summary>
    Linear = 1,

    /// <summary>Logarithmic.</summary>
    Logarithmic = 2,

    /// <summary>A moving average.</summary>
    MovingAverage = 3,

    /// <summary>A polynomial.</summary>
    Polynomial = 4,

    /// <summary>A power.</summary>
    Power = 5,
}

/// <summary>A trendline of a series (<c>c:trendline</c>, spec 16 section 3.11).</summary>
public sealed class Trendline : ChartElement
{
    private string? _name;
    private TrendlineType _type;
    private int _order = 2;
    private int _period = 2;
    private double _forward;
    private double _backward;
    private double? _intercept;
    private bool _displayEquation;
    private bool _displayRSquared;
    private TrendlineLabel? _label;
    private ChartElementFormat? _format;

    internal Trendline(TrendlineType type)
    {
        _type = type;
    }

    /// <summary>Gets or sets the name, or <see langword="null"/> for an automatic one such as "Linear (North)".</summary>
    public string? Name
    {
        get => _name;
        set => ModelProperty.Set(this, ref _name, value);
    }

    /// <summary>Gets or sets the type.</summary>
    public TrendlineType Type
    {
        get => _type;
        set => SetEnum(ref _type, value);
    }

    /// <summary>Gets or sets the order of a polynomial, from 2 to 6.</summary>
    public int Order
    {
        get => _order;
        set => SetInRange(ref _order, value, 2, 6);
    }

    /// <summary>Gets or sets the number of points of a moving average, from 2 to 255. A period with more points than the series is kept, and no line is drawn.</summary>
    public int Period
    {
        get => _period;
        set => SetInRange(ref _period, value, 2, 255);
    }

    /// <summary>Gets or sets how far the line goes on behind the last point, in units of the X axis.</summary>
    /// <exception cref="System.ArgumentOutOfRangeException">The value is negative or not finite.</exception>
    public double Forward
    {
        get => _forward;
        set
        {
            ErrorBars.ThrowIfInvalid(value);
            _ = ModelProperty.Set(this, ref _forward, value);
        }
    }

    /// <summary>Gets or sets how far the line starts before the first point, in units of the X axis.</summary>
    /// <exception cref="System.ArgumentOutOfRangeException">The value is negative or not finite.</exception>
    public double Backward
    {
        get => _backward;
        set
        {
            ErrorBars.ThrowIfInvalid(value);
            _ = ModelProperty.Set(this, ref _backward, value);
        }
    }

    /// <summary>Gets or sets where the line crosses the value axis, or <see langword="null"/> when it is computed.</summary>
    /// <exception cref="System.ArgumentOutOfRangeException">The value is not finite.</exception>
    public double? Intercept
    {
        get => _intercept;
        set
        {
            ThrowIfNotFinite(value);
            _ = ModelProperty.Set(this, ref _intercept, value);
        }
    }

    /// <summary>Gets or sets a value indicating whether the label has the equation.</summary>
    public bool DisplayEquation
    {
        get => _displayEquation;
        set => ModelProperty.Set(this, ref _displayEquation, value);
    }

    /// <summary>Gets or sets a value indicating whether the label has the coefficient of determination.</summary>
    public bool DisplayRSquared
    {
        get => _displayRSquared;
        set => ModelProperty.Set(this, ref _displayRSquared, value);
    }

    /// <summary>Gets the label, or <see langword="null"/> when it declares nothing. It shows when the equation or the coefficient is displayed.</summary>
    public TrendlineLabel? Label => _label;

    /// <summary>Gets the format of the line.</summary>
    public ChartElementFormat Format => Part(ref _format, static () => new ChartElementFormat());

    /// <summary>Gets the label, adding one when the trendline declares none.</summary>
    /// <returns>The label.</returns>
    public TrendlineLabel GetOrCreateLabel()
    {
        if (_label is null)
        {
            SetPart(ref _label, new TrendlineLabel());
        }

        return _label!;
    }

    /// <summary>Gets the name that the legend shows (spec 16 section 6.3).</summary>
    /// <returns>The name, or the automatic one.</returns>
    public string GetEffectiveName()
    {
        if (_name is not null)
        {
            return _name;
        }

        string series = " (" + ((Parent as ChartSeries)?.GetEffectiveName() ?? string.Empty) + ")";
        return _type switch
        {
            TrendlineType.Exponential => "Expon." + series,
            TrendlineType.Logarithmic => "Log." + series,
            TrendlineType.MovingAverage => _period.ToString(CultureInfo.InvariantCulture) + " per. Mov. Avg." + series,
            TrendlineType.Polynomial => "Poly." + series,
            TrendlineType.Power => "Power" + series,
            _ => "Linear" + series,
        };
    }

    internal void LoadLabel(TrendlineLabel? label)
    {
        SetPart(ref _label, label);
    }

    internal override ChartElement Copy(ChartCloner cloner)
    {
        var copy = new Trendline(_type)
        {
            _name = _name,
            _order = _order,
            _period = _period,
            _forward = _forward,
            _backward = _backward,
            _intercept = _intercept,
            _displayEquation = _displayEquation,
            _displayRSquared = _displayRSquared,
        };
        copy._label = cloner.Child(copy, _label);
        copy._format = cloner.Child(copy, _format);
        return copy;
    }
}

/// <summary>The label of a trendline (<c>c:trendlineLbl</c>).</summary>
public sealed class TrendlineLabel : ChartElement
{
    private ManualLayout? _layout;
    private ChartText? _text;
    private AxisNumberFormat? _numberFormat;
    private ChartElementFormat? _format;
    private ChartTextFormat? _textFormat;

    internal TrendlineLabel()
    {
    }

    /// <summary>Gets or sets the distance from the automatic position, or <see langword="null"/>.</summary>
    /// <exception cref="System.ArgumentException">The layout has the target <see cref="LayoutTarget.Inner"/>, or is not valid.</exception>
    public ManualLayout? Layout
    {
        get => _layout;
        set
        {
            ManualLayout.Validate(value);
            _ = ModelProperty.Set(this, ref _layout, value);
        }
    }

    /// <summary>Gets the text that replaces the computed one, or <see langword="null"/>.</summary>
    public ChartText? Text => _text;

    /// <summary>Gets or sets the number format of the computed text, or <see langword="null"/>.</summary>
    public AxisNumberFormat? NumberFormat
    {
        get => _numberFormat;
        set
        {
            AxisNumberFormat.Validate(value);
            _ = ModelProperty.Set(this, ref _numberFormat, value);
        }
    }

    /// <summary>Gets the format of the box.</summary>
    public ChartElementFormat Format => Part(ref _format, static () => new ChartElementFormat());

    /// <summary>Gets the text format.</summary>
    public ChartTextFormat TextFormat => Part(ref _textFormat, static () => new ChartTextFormat());

    internal ChartText EnsureText()
    {
        if (_text is null)
        {
            SetPart(ref _text, new ChartText());
        }

        return _text!;
    }

    internal override ChartElement Copy(ChartCloner cloner)
    {
        var copy = new TrendlineLabel { _layout = _layout, _numberFormat = _numberFormat };
        copy._text = cloner.Child(copy, _text);
        copy._format = cloner.Child(copy, _format);
        copy._textFormat = cloner.Child(copy, _textFormat);
        return copy;
    }
}
