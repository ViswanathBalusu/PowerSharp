// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Threading;
using PowerSharp.Formatting;
using PowerSharp.Objects;

namespace PowerSharp.Objects
{
    /// <summary>
    /// Draws the posters of 3D models (FR-MED-207). The rendering package has one; register it with <see cref="PowerSharp.Presentation.Model3DPosterRenderer"/>.
    /// </summary>
    public interface IModel3DPosterRenderer
    {
        /// <summary>Draws a model as its frame shows it.</summary>
        /// <param name="frame">The frame; its view, its lights and its size count.</param>
        /// <param name="cancellationToken">Cancels the drawing.</param>
        /// <returns>An image file in a format that <c>Presentation.Images</c> takes, or <see langword="null"/> for a model that the renderer cannot draw.</returns>
        ReadOnlyMemory<byte>? RenderPoster(Model3DFrame frame, CancellationToken cancellationToken);
    }
}

namespace PowerSharp
{
    /// <content>The renderer of the posters of 3D models (spec 15 section 4.13).</content>
    public sealed partial class Presentation
    {
        /// <summary>
        /// Gets or sets what draws the posters of 3D models at a save, or <see langword="null"/> (the default) to keep the stored ones. Only posters that no longer show the model are drawn: those with
        /// <see cref="Model3DFrame.IsPosterStale"/>, and the placeholders of models that were added without a poster. It is not saved.
        /// </summary>
        public IModel3DPosterRenderer? Model3DPosterRenderer { get; set; }

        private void RefreshModelPosters(CancellationToken cancellationToken)
        {
            if (Model3DPosterRenderer is not { } renderer)
            {
                return;
            }

            // Setting a poster does not change the shapes, but a renderer is code of others.
            foreach (Model3DFrame frame in GetPages().SelectMany(static page => page.Shapes.Descendants()).OfType<Model3DFrame>().Where(static frame => frame.NeedsPoster).ToArray())
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (renderer.RenderPoster(frame, cancellationToken) is { IsEmpty: false } image)
                {
                    frame.Poster = new PictureFill(new Blip(Images.Add(image).Reference), null, new StretchMode(null));
                }
            }
        }
    }
}
