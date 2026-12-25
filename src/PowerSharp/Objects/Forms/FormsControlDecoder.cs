// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.IO;
using System.Text;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Objects.Forms;

/// <summary>
/// Decodes the persisted properties of the Microsoft Forms 2.0 controls ([MS-OFORMS] sections 2.1 to 2.5, FR-MED-132). The binary data itself is never changed.
/// </summary>
/// <remarks>
/// The properties have the names of [MS-OFORMS] section 2.5, with the ones that <c>VariousPropertyBits</c> holds listed on their own, and the values have the text form of a property bag (section 2.1.1.1.3):
/// numbers in decimal, <c>0</c> or <c>-1</c> for false and true, and a size as width and height in 1/100 mm with a semicolon between them. A negative number keeps its sign. A property that is not stored has
/// the default of the file format. Data that does not follow the format decodes to nothing.
/// </remarks>
internal static class FormsControlDecoder
{
    /// <summary>The most bytes of a control that are decoded (a team limit; the pictures of a control are in its data).</summary>
    internal const int MaxBytes = 64 * 1024 * 1024;

    private const string StreamName = "contents";
    private const uint PicturePreamble = 0x0000746C;
    private const FormsClass Buttons = FormsClass.CheckBox | FormsClass.OptionButton | FormsClass.ToggleButton;
    private const FormsClass Lists = FormsClass.ComboBox | FormsClass.ListBox;
    private const FormsClass Morph = Buttons | Lists | FormsClass.TextBox;
    private const FormsClass Bars = FormsClass.ScrollBar | FormsClass.SpinButton;
    private const FormsClass All = Morph | Bars | FormsClass.CommandButton | FormsClass.Label | FormsClass.Image;
    private const long Window = 0x80000005;
    private const long WindowFrame = 0x80000006;
    private const long WindowText = 0x80000008;
    private const long ButtonFace = 0x8000000F;
    private const long ButtonText = 0x80000012;

    private static readonly Dictionary<Guid, FormsClass> s_classes = new()
    {
        [new("D7053240-CE69-11CD-A777-00DD01143C57")] = FormsClass.CommandButton,
        [new("8BD21D10-EC42-11CE-9E0D-00AA006002F3")] = FormsClass.TextBox,
        [new("8BD21D20-EC42-11CE-9E0D-00AA006002F3")] = FormsClass.ListBox,
        [new("8BD21D30-EC42-11CE-9E0D-00AA006002F3")] = FormsClass.ComboBox,
        [new("8BD21D40-EC42-11CE-9E0D-00AA006002F3")] = FormsClass.CheckBox,
        [new("8BD21D50-EC42-11CE-9E0D-00AA006002F3")] = FormsClass.OptionButton,
        [new("8BD21D60-EC42-11CE-9E0D-00AA006002F3")] = FormsClass.ToggleButton,
        [new("978C9E23-D4B0-11CE-BF2D-00AA003F40D0")] = FormsClass.Label,
        [new("DFD181E0-5E2F-11CE-A449-00AA004A803D")] = FormsClass.ScrollBar,
        [new("79176FB0-B7F2-11CE-97EF-00AA006D2776")] = FormsClass.SpinButton,
        [new("4C599241-6926-101B-9992-00000B65C6F9")] = FormsClass.Image,
    };

    private static readonly Guid s_pictureClass = new("0BE35204-8F91-11CE-9DE3-00AA004BB851");

    // The fields of each structure in the order of its mask, which is the order of its values.
    private static readonly ImmutableArray<Field> s_commandButton =
    [
        new(0, "ForeColor", Kind.UInt32, ButtonText),
        new(1, "BackColor", Kind.UInt32, ButtonFace),
        new(2, "VariousPropertyBits", Kind.Bits, 0x0000001B),
        new(3, "Caption", Kind.Text),
        new(4, "PicturePosition", Kind.UInt32, 0x00070001),
        new(5, "Size", Kind.Size),
        new(6, "MousePointer", Kind.Byte),
        new(7, "Picture", Kind.Picture),
        new(8, "Accelerator", Kind.Character),
        new(9, "TakeFocusOnClick", Kind.Flag, -1),
        new(10, "MouseIcon", Kind.Picture),
    ];

