// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Immutable;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using PowerSharp.Pictures;
using PowerSharp.Shapes;
using PowerSharp.Tables;

namespace PowerSharp.Tables
{
    /// <summary>
    /// The styles of the table styles part (<c>/ppt/tableStyles.xml</c>), and the style of new tables (spec 13 section 3.3, FR-TBL-065, FR-TBL-067). The built-in
    /// styles of PowerPoint are in it only when the file defines them.
    /// </summary>
    public sealed class TableStyleCollection : ModelCollection<TableStyle>
    {
        private readonly Settings _settings = new();
        private readonly Presentation _presentation;

        internal TableStyleCollection(Presentation owner)
            : base(owner)
        {
            _presentation = owner;
            _settings.AttachTo(owner);
        }

        /// <summary>Gets or sets the style of new tables (<c>a:tblStyleLst@def</c>); Medium Style 2 - Accent 1 when the file names none.</summary>
        public Guid DefaultStyleId
        {
            get => _settings.DefaultStyleId;
            set => _settings.DefaultStyleId = value;
        }

        // Elements of the part that are not styles of the model, written back after the styles.
        internal ImmutableArray<string> ExtraXml { get; set; } = [];

        private Guid _readDefault = BuiltInTableStyleIds.IdOf(BuiltInTableStyle.MediumStyle2Accent1);
        private ImmutableArray<TableStyle> _read = [];

        // Whether the collection is as it was read, so that the part it was read from may be saved unchanged.
        internal bool IsAsRead
        {
            get
            {
                if (DefaultStyleId != _readDefault || Count != _read.Length)
                {
                    return false;
                }

                for (int i = 0; i < Count; i++)
                {
                    if (!ReferenceEquals(this[i], _read[i]) || !this[i].IsAsRead)
                    {
                        return false;
                    }
                }

                return true;
            }
        }

        internal void MarkAsRead()
        {
            _readDefault = DefaultStyleId;
            _read = [.. this];
        }

        /// <summary>Finds a style by its identifier.</summary>
        /// <param name="styleId">The identifier.</param>
        /// <returns>The style, or <see langword="null"/>.</returns>
        public TableStyle? Find(Guid styleId)
        {
            foreach (TableStyle style in this)
            {
                if (style.StyleId == styleId)
                {
                    return style;
                }
            }

            return null;
        }

        /// <summary>Adds a custom style, empty or as a copy of another style.</summary>
        /// <param name="name">The name.</param>
        /// <param name="basedOn">The style to copy, or <see langword="null"/>.</param>
        /// <returns>The new style, whose identifier follows from the identifier seed of the presentation and the name (SR-TBL-038).</returns>
        /// <exception cref="ArgumentException"><paramref name="name"/> is <see langword="null"/> or empty.</exception>
        public TableStyle AddCustom(string name, TableStyle? basedOn = null)
        {
            ArgumentException.ThrowIfNullOrEmpty(name);
            var style = new TableStyle(NewId(name), name);
            if (basedOn is not null)
            {
                style.CopyFrom(basedOn);
            }

            AttachLast(style);
            return style;
        }

        /// <summary>Removes a style that no table refers to.</summary>
        /// <param name="style">The style.</param>
        /// <exception cref="ArgumentNullException"><paramref name="style"/> is <see langword="null"/>.</exception>
        /// <exception cref="ArgumentException">The style is not in this collection.</exception>
        /// <exception cref="InvalidOperationException">A table refers to the style.</exception>
        public void Remove(TableStyle style)
        {
            ArgumentNullException.ThrowIfNull(style);
            if (!Contains(style))
            {
                throw new ArgumentException("The style is not in the collection.", nameof(style));
            }

            foreach (SlideBase page in ImageUsageTracker.EnumeratePages(_presentation))
            {
                if (IsReferenced(page.Shapes.Shapes, style.StyleId))
                {
                    throw new InvalidOperationException("A table refers to the style; give it another style first.");
                }
            }

            _ = DetachItem(style);
        }

        private static bool IsReferenced(ShapeCollection shapes, Guid id)
        {
            foreach (Shape shape in shapes)
            {
                bool refers = shape switch
                {
                    Table { Style: TableStyleIdReference reference } => reference.StyleId == id,
                    Table { Style: BuiltInTableStyleReference builtIn } => BuiltInTableStyleIds.IdOf(builtIn.Style) == id,
                    GroupShape group => IsReferenced(group.Shapes, id),
                    _ => false,
                };
                if (refers)
                {
                    return true;
                }
            }

            return false;
        }

        private Guid NewId(string name)
        {
            Span<byte> hash = stackalloc byte[32];
            Span<byte> seed = stackalloc byte[16];
            _ = _presentation.Ids.Seed.TryWriteBytes(seed, bigEndian: true, out _);
            for (int attempt = 0; ; attempt++)
            {
                byte[] text = Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"tableStyle:{attempt}:{name}"));
                byte[] input = [.. seed, .. text];
                _ = SHA256.HashData(input, hash);

                // Marked as a version 8 (custom) GUID.
                hash[6] = (byte)((hash[6] & 0x0F) | 0x80);
                hash[8] = (byte)((hash[8] & 0x3F) | 0x80);
                var id = new Guid(hash[..16], bigEndian: true);
                if (Find(id) is null && !BuiltInTableStyleIds.TryFind(id, out _))
                {
                    return id;
                }
            }
        }

        private sealed class Settings : ModelNode
        {
            private Guid _defaultStyleId = BuiltInTableStyleIds.IdOf(BuiltInTableStyle.MediumStyle2Accent1);

            public Guid DefaultStyleId
            {
                get => _defaultStyleId;
                set => _ = ModelProperty.Set(this, ref _defaultStyleId, value);
            }
        }
    }
}

namespace PowerSharp
{
    public sealed partial class Presentation
    {
        private TableStyleCollection? _tableStyles;

        /// <summary>Gets the table styles of the presentation.</summary>
        public TableStyleCollection TableStyles => _tableStyles ?? System.Threading.Interlocked.CompareExchange(ref _tableStyles, new TableStyleCollection(this), null) ?? _tableStyles;
    }
}
