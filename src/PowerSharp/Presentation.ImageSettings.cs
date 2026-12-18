// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Pictures;

namespace PowerSharp;

// The image settings of the presentation (spec 14 section 3.3, T14.01.07): a view over the declared values that PresentationSettings holds.
public sealed partial class Presentation
{
    /// <summary>
    /// Gets or sets what PowerPoint does with the pictures of the presentation when it saves it (SR-IMG-030 to SR-IMG-032). Never <see langword="null"/>; a presentation that declares
    /// nothing has the defaults of <see cref="Pictures.ImageSettings"/>.
    /// </summary>
    /// <remarks>
    /// <see cref="Pictures.ImageSettings.AutoCompressPictures"/> is the effective value of <see cref="PresentationSettings.AutoCompressPictures"/> of <see cref="Settings"/>.
    /// Assigning settings is one change of the presentation, or none when they are equal to the current ones. A member that is assigned its default is no longer declared,
    /// so a save leaves it out; a member that keeps its value also keeps whether the file declared it.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    public ImageSettings ImageSettings
    {
        get => new()
        {
            AutoCompressPictures = _settings.EffectiveAutoCompressPictures,
            DefaultTargetPpi = _settings.DefaultImageDpi,
            DiscardEditingData = _settings.DiscardImageEditData ?? false,
        };
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            ImageSettings current = ImageSettings;
            if (current == value)
            {
                return;
            }

            using var mutation = MutationScope.Begin(_versionStamp);
            _versionStamp.BeginBatch();
            try
            {
                if (value.AutoCompressPictures != current.AutoCompressPictures)
                {
                    _settings.AutoCompressPictures = value.AutoCompressPictures ? null : false;
                }

                _settings.DefaultImageDpi = value.DefaultTargetPpi;
                if (value.DiscardEditingData != current.DiscardEditingData)
                {
                    _settings.DiscardImageEditData = value.DiscardEditingData ? true : null;
                }
            }
            finally
            {
                _versionStamp.EndBatch(this, changed: false);
            }
        }
    }
}