    private static readonly ImmutableArray<Field> s_label =
    [
        new(0, "ForeColor", Kind.UInt32, ButtonText),
        new(1, "BackColor", Kind.UInt32, ButtonFace),
        new(2, "VariousPropertyBits", Kind.Bits, 0x0080001B),
        new(3, "Caption", Kind.Text),
        new(4, "PicturePosition", Kind.UInt32, 0x00070001),
        new(5, "Size", Kind.Size),
        new(6, "MousePointer", Kind.Byte),
        new(7, "BorderColor", Kind.UInt32, WindowFrame),
        new(8, "BorderStyle", Kind.UInt16),
        new(9, "SpecialEffect", Kind.UInt16),
        new(10, "Picture", Kind.Picture),
        new(11, "Accelerator", Kind.Character),
        new(12, "MouseIcon", Kind.Picture),
    ];

    private static readonly ImmutableArray<Field> s_image =
    [
        new(2, "AutoSize", Kind.Flag),
        new(3, "BorderColor", Kind.UInt32, WindowFrame),
        new(4, "BackColor", Kind.UInt32, ButtonFace),
        new(5, "BorderStyle", Kind.Byte, 1),
        new(6, "MousePointer", Kind.Byte),
        new(7, "PictureSizeMode", Kind.Byte),
        new(8, "SpecialEffect", Kind.Byte),
        new(9, "Size", Kind.Size),
        new(10, "Picture", Kind.Picture),
        new(11, "PictureAlignment", Kind.Byte, 2),
        new(12, "PictureTiling", Kind.Flag),
        new(13, "VariousPropertyBits", Kind.Bits, 0x0000001B),
        new(14, "MouseIcon", Kind.Picture),
    ];

    private static readonly ImmutableArray<Field> s_morph =
    [
        new(0, "VariousPropertyBits", Kind.Bits, 0x2C80081B),
        new(1, "BackColor", Kind.UInt32, Window),
        new(2, "ForeColor", Kind.UInt32, WindowText),
        new(3, "MaxLength", Kind.UInt32, 0, FormsClass.TextBox | FormsClass.ComboBox),
        new(4, "BorderStyle", Kind.Byte, 0, FormsClass.TextBox | Lists),
        new(5, "ScrollBars", Kind.Byte, 0, FormsClass.TextBox | FormsClass.ListBox),
        new(6, "DisplayStyle", Kind.Byte, 1),
        new(7, "MousePointer", Kind.Byte),
        new(8, "Size", Kind.Size),
        new(9, "PasswordChar", Kind.Character, 0, FormsClass.TextBox),
        new(10, "ListWidth", Kind.UInt32, 0, Lists),
        new(11, "BoundColumn", Kind.UInt16, 1, Lists),
        new(12, "TextColumn", Kind.Int16, -1, Lists),
        new(13, "ColumnCount", Kind.Int16, 1, Lists),
        new(14, "ListRows", Kind.UInt16, 8, FormsClass.ComboBox),
        new(15, "cColumnInfo", Kind.UInt16, 0, FormsClass.None),
        new(16, "MatchEntry", Kind.Byte, 2, Lists),
        new(17, "ListStyle", Kind.Byte, 0, Lists),
        new(18, "ShowDropButtonWhen", Kind.Byte, 0, FormsClass.TextBox | FormsClass.ComboBox),
        new(20, "DropButtonStyle", Kind.Byte, 1, FormsClass.TextBox | FormsClass.ComboBox),
        new(21, "MultiSelect", Kind.Byte, 0, Buttons | FormsClass.ListBox),
        new(22, "Value", Kind.Text),
        new(23, "Caption", Kind.Text, 0, Buttons),
        new(24, "PicturePosition", Kind.UInt32, 0x00070001, Buttons),
        new(25, "BorderColor", Kind.UInt32, WindowFrame, FormsClass.TextBox | Lists),
        new(26, "SpecialEffect", Kind.UInt32, 2),
        new(27, "MouseIcon", Kind.Picture),
        new(28, "Picture", Kind.Picture, 0, Buttons),
        new(29, "Accelerator", Kind.Character, 0, Buttons),
        new(31, "Reserved", Kind.Flag, 0, FormsClass.None),
        new(32, "GroupName", Kind.Text, 0, FormsClass.CheckBox | FormsClass.OptionButton),
    ];

