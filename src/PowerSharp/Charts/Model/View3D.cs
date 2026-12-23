// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Charts;

/// <summary>The view of a 3D chart (<c>c:view3D</c>). A member that is <see langword="null"/> depends on the type of the chart (spec 16 section 6.1).</summary>
public sealed class View3D : ChartElement
{
    private int? _rotationX;
    private int? _rotationY;
    private int? _heightPercent;
    private int? _depthPercent;
    private bool? _rightAngleAxes;
    private int? _perspective;

    internal View3D()
    {
    }

    /// <summary>
    /// Gets a value indicating whether the file has the element or gets it when it is saved: it was read, whatever it says, or a member is declared. An element without members is not the same as none: PowerPoint
    /// draws the chart with right angles and without rotations then, and with a view of its own when the element is missing.
    /// </summary>
    public bool IsDeclared => WasPresent || _rotationX is not null || _rotationY is not null || _heightPercent is not null || _depthPercent is not null || _rightAngleAxes is not null || _perspective is not null;

    /// <summary>Gets or sets a value indicating whether the file had the element.</summary>
    internal bool WasPresent { get; set; }

    /// <summary>Gets or sets the rotation about the horizontal axis in degrees, from -90 to 90.</summary>
    public int? RotationX
    {
        get => _rotationX;
        set => SetInRange(ref _rotationX, value, -90, 90);
    }

    /// <summary>Gets or sets the rotation about the vertical axis in degrees, from 0 to 360.</summary>
    public int? RotationY
    {
        get => _rotationY;
        set => SetInRange(ref _rotationY, value, 0, 360);
    }

    /// <summary>Gets or sets the height in percent of the width, from 5 to 500.</summary>
    public int? HeightPercent
    {
        get => _heightPercent;
        set => SetInRange(ref _heightPercent, value, 5, 500);
    }

    /// <summary>Gets or sets the depth in percent of the width, from 20 to 2000.</summary>
    public int? DepthPercent
    {
        get => _depthPercent;
        set => SetInRange(ref _depthPercent, value, 20, 2000);
    }

    /// <summary>Gets or sets a value indicating whether the axes are at right angles, without perspective.</summary>
    public bool? RightAngleAxes
    {
        get => _rightAngleAxes;
        set => ModelProperty.Set(this, ref _rightAngleAxes, value);
    }

    /// <summary>Gets or sets the perspective as the file has it, from 0 to 240: twice the field of view in degrees.</summary>
    public int? Perspective
    {
        get => _perspective;
        set => SetInRange(ref _perspective, value, 0, 240);
    }

    internal override ChartElement Copy(ChartCloner cloner)
    {
        return new View3D
        {
            WasPresent = WasPresent,
            _rotationX = _rotationX,
            _rotationY = _rotationY,
            _heightPercent = _heightPercent,
            _depthPercent = _depthPercent,
            _rightAngleAxes = _rightAngleAxes,
            _perspective = _perspective,
        };
    }
}
