// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Charts;

public sealed partial class Chart
{
    private ChartElementList<ExtendedDataBlock>? _extendedData;

    /// <summary>Gets the data blocks that the file of an extended chart has.</summary>
    internal ChartElementList<ExtendedDataBlock> ExtendedData => _extendedData ??= new ChartElementList<ExtendedDataBlock>(this);

    private void CopyExtended(Chart copy, ChartCloner cloner)
    {
        if (_extendedData is not null)
        {
            cloner.Copy(_extendedData, copy.ExtendedData);
        }
    }
}