    private static readonly ImmutableArray<Field> s_scrollBar =
    [
        new(0, "ForeColor", Kind.UInt32, ButtonText),
        new(1, "BackColor", Kind.UInt32, ButtonFace),
        new(2, "VariousPropertyBits", Kind.Bits, 0x0000001B),
        new(3, "Size", Kind.Size),
        new(4, "MousePointer", Kind.Byte),
        new(5, "Min", Kind.Int32),
        new(6, "Max", Kind.Int32, 32767),
        new(7, "Position", Kind.Int32),
        new(9, "PrevEnabled", Kind.UInt32, 1),
        new(10, "NextEnabled", Kind.UInt32, 1),
        new(11, "SmallChange", Kind.Int32, 1),
        new(12, "LargeChange", Kind.Int32, 1),
        new(13, "Orientation", Kind.Int32, -1),
        new(14, "ProportionalThumb", Kind.Int16, -1),
        new(15, "Delay", Kind.UInt32, 50),
        new(16, "MouseIcon", Kind.Picture),
    ];

    private static readonly ImmutableArray<Field> s_spinButton =
    [
        new(0, "ForeColor", Kind.UInt32, ButtonText),
        new(1, "BackColor", Kind.UInt32, ButtonFace),
        new(2, "VariousPropertyBits", Kind.Bits, 0x0000001B),
        new(3, "Size", Kind.Size),
        new(5, "Min", Kind.Int32),
        new(6, "Max", Kind.Int32, 100),
        new(7, "Position", Kind.Int32),
        new(8, "PrevEnabled", Kind.UInt32, 1),
        new(9, "NextEnabled", Kind.UInt32, 1),
        new(10, "SmallChange", Kind.Int32, 1),
        new(11, "Orientation", Kind.Int32, -1),
        new(12, "Delay", Kind.UInt32, 50),
        new(13, "MouseIcon", Kind.Picture),
        new(14, "MousePointer", Kind.Byte),
    ];

    private static readonly ImmutableArray<Field> s_textProperties =
    [
        new(0, "FontName", Kind.Text, DefaultText: "MS Sans Serif"),
        new(1, "FontEffects", Kind.UInt32),
        new(2, "FontHeight", Kind.UInt32, 160),
        new(4, "FontCharSet", Kind.Byte, 1),
        new(5, "FontPitchAndFamily", Kind.Byte),
        new(6, "ParagraphAlign", Kind.Byte, 1),
        new(7, "FontWeight", Kind.UInt16, 400),
    ];

    // VariousPropertiesBitfield (section 2.5.96.1), with the controls that each field applies to.
    private static readonly ImmutableArray<BitField> s_bits =
    [
        new(1, 1, "Enabled", All),
        new(2, 1, "Locked", Morph | FormsClass.CommandButton),
        new(3, 1, "BackStyle", All, IsNumber: true),
        new(10, 1, "ColumnHeads", Lists),
        new(11, 1, "IntegralHeight", Buttons | FormsClass.ListBox | FormsClass.TextBox),
        new(12, 1, "MatchRequired", FormsClass.ComboBox),
        new(13, 1, "Alignment", FormsClass.CheckBox | FormsClass.OptionButton, IsNumber: true),
        new(14, 1, "Editable", FormsClass.ComboBox | FormsClass.TextBox),
        new(15, 4, "IMEMode", All, IsNumber: true),
        new(19, 1, "DragBehavior", FormsClass.ComboBox | FormsClass.TextBox, IsNumber: true),
        new(20, 1, "EnterKeyBehavior", FormsClass.TextBox),
        new(21, 1, "EnterFieldBehavior", FormsClass.ComboBox | FormsClass.TextBox, IsNumber: true),
        new(22, 1, "TabKeyBehavior", FormsClass.TextBox),
        new(23, 1, "WordWrap", Morph | FormsClass.CommandButton | FormsClass.Label),
        new(25, 1, "BordersSuppress", Morph),
        new(26, 1, "SelectionMargin", Morph),
        new(27, 1, "AutoWordSelect", Morph),
        new(28, 1, "AutoSize", Buttons | FormsClass.ComboBox | FormsClass.TextBox | FormsClass.CommandButton | FormsClass.Label),
        new(29, 1, "HideSelection", Morph),
        new(30, 1, "AutoTab", FormsClass.ComboBox | FormsClass.TextBox),
        new(31, 1, "MultiLine", FormsClass.TextBox),
    ];

