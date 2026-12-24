// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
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
    /// styles of PowerPoint are in it only when the file defines them or <see cref="EnsureBuiltIn"/> added them; a table can refer to any of them all the same, and a save
    /// writes the definitions that new and restyled tables use (FR-TBL-064).
    /// </summary>
    /// <remarks>The <c>a:tblStyleLst</c> element of the table styles part (ECMA-376 Part 1).</remarks>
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

        // The markup-compatibility values of the root of the part.
        internal Packaging.Mce.MceScope? Scope { get; set; }

        // The node of the root of the part, which keeps what the part holds between the styles.
        internal ModelNode Root => _settings;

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

        /// <summary>
        /// Adds the definition of a built-in style, to edit it or to give it to <see cref="AddCustom"/> as the style to copy. A table that refers to the built-in style does not need it.
        /// </summary>
        /// <param name="style">The style.</param>
        /// <returns>The definition in this collection; the one that is there already when there is one.</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="style"/> is not a member of the enumeration.</exception>
        public TableStyle EnsureBuiltIn(BuiltInTableStyle style)
        {
            ModelProperty.ThrowIfUndefined(style, nameof(style));
            if (Find(BuiltInTableStyleIds.IdOf(style)) is { } known)
            {
                return known;
            }

            TableStyle copy = BuiltInTableStyleCatalog.Get(style).CopyForImport();
            AttachLast(copy);
            return copy;
        }

        // The definitions that the collection lacks of the built-in styles of new and restyled tables, in the order of their first use (FR-TBL-064). A table that still has
        // the style of its file needs none, so that a save without edits changes nothing.
        internal IReadOnlyList<TableStyle> FindMissingBuiltIns()
        {
            var missing = new List<TableStyle>();
            foreach (SlideBase page in ImageUsageTracker.EnumeratePages(_presentation))
            {
                foreach (Shape shape in page.Shapes.Descendants())
                {
                    if (shape is Table { HasStyleOfFile: false } table && ReferencedId(table) is { } id && BuiltInTableStyleCatalog.Find(id) is { } style && Find(id) is null && !missing.Contains(style))
                    {
                        missing.Add(style);
                    }
                }
            }

            return missing;
        }

        private static Guid? ReferencedId(Table table)
        {
            return table.Style switch
            {
                TableStyleIdReference reference => reference.StyleId,
                BuiltInTableStyleReference builtIn => BuiltInTableStyleIds.IdOf(builtIn.Style),
                _ => null,
            };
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
                    Table table => ReferencedId(table) == id,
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

        /// <summary>Gets the table styles if the collection was created, without creating it.</summary>
        internal TableStyleCollection? TableStylesOrNull => System.Threading.Volatile.Read(ref _tableStyles);

        /// <summary>Gets the table styles of the presentation.</summary>
        public TableStyleCollection TableStyles => _tableStyles ?? System.Threading.Interlocked.CompareExchange(ref _tableStyles, new TableStyleCollection(this), null) ?? _tableStyles;
    }
}
