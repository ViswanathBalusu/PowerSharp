// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Charts;

/// <summary>A data block of an extended chart as the file has it (<c>cx:data</c>). The series show its dimensions as their values; the writer makes the blocks from the series again.</summary>
internal sealed class ExtendedDataBlock : ChartElement
{
    public ExtendedDataBlock(uint id)
    {
        Id = id;
        Dimensions = new ChartElementList<ExtendedDataDimension>(this);
    }

    /// <summary>Gets the ID that the series name.</summary>
    public uint Id { get; }

    /// <summary>Gets the dimensions in the order of the file.</summary>
    public ChartElementList<ExtendedDataDimension> Dimensions { get; }

    /// <summary>Gets or sets a value indicating whether a series of the model used the block when it was read. Such a block goes with its last series.</summary>
    public bool WasUsed { get; set; }

    internal override ChartElement Copy(ChartCloner cloner)
    {
        var copy = new ExtendedDataBlock(Id) { WasUsed = WasUsed };
        cloner.Copy(Dimensions, copy.Dimensions);
        return copy;
    }
}

/// <summary>A dimension of a data block (<c>cx:numDim</c> or <c>cx:strDim</c>).</summary>
internal sealed class ExtendedDataDimension(string type, bool isNumeric) : ChartElement
{
    /// <summary>Gets the token of the type.</summary>
    public string Type => type;

    /// <summary>Gets a value indicating whether the element is <c>cx:numDim</c>.</summary>
    public bool IsNumeric => isNumeric;

    /// <summary>Gets or sets the content, which is also that of the series until somebody edits it.</summary>
    public ChartValueContent Content { get; set; } = ChartValueContent.Empty;

    internal override ChartElement Copy(ChartCloner cloner)
    {
        return new ExtendedDataDimension(type, isNumeric) { Content = Content };
    }
}