    [Flags]
    private enum FormsClass
    {
        None = 0,
        CommandButton = 1 << 0,
        TextBox = 1 << 1,
        Label = 1 << 2,
        CheckBox = 1 << 3,
        OptionButton = 1 << 4,
        ComboBox = 1 << 5,
        ListBox = 1 << 6,
        ToggleButton = 1 << 7,
        ScrollBar = 1 << 8,
        SpinButton = 1 << 9,
        Image = 1 << 10,
    }

    private enum Kind
    {
        Byte,
        UInt16,
        Int16,
        UInt32,
        Int32,

        // A UTF-16 character, stored as a number.
        Character,

        // VariousPropertiesBitfield.
        Bits,

        // The count of a string whose characters are in the extra data.
        Text,

        // Nothing in the data block, and two numbers in the extra data.
        Size,

        // A marker in the data block, and the picture behind the extra data.
        Picture,

        // The bit in the mask is the value: set when the property is not the default.
        Flag,
    }

    /// <summary>Gets whether a class is one of the controls that are decoded.</summary>
    /// <param name="classId">The class of the control.</param>
    /// <returns><see langword="true"/> for a Forms 2.0 control.</returns>
    public static bool IsKnown(Guid classId)
    {
        return s_classes.ContainsKey(classId);
    }

    /// <summary>Decodes the binary part of a control.</summary>
    /// <param name="classId">The class of the control.</param>
    /// <param name="persistence">How the part holds the control: a storage has it in the stream <c>contents</c>.</param>
    /// <param name="content">The part.</param>
    /// <returns>The properties, or none when the control is not a Forms 2.0 control or its data does not follow the format.</returns>
    public static ImmutableArray<ActiveXProperty> Decode(Guid classId, ActiveXPersistence persistence, Stream content)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (!s_classes.TryGetValue(classId, out FormsClass control))
        {
            return [];
        }

        byte[]? data = persistence switch
        {
            ActiveXPersistence.Storage => ReadStorage(content),
            ActiveXPersistence.Stream or ActiveXPersistence.StreamInit => ReadAll(content),
            _ => null,
        };
        if (data is null)
        {
            return [];
        }

        // A stream may start with the class of the control.
        ReadOnlySpan<byte> bytes = data;
        if (persistence != ActiveXPersistence.Storage && bytes.Length >= 16 && new Guid(bytes[..16]) == classId)
        {
            bytes = bytes[16..];
        }

