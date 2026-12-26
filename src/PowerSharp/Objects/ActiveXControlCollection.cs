

using System;
using System.Threading;
using PowerSharp.Formatting;
using PowerSharp.Objects;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.Objects
{
    /// <summary>The controls of a slide in file order (<c>p:controls</c>).</summary>
    public sealed partial class ActiveXControlCollection : ModelCollection<ActiveXControl>
    {
        internal ActiveXControlCollection(ModelNode owner)
            : base(owner)
        {
        }

        internal void Add(ActiveXControl control)
        {
            AttachLast(control);
        }
    }

    public sealed partial class ActiveXControlCollection
    {
        /// <summary>
        /// Adds a Windows Media Player control with a property bag of default values and a placeholder picture (FR-MED-134). Nothing is played or run.
        /// </summary>
        /// <param name="bounds">The position and size, with a size above zero.</param>
        /// <param name="url">The media that the control plays.</param>
        /// <returns>The control.</returns>
        /// <exception cref="ArgumentOutOfRangeException">The size is empty.</exception>
        /// <exception cref="InvalidOperationException">The slide is in no presentation.</exception>
        /// <remarks>Maps to <c>p:control</c> (ECMA-376 Part 1, PresentationML) and <c>ax:ocx</c> ([MS-OFFMACRO]).</remarks>
        public ActiveXControl AddWindowsMediaPlayer(Rect2D bounds, Uri url)
        {
            ArgumentNullException.ThrowIfNull(url);
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(bounds.Width.Emu, nameof(bounds));
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(bounds.Height.Emu, nameof(bounds));
            Presentation presentation = ((Slide)Owner).Presentation ?? throw new InvalidOperationException("A control is added to a slide of a presentation.");
            int number = 1;
            while (NameIsUsed("WindowsMediaPlayer" + number))
            {
                number++;
            }

            var control = new ActiveXControl(
                "WindowsMediaPlayer" + number,
                ActiveXClassIds.WindowsMediaPlayer,
                ActiveXPersistence.PropertyBag,
                new ShapeFrame(bounds.X, bounds.Y, bounds.Width, bounds.Height, default, false, false),
                WindowsMediaPlayerTemplate.Create(url.OriginalString, bounds.Size))
            {
                Fallback = new PictureFill(new Blip(presentation.Images.Add(WindowsMediaPlayerTemplate.CreatePicture()).Reference), null, new StretchMode(null)),
            };
            AttachAt(Count, control);
            return control;
        }

        /// <summary>Removes a control. A save leaves out its element, its parts and its VML shape (FR-MED-135).</summary>
        /// <param name="control">The control.</param>
        /// <returns><see langword="false"/> when the control is not of this slide.</returns>
        /// <remarks>Maps to <c>p:control</c> (ECMA-376 Part 1, PresentationML).</remarks>
        public bool Remove(ActiveXControl control)
        {
            ArgumentNullException.ThrowIfNull(control);
            return DetachItem(control);
        }

        private bool NameIsUsed(string name)
        {
            foreach (ActiveXControl control in this)
            {
                if (string.Equals(control.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }
    }
}

namespace PowerSharp
{
    /// <content>The controls (spec 15 section 4.9).</content>
    public sealed partial class Slide
    {
        private ActiveXControlCollection? _controls;

        /// <summary>Gets the ActiveX controls of the slide (FR-MED-130).</summary>
        /// <remarks>Maps to <c>p:controls</c> (ECMA-376 Part 1, PresentationML).</remarks>
        public ActiveXControlCollection Controls
        {
            get
            {
                ActiveXControlCollection? existing = Volatile.Read(ref _controls);
                if (existing is not null)
                {
                    return existing;
                }

                var created = new ActiveXControlCollection(this);
                return Interlocked.CompareExchange(ref _controls, created, null) ?? created;
            }
        }

        internal ActiveXControlCollection? ControlsOrNull => Volatile.Read(ref _controls);
    }
}
