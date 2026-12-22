// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formatting;

namespace PowerSharp.RichText;

/// <content>The 3D slots (spec 11 section 3.3, FR-TXT-029).</content>
public sealed partial class TextBodyProperties
{
    private Scene3D? _scene3D;
    private Text3DSpec? _text3D;

    // What the file had beyond the records, such as omitted attributes and unknown children; it goes when the member is removed.
    private ThreeDReadDetails? _sceneDetails;
    private ThreeDReadDetails? _shapeDetails;

    /// <summary>Gets or sets the 3D scene of the text (<c>a:scene3d</c>), or <see langword="null"/> to inherit it.</summary>
    public Scene3D? Scene3D
    {
        get => _scene3D;
        set
        {
            if (value is null && _sceneDetails is not null)
            {
                _ = ModelProperty.Set(this, ref _sceneDetails, null);
            }

            _ = ModelProperty.Set(this, ref _scene3D, value);
        }
    }

    /// <summary>Gets or sets the 3D format of the text (<c>a:sp3d</c> or <c>a:flatTx</c>), or <see langword="null"/> to inherit it.</summary>
    public Text3DSpec? Text3D
    {
        get => _text3D;
        set
        {
            if (value is not Text3DSpec.Extruded && _shapeDetails is not null)
            {
                _ = ModelProperty.Set(this, ref _shapeDetails, null);
            }

            _ = ModelProperty.Set(this, ref _text3D, value);
        }
    }

    internal ThreeDReadDetails? SceneDetails => _sceneDetails;

    internal ThreeDReadDetails? ShapeDetails => _shapeDetails;

    internal void SetThreeDDetails(ThreeDReadDetails? scene, ThreeDReadDetails? shape)
    {
        _ = ModelProperty.Set(this, ref _sceneDetails, scene);
        _ = ModelProperty.Set(this, ref _shapeDetails, shape);
    }
}
