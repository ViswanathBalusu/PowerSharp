

using System.Threading;
using PowerSharp.Objects;

namespace PowerSharp.Objects
{
    /// <summary>The controls of a slide in file order (<c>p:controls</c>).</summary>
    public sealed class ActiveXControlCollection : ModelCollection<ActiveXControl>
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
}

namespace PowerSharp
{
    /// <content>The controls (spec 15 section 4.9).</content>
    public sealed partial class Slide
    {
        private ActiveXControlCollection? _controls;

        /// <summary>Gets the ActiveX controls of the slide (FR-MED-130).</summary>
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
