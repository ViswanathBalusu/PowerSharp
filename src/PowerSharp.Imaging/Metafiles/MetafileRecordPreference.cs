// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Imaging.Metafiles;

/// <summary>Which records of an enhanced metafile are drawn when it has both EMF and EMF+ records (spec 14 section 3.5).</summary>
public enum MetafileRecordPreference
{
    /// <summary>The EMF+ records when the file has an EMF+ header, else the EMF records.</summary>
    EmfPlusWhenPresent = 0,

    /// <summary>The EMF records, except in a file whose header says that they are not complete without the EMF+ records.</summary>
    Emf = 1,
}