        return Decode(control, bytes);
    }

    private static ImmutableArray<ActiveXProperty> Decode(FormsClass control, ReadOnlySpan<byte> data)
    {
        ImmutableArray<Field> fields = control switch
        {
            FormsClass.CommandButton => s_commandButton,
            FormsClass.Label => s_label,
            FormsClass.Image => s_image,
            FormsClass.ScrollBar => s_scrollBar,
            FormsClass.SpinButton => s_spinButton,
            _ => s_morph,
        };
        var properties = new List<ActiveXProperty>();
        if (!TryDecode(control, fields, data, maskBytes: (control & Morph) != 0 ? 8 : 4, properties, out int length))
        {
            return [];
        }

        if ((control & (Bars | FormsClass.Image)) == 0 && !TryDecode(control, s_textProperties, data[length..], maskBytes: 4, properties, out _))
        {
            return [];
        }

        return [.. properties];
    }

    // One structure: version, size, mask, the values of at most four bytes, the larger ones, and the pictures.
    private static bool TryDecode(FormsClass control, ImmutableArray<Field> fields, ReadOnlySpan<byte> data, int maskBytes, List<ActiveXProperty> properties, out int length)
    {
        length = 0;
        if (data.Length < 4 + maskBytes || data[0] != 0 || data[1] != 2)
        {
            return false;
        }

        int end = 4 + BinaryPrimitives.ReadUInt16LittleEndian(data[2..]);
        ulong mask = maskBytes == 8 ? BinaryPrimitives.ReadUInt64LittleEndian(data[4..]) : BinaryPrimitives.ReadUInt32LittleEndian(data[4..]);
        if (end > data.Length || end < 4 + maskBytes)
        {
            return false;
        }

        ulong known = 0;
        foreach (Field field in fields)
        {
            known |= 1UL << field.Bit;
        }

        if ((mask & ~known) != 0)
        {
            // The size of a value that the format does not define is not known, nor is where the next one is.
            return false;
        }

        long[] values = new long[fields.Length];
        int position = 4 + maskBytes;
        ReadOnlySpan<byte> block = data[..end];
        for (int i = 0; i < fields.Length; i++)
        {
            Field field = fields[i];
            values[i] = field.Default;
            if ((mask & (1UL << field.Bit)) == 0 || field.Kind is Kind.Size)
            {
                continue;
            }

            if (field.Kind == Kind.Flag)
            {
                values[i] = field.Default == 0 ? -1 : 0;
                continue;
            }

            int size = SizeOf(field.Kind);
            position = Align(position, size);
            if (position > end - size)
            {
                return false;
            }

            values[i] = ReadValue(field.Kind, block[position..]);
            position += size;
        }

        position = Align(position, 4);
        string?[] texts = new string?[fields.Length];
        for (int i = 0; i < fields.Length; i++)
        {
            Field field = fields[i];
            if (field.Kind is not (Kind.Text or Kind.Size))
            {
                continue;
            }

            bool isStored = (mask & (1UL << field.Bit)) != 0;
            if (field.Kind == Kind.Size)
            {
                if (!isStored)
                {
                    texts[i] = null;
                    continue;
                }

                if (position > end - 8)
                {
                    return false;
                }

                texts[i] = Number(BinaryPrimitives.ReadInt32LittleEndian(block[position..])) + ";" + Number(BinaryPrimitives.ReadInt32LittleEndian(block[(position + 4)..]));
                position += 8;
                continue;
            }

            if (!isStored)
            {
                texts[i] = field.DefaultText ?? string.Empty;
                continue;
            }

            int count = (int)(values[i] & 0x7FFFFFFF);
            bool isCompressed = (values[i] & 0x80000000) != 0;
            if (count > end - position || (!isCompressed && (count & 1) != 0))
            {
                return false;
            }

            ReadOnlySpan<byte> characters = block.Slice(position, count);
            texts[i] = isCompressed ? Encoding.Latin1.GetString(characters) : Encoding.Unicode.GetString(characters);
            position = Math.Min(Align(position + count, 4), end);
        }

        length = end;
        for (int i = 0; i < fields.Length; i++)
        {
            if (fields[i].Kind == Kind.Picture && (mask & (1UL << fields[i].Bit)) != 0)
            {
                if (!TrySkipPicture(data[length..], out int size, out int picture))
                {
                    return false;
                }

                length += size;
                values[i] = picture;
            }
        }

        for (int i = 0; i < fields.Length; i++)
        {
            Field field = fields[i];
            if ((field.Classes & control) == 0)
            {
                continue;
            }

            bool isStored = (mask & (1UL << field.Bit)) != 0;
            switch (field.Kind)
            {
                case Kind.Size when texts[i] is null:
                case Kind.Picture when !isStored:
                    break;
                case Kind.Picture:
                    properties.Add(new ActiveXProperty(field.Name, null, IsReadOnly: true) { Kind = ActiveXPropertyKind.Picture, Summary = Number(values[i]) + " bytes" });
                    break;
                case Kind.Bits:
                    AddBits(control, (uint)values[i], properties);
                    break;
                case Kind.Text or Kind.Size:
                    Add(field.Name, texts[i]!);
                    break;
                case Kind.Character:
                    Add(field.Name, values[i] == 0 ? string.Empty : ((char)values[i]).ToString());
                    break;
                default:
                    Add(field.Name, Number(values[i]));
                    break;
            }
        }

        return true;

        void Add(string name, string value)
        {
            properties.Add(new ActiveXProperty(name, value, IsReadOnly: true));
        }
    }

    private static void AddBits(FormsClass control, uint bits, List<ActiveXProperty> properties)
    {
        foreach (BitField field in s_bits)
        {
            if ((field.Classes & control) != 0)
            {
                long value = (bits >> field.Bit) & ((1u << field.Count) - 1);
                properties.Add(new ActiveXProperty(field.Name, Number(field.IsNumber ? value : -value), IsReadOnly: true));
            }
        }
    }

    // GuidAndPicture (section 2.4.8): the class of a picture, a preamble, a size and the picture.
    private static bool TrySkipPicture(ReadOnlySpan<byte> data, out int size, out int picture)
    {
        size = 0;
        picture = 0;
        if (data.Length < 24 || new Guid(data[..16]) != s_pictureClass || BinaryPrimitives.ReadUInt32LittleEndian(data[16..]) != PicturePreamble)
        {
            return false;
        }

        uint length = BinaryPrimitives.ReadUInt32LittleEndian(data[20..]);
        if (length > data.Length - 24)
        {
            return false;
        }

        picture = (int)length;
        size = 24 + picture;
        return true;
    }

    private static long ReadValue(Kind kind, ReadOnlySpan<byte> data)
    {
        return kind switch
        {
            Kind.Byte => data[0],
            Kind.UInt16 or Kind.Character or Kind.Picture => BinaryPrimitives.ReadUInt16LittleEndian(data),
            Kind.Int16 => BinaryPrimitives.ReadInt16LittleEndian(data),
            Kind.Int32 => BinaryPrimitives.ReadInt32LittleEndian(data),
            _ => BinaryPrimitives.ReadUInt32LittleEndian(data),
        };
    }

    private static int SizeOf(Kind kind)
    {
        return kind switch
        {
            Kind.Byte => 1,
            Kind.UInt16 or Kind.Int16 or Kind.Character or Kind.Picture => 2,
            _ => 4,
        };
    }

    private static int Align(int position, int size)
    {
        return (position + size - 1) & -size;
    }

    private static string Number(long value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }

    private static byte[]? ReadStorage(Stream content)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null));
        try
        {
            using var file = CompoundFile.Open(content, scope);
            if (file.Root.GetStream(StreamName) is not { } entry)
            {
                return null;
            }

            using Stream stream = entry.OpenRead();
            return ReadAll(stream);
        }
        catch (Exception exception) when (exception is PowerSharpException or InvalidDataException or EndOfStreamException)
        {
            return null;
        }
    }

    // The buffer grows with what the stream gives, not with the size that it states.
    private static byte[]? ReadAll(Stream stream)
    {
        using var buffer = new MemoryStream();
        byte[] block = new byte[8192];
        int read;
        while ((read = stream.Read(block)) > 0)
        {
            if (buffer.Length + read > MaxBytes)
            {
                return null;
            }

            buffer.Write(block, 0, read);
        }

        return buffer.ToArray();
    }

    private readonly record struct Field(int Bit, string Name, Kind Kind, long Default = 0, FormsClass Classes = All, string? DefaultText = null);

    private readonly record struct BitField(int Bit, int Count, string Name, FormsClass Classes, bool IsNumber = false);
}
