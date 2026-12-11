// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// The seed fonts of the font container targets (WOFF, WOFF2, EOT, MicroType Express): one small hinted TrueType font of 760 bytes
/// (glyph programs, composite glyphs, <c>cvt </c>, <c>hdmx</c>, <c>VDMX</c>, <c>DSIG</c>) and the files that other tools made from it.
/// </summary>
/// <remarks>
/// The files were written once by test encoders that are independent of the codecs under test (a MicroType Express encoder with
/// LZCOMP and the Compact Table Format, a WOFF 2.0 encoder with the transformed <c>glyf</c> and <c>hmtx</c> tables) and are kept as
/// Base64 so that seeds need no files at run time. Every file is below the 4,096 bytes of the engine's default input length.
/// </remarks>
internal static class FontSeedData
{
    private const string SfntBase64 =
        "AAEAAAALAAAAAAAARFNJRwAAAAEAAAC8AAAACFZETVgDuBTIAAAAxAAAAFBjdnQg+tAI7QAAARQAAAAcZnBnbbAALC0AAAEwAAAA" +
        "BGdseWYflG0pAAABNAAAAQpoZG14QiMPHgAAAkAAAAAYaGVhZF8QQN0AAAJYAAAANmhoZWEAAQAEAAACkAAAACRobXR4CvUAQQAA" +
        "ArQAAAAUbG9jYQEfAKsAAALIAAAADm1heHAABwAAAAAC2AAAACAAAAABAAAAAAABAAIAAwEBAQEBAQICAAAAAAAYAEAAGAAGCCgA" +
        "CAAI//4ACQAJ//0ACgAK//0ADAAL//0ADQAN//wAKAAm//YAAgoLAAoADP//AAsADP/+AAAA7QHbAdwKSwHc+W35bHUwitB//4AA" +
        "AAwADLAALC0AAgAAAAAB9AK8AAMABgA9QRwABQEsAAUCWAAFA+gABf/9/nCAAH//APoB+QH6AvMC9P8H/wb9Df0MAAAABwAJAAcA" +
        "CwAHAA0ABysQIAEBAQEAAQAAAAH0AAD+DABkASz/agAAAAACvAAA/agAAAH0AAEAAP/sAFAAeAACAAWyAQIDLAEBAQAKADL/5wAK" +
        "AAAAUP///87/xAOEAyAAKwAB/84BLCAAAGIAAgr2QAAwAAGCAAUAAEAAAQD/AEAAAAOwBCsAAAH0SPgvE4gTiAAJAAWwAbgBLAEB" +
        "AQEBAAABAQAAAAAKAAoACgAKE2DgwAAADOQAAQAAAAAAAAAAAAATiOzcBRTyuP//AAAAAAAAAgAAAAgMDAYHDAkAABT/CgwVDv8B" +
        "AAEAAAAAAAAAAAAAXw889QAAA+gAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAQAAAAAAAAAAAAAAAAAAAAAA" +
        "AAAAAAAAAAAAAAAAAAAAAAQB9AAAAlgACgPoABQCvAAeAAUABQAAAAAAOABJAGIAYgCFAAAAAQAAAAYAAAAAAAAAAAAAAAAAAAAA" +
        "AAAAAAAAAAAAAA==";

    private const string MtxDefaultBase64 =
        "A3///wABlQABzAABMAjEg7POPh5vGc7O7NjUZozEj30aHjyaOD2t2RQKAs/nOSTDTMuSxZdRZcQ6C7DdRMnFSGmXkto0zFsgRqMf" +
        "OJ5ZKnlvq04Z9OkSyupTfz3jyyfffutpIJQVjGTi8nwA0TzmQeN5mGgnWnyiGdzEcqZKOyKIMQR5MSxI0JbWyKK2QcBExNIblWUC" +
        "KKxKkI60VIjTb5N4nkSwRplkbYuQM29GRaeHck9pU8sDsN7PALU/pJQSxMExsiFnxnAEKSR4U5n0AHvKq8S8iV4ziPiJOYVrrHnT" +
        "/GMwAxPQGYHpbu0yto4A6DvQWyfUaaTjqa3AKUHImwY5I6mR4YFawzT/iBHhY97FI3xQkqAfTGeBwazTrOGD7dIHiOd8kS15xksf" +
        "QvisA5SUxdRxoGGRL7BcwyZYF4iYPeeDFpsKgcLkaLLCjjdDIGEOBkUAS9p24HfP1wgJqYtThgS6d7RyaSDc4hERQ7Z0zHAyq5CW" +
        "uK4LAIIK4S7ilSCY43YI9VwlEIkzUMc/SBhILNnQAAAbioiKDwi7hASfYNJShKpJJMJnJINplZjiIHmOLCMDk5fum/RhyZIGpgiE" +
        "CH7CQUPVA5WfUAAAApsKys3G";

    private const string MtxRunLengthBase64 =
        "A3///wABiQABwYAA5ZoGw4U0KaCcOGr7cyMQkJEoeuOAOOJg0OanVEBTNBb6ZPX6RjyiSLKDJi1QegDBAxcFEZbAdsEuZqjcVCHl" +
        "E4ekjqEjh99w84kEdRk/HnEqXbJbsknHhAJDCgg4O/iQuuQhK2kUWGqw9SMzeJoOeQiMRqCFQliarEj5ZPiE4SRLTBtUU+USxBGt" +
        "AOcsRFFrdMQ3JK88aCtvykaz/Foj5zhflc2Dtc/sEhPM0RLVGPU+k3KktUIBIaQPiqpeIpkQP8VVxSoj+zmzDo4V6dIueaETIBbI" +
        "LqEcDr1B/dB56HAhsHK+M0oiUTvuZ5TtKKKmQ9QzLoTJHDUiS/K9K3cyZL3klL+BxU8Os9cBj8SJ447zffJQRPeouPiJG4noFpWU" +
        "hFSpVZ6L7GBaT2i1kJ7t7x3Gfv92FFQJvw4Q6NTKj5WFyQbCk/Ar++J34Fr3JcITiAQnQhT91oji6Ueh5f9DJQ7GTYcM5RyEHZTi" +
        "EREJxGKY32DTUF205BaEHxjggAAcD0VFIoPCLuEBJ9g0yMEqkpkwmdkg2odGIJxqZJwRgcsPP1UKMORp/aQHu5MJAaFD5UEVoNCA" +
        "AAMCzYVlZuOA";

    private const string MtxVersion1Base64 =
        "AX///wABlQABzAACYBGJB2ecfDzeM52d2bGozRmJHvo0PHk0cHtbsigUBZ/OckmGmZcliy6iy4h0F2G6iZOKkNMvJbRpmLZAjUY+" +
        "cTyyVPLfVpwz6dIlldSm/nvHlk++/dbSQSgrGMnF5PgBonnMg8bzMNBOtPlEM7mI5UyUdkUQYgjyYliRoS2tkUVsg4CJiaQ3KsoE" +
        "UViVIR1oqRGm3ybxPIlgjTLI2xcgZt6Mi08O5J7Sp5YHYb2eAWp/SSgliYJjZELPjOAIUkjwpzPoAPeVV4l5ErxnEfEScwrXWPOn" +
        "+MZgBiegMwPS3dplbRwB0Hegtk+o00nHU1uAUoORNgxyR1MjwwK1hmn/ECPCx72KRvihJUA+mM8Dg1mnWcMH26QPEc75IlrzjJY+" +
        "hfFYBykpi6jjQMMiX2C5hkywLxEwe88GLTYVA4XI0WWFHG6GQMIcDIoAl7TtwO+frhATUxanDAl072jk0kG5xCIih2zpmOBlVyEt" +
        "cVwWAQQVwl3FKkExxuwR6rhKIRJmoY5+kDCQWbOgAAA3FREUHhF3CAk+waSlCVSSSYTOSQbTKzHEQPMcWEYHJy/dN+jDkyQNTBEI" +
        "EP2EgoeqBys+oAAABTYVlZuM";

    private const string MtxStoredMetricsBase64 =
        "A3///wABqgAB4QABMgjEg7POPh5vGc7O7NjUZozEj30aHjyaOD2RNhR6xZ/OcnOGmZcliy6iy4hqUFfCLImTipDTL0Ogk8JnccI1" +
        "OPnFE4kzy322kltlImFdUm0GUU7dMJGqsSX5QJjMWi8owBMXvMSdbzHGhusviENMSNPUTUhnUwYge8j35FSWm8jCt2HA/hN4bjUU" +
        "iL7iVYOtlkmQMbeIhDRf0/sRbKhGwLoht50wR2dlebT3VDIfbKCD0Ru2AM3JlYHURHOYf9H2IfbfPp/Tv//lMJBdpHAKoY8x4Pu/" +
        "O0QsWZhSMCjBkTXOcFARLeEWkLYf9AxBWmJwAMvzT86+fIornWA1TVsJPmICyB7CE7A/YpySS1F0yPKYHmobAXGx/mEdn+ZQ4ap8" +
        "in3vGC5U20ncXZIsBsJDhxXCYUjg+oNcixVlArRDBAIA5NjL6VC4mIWfABI6ZIahwqoSMUYIAAmMIYgj04FPixpJUNJ5EdqN3juz" +
        "pCyK3vhG4TsUGqEflBSnp21RXfUjkadlf2KhDgryvFFRI9TAAqwkQqZBxDpUajSICgwjAAAbioiKDwi7hASfYNJShKpJJMJnJINp" +
        "lZjiIHmOLCMDk5fum/RhyZIGpgiECH7CQUPVA5WfUAAAApsKys3G";

    private const string MtxRunBombBase64 =
        "A3///wAAGwAALIAAGIUHygmKAMABlAloWEJQgAAYhQfKCYoAwAGUCWhYQlCAABiFB8oJigDAAZQJaFhCUA==";

    private const string Woff2TransformedBase64 =
        "d09GMgABAAAAAAGjAAsAAAAAAvgAAAFVAAEAAAAAAAAAAAAAAAAAAAAAAAAAAAAAP0RTSUcIFlAIHAkECoIKgW0SGAE2AiQDFAsO" +
        "AAQgGwoCAASef/cr70smf2aSLDBqdkBV7bqSBQSPxs2pQlk9p5o8qyV4ELnTDizQONEUWm1trUXRK4QY0C8pkUQwveE45JGDSByP" +
        "8gIgqScYrAxjslLNlL9PMt1kyOgBWbK6j8frPpGg+xRQoHt006kbGB/wRFUCUQ+A//Jdfvh5XG2f3j51efjF17t6DyIxR//AlJYY" +
        "saaEcjp6a8ycM4jqByRlrZcCF38WfKsKhyWEEHTv5vWXrH1eO3mk/+Xq+NvR6mVn8d77smNlz5qmytpx5fnFGRx9iOalvxlOYPzG" +
        "FMPIAxxMIShTDAOg/zjENc3rF/vINk/X46QfZ1Zw9hfOdf/g3D3uKjuyLTtm1axpWpP9gv0lJE2WCaZA7StufifG9udSfTl5L/3L" +
        "RNpnYkzSMQvl6mNFocr5M608WjS2DvYXOidVNiVrqlnB21+Um8804nC9gQk=";

    private const string Woff2ExplicitBoxesBase64 =
        "d09GMgABAAAAAAGuAAsAAAAAAvgAAAFgAAEAAAAAAAAAAAAAAAAAAAAAAAAAAAAAP0RTSUcIFlAIHAkECoIKgX0SGAE2AiQDFAsO" +
        "AAQgGxoCAASez/0+z00eJllg1OwKpNp1JQsIHo37U4Wy+k81eVZLcCHyli+0L12pYlXYbCZSNFnqchJNUkToDeeRRxwipJ9/AWBF" +
        "EQxWkjHRUs+c3U+yfjIy3SEn120cTrcJeN2mhBLdop9eXcE4jyOo4gm6A/yX7/LD7cXU+un1U5fHX3y9q/cgEAoMj3SJiRJCxFTT" +
        "Qyfd7GkGUZ3wWGStk5I4/Cz5VucPi/fe69bN6y9Z+rx08sjwy8Xpt5P1B2OLB865qmNVz9rmqrqJq4v7dxEzhGhRhtvhBMatzDGO" +
        "PCCGOQTVfAlXZcl8pt/6j0Nc06J+sY9s+9KutbGqZ1XP5puJZZjYLBDbX8S6vXPuHneVDVmXDbNoljTVZLtke6m9lJwUT0oJ6VB5" +
        "+zsxdrgQDRXkvQwvtwJZCEkacqhWF2pKVc7hnMmjZVPLYH/RJ1kSydLQLODsL6rNZ1qJiWs1Ew==";

    private const string Woff2CollectionBase64 =
        "d09GMnR0Y2YAAAHqABYAAAAABeQAAAFZAAEAAAAAAAAAAAAAAAAAAAAAAAAAAAAAP0RTSUcIFlAIHAkECoIKgW0SGAE2AiQDFAsO" +
        "AAQgP0RTSUcIFlAIHAkECoIKgW0SGAE2AiQDFAsOAAQgAAEAAAILAAEAAAABAgMEBQYHCAkKCwABAAALDA0ODxAREhMUFRsVBAAE" +
        "nn/3K+9LJn9mkiwwanZAVe26kgUEj8bNqUJZPaeaPKsleJY7/QN70OdEU2i1tbUWRa8QYkC/pEQCghj6xjDkyCAS+fILgCiOYLDS" +
        "jYlqNVN2P8l0kyGjB2TJ6j4er/tEgu5TQIHu0U2nbmB8wBNVCUQ9AP7Ld/nh5+Fo+/T2qcvDL77e1XsQiTn6B7rURBFLilGOjtbq" +
        "Y04MovoBSVnrpcDFnwXfqsJhCSEE3bt5/SVrn9dOHul/uTr+drR62Vm8977sWNmzpqmydlx5fnEGRx+ieelvhhMYvzHFMPIAB1MI" +
        "yhTDAOg/DnFN8/rFPrLN0/U46ceZFZz9Bfu6f3DuHneVHdmWHbNq1jStyX7B/hCaJksIVGD2FTe/E2P7c6m+nLyX/mECrjMxJumY" +
        "hXL1saJQZf0JZx4tGlsH+wsZkyxOyZppVvD2F+XmM404XK1/8oTPAQ==";

    private const string Woff2TablesTransformedBase64 =
        "AE53T0YyAAEAAAAAAaMACwAAAAAC+AAAAVUAAQAAAAAAAAAAAAAAAAAAAAAAAAAAAAA/RFNJRwgWUAgcCQQKggqBbRIYATYCJAMU" +
        "Cw4ABCAAAAABAAAAAAABAAIAAwEBAQEBAQICAAAAAAAYAEAAGAAGCCgACAAI//4ACQAJ//0ACgAK//0ADAAL//0ADQAN//wAKAAm" +
        "//YAAgoLAAoADP//AAsADP/+AAAA7QHbAdwKSwHc+W35bHUwitB//4AAAAwADLAALC0AAAAAAAYAAAAAAAwAAAAEAAAAFAAAACUA" +
        "AAAiAAAAFAAAAEoAAAACAAH//wAAAAEEAwMKAQ0FDN0N2hcLVgELCwsL//x7eZUA9Lz0Y1cslfM9mTIYTwUDAAoKCgoTYBOIH0AT" +
        "JAAFFM5NSAAFACsAAf/OASwgAABiAAIK9kAAMAABggAFAABAAAEA/wBAADAAAAAAAP/sAFAAeP/O/8QDhAMgQRwABQEsAAUCWAAF" +
        "A+gABf/9/nCAAH//APoB+QH6AvMC9P8H/wb9Df0MAAAABwAJAAcACwAHAA0ABysQILIBAgMssAQrsAG4ASwAAAACAAAACAwMBgcM" +
        "CQAAFP8KDBUO/wEAAQAAAAAAAAAAAABfDzz1AAAD6AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAQAAAAAAAAAA" +
        "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAQB9AAAAlgACgPoABQCvAAeAAUABQABAAAABgAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA" +
        "AAAA";

    private const string Woff2TablesExplicitBoxesBase64 =
        "AE53T0YyAAEAAAAAAa4ACwAAAAAC+AAAAWAAAQAAAAAAAAAAAAAAAAAAAAAAAAAAAAA/RFNJRwgWUAgcCQQKggqBfRIYATYCJAMU" +
        "Cw4ABCAAAAABAAAAAAABAAIAAwEBAQEBAQICAAAAAAAYAEAAGAAGCCgACAAI//4ACQAJ//0ACgAK//0ADAAL//0ADQAN//wAKAAm" +
        "//YAAgoLAAoADP//AAsADP/+AAAA7QHbAdwKSwHc+W35bHUwitB//4AAAAwADLAALC0AAAAAAAYAAAAAAAwAAAAEAAAAFAAAACUA" +
        "AAAiAAAAJAAAAEoAAAACAAH//wAAAAEEAwMKAQ0FDN0N2hcLVgELCwsL//x7eZUA9Lz0Y1cslfM9mTIYTwUDAAoKCgoTYBOIH0AT" +
        "JAAFFM5NSAAFACsAAf/OASwgAABiAAIK9kAAMAABggAFAABAAAEA/wBAAHQAAAAAAAAAAfQCvAAA/+wAUAB4/87/xAOEAyD0SPgv" +
        "E4gTiEEcAAUBLAAFAlgABQPoAAX//f5wgAB//wD6AfkB+gLzAvT/B/8G/Q39DAAAAAcACQAHAAsABwANAAcrECCyAQIDLLAEK7AB" +
        "uAEsAAAAAgAAAAgMDAYHDAkAABT/CgwVDv8BAAEAAAAAAAAAAAAAXw889QAAA+gAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA" +
        "AAAAAAAAAAEAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAEAfQAAAJYAAoD6AAUArwAHgAFAAUAAQAAAAYAAAAAAAAA" +
        "AAAAAAAAAAAAAAAAAAAAAAAAAA==";

    private const string Woff2TablesCollectionBase64 =
        "AJF3T0YydHRjZgAAAeoAFgAAAAAF5AAAAVkAAQAAAAAAAAAAAAAAAAAAAAAAAAAAAAA/RFNJRwgWUAgcCQQKggqBbRIYATYCJAMU" +
        "Cw4ABCA/RFNJRwgWUAgcCQQKggqBbRIYATYCJAMUCw4ABCAAAQAAAgsAAQAAAAECAwQFBgcICQoLAAEAAAsMDQ4PEBESExQVAAAA" +
        "AQAAAAAAAQACAAMBAQEBAQECAgAAAAAAGABAABgABggoAAgACP/+AAkACf/9AAoACv/9AAwAC//9AA0ADf/8ACgAJv/2AAIKCwAK" +
        "AAz//wALAAz//gAAAO0B2wHcCksB3Plt+Wx1MIrQf/+AAAAMAAywACwtAAAAAAAGAAAAAAAMAAAABAAAABQAAAAlAAAAIgAAABQA" +
        "AABKAAAAAgAB//8AAAABBAMDCgENBQzdDdoXC1YBCwsLC//8e3mVAPS89GNXLJXzPZkyGE8FAwAKCgoKE2ATiB9AEyQABRTOTUgA" +
        "BQArAAH/zgEsIAAAYgACCvZAADAAAYIABQAAQAABAP8AQAAwAAAAAAD/7ABQAHj/zv/EA4QDIEEcAAUBLAAFAlgABQPoAAX//f5w" +
        "gAB//wD6AfkB+gLzAvT/B/8G/Q39DAAAAAcACQAHAAsABwANAAcrECCyAQIDLLAEK7ABuAEsAAAAAgAAAAgMDAYHDAkAABT/CgwV" +
        "Dv8BAAEAAAAAAAAAAAAAXw889QAAA+gAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAEAAAAAAAAAAAAAAAAAAAAA" +
        "AAAAAAAAAAAAAAAAAAAAAAAEAfQAAAJYAAoD6AAUArwAHgAFAAUAAQAAAAYAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAEA" +
        "AAAAAAEAAgADAQEBAQEBAgIAAAAAABgAQAAYAAYIKAAIAAj//gAJAAn//QAKAAr//QAMAAv//QANAA3//AAoACb/9gACCgsACgAM" +
        "//8ACwAM//4AAADtAdsB3ApLAdz5bflsdTCK0H//gAAADAAMsAAsLQAAAAAABgAAAAAADAAAAAQAAAAUAAAAJQAAACIAAAAUAAAA" +
        "SgAAAAIAAf//AAAAAQQDAwoBDQUM3Q3aFwtWAQsLCwv//Ht5lQD0vPRjVyyV8z2ZMhhPBQMACgoKChNgE4gfQBMkAAUUzk1IAAUA" +
        "KwAB/84BLCAAAGIAAgr2QAAwAAGCAAUAAEAAAQD/AEAAMAAAAAAA/+wAUAB4/87/xAOEAyBBHAAFASwABQJYAAUD6AAF//3+cIAA" +
        "f/8A+gH5AfoC8wL0/wf/Bv0N/QwAAAAHAAkABwALAAcADQAHKxAgsgECAyywBCuwAbgBLAAAAAIAAAAIDAwGBwwJAAAU/woMFQ7/" +
        "AQABAAAAAAAAAAAAAF8PPPUAAAPoAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAABAAAAAAAAAAAAAAAAAAAAAAAA" +
        "AAAAAAAAAAAAAAAAAAAABAH0AAACWAAKA+gAFAK8AB4ABQAFAAEAAAAGAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=";

    private const string MtxBlocksDefaultBase64 =
        "AwJgADcAAQAAAAsAAAAAAABEU0lHAAAAAQAAALwAAAAIVkRNWDiPLRQAAADEAAAALWN2dCAWl2ghAAAA9AAAAB1mcGdtsAAsLQAA" +
        "ARQAAAAEZ2x5ZkpRzw0AAAEYAAAAgWhkbXjWzA4TAAABnAAAADFoZWFkXxBA3QAAAdAAAAA2aGhlYQABAAQAAAIIAAAAJGhtdHgK" +
        "9QBBAAACLAAAABRsb2NhAAAAAAAAAAAAAAAAbWF4cAAHAAAAAAJAAAAAIAAAAAEAAAAAAAEAAgADAQEBAQEBAgIAAAAAABgAQAAY" +
        "AAYH0wJBAFL4//+fBgACCSoBIRMKAAAAAA4A7fgAAf//9//3/+8B7nvE7hWg7vUvAe6ADAAAAACwACwtAAAAAgMDAQ0FDN0N2gD0" +
        "vPRjVyyV8xwDf/8AAQAA/+wAUAB4AhcLVpkyGE8DAf///87/xAOEAyAAKwAB/84BLCAAAGIAAgr2QAAwAAGCAAUAAEAAAQD/AEAA" +
        "AQEAAAABCQELCwsL//x7eZUACgoKChNgE4gfQBMkAAUUzk1IAAIAAAAAAAAAAgAAAAgMDBT/yL//Ev//////////////////////" +
        "//////////////////n/AgAAAAABAAAAAAAAAAAAAF8PPPUAAAPoAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA" +
        "AAEAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAEAfQAAAJYAAoD6AAUArwAHgAFAAUAAQAAAAYAAAAAAAAAAAAAAAAA" +
        "AAAAAAAAAAAAAAAAAAX/Mvz+ZP0D6PoD+v+W/YAA/X///wD///4G/v/9AvT6+fr/APr+//39DAAHCfwLDQECAwQB/zIrECAsKw==";

    private const string MtxBlocksStoredMetricsBase64 =
        "AwJkADcAAQAAAAsAAAAAAABEU0lHAAAAAQAAALwAAAAIVkRNWAO1FMgAAADEAAAAUGN2dCAWl2ghAAABFAAAAB1mcGdtsAAsLQAA" +
        "ATQAAAAEZ2x5ZkpRzw0AAAE4AAAAgWhkbXhCIg8eAAABvAAAABhoZWFkXxBA3QAAAdQAAAA2aGhlYQABAAQAAAIMAAAAJGhtdHgK" +
        "9QBBAAACMAAAABRsb2NhAAAAAAAAAAAAAAAAbWF4cAAHAAAAAAJEAAAAIAAAAAEAAAAA//4AAgADAQEBAQEBAgIAAAAAABgAQAAY" +
        "AAYIKAAIAAj//gAJAAn//QAKAAr//QAMAAv//QANAA3//AAoACb/9gACCgsACgAM//8ACwAM//4ADgDt+AAB///3//f/7wHue8Tu" +
        "FaDu9S8B7oAMAAAAALAALC0AAAACAwMBDQUM3Q3aAPS89GNXLJXzHAN//wABAAD/7ABQAHgCFwtWmTIYTwMB////zv/EA4QDIAAr" +
        "AAH/zgEsIAAAYgACCvZAADAAAYIABQAAQAABAP8AQAABAQAAAAEJAQsLCwv//Ht5lQAKCgoKE2ATiB9AEyQABRTOTUgAAgAAAAD/" +
        "/wACAAAACAwMBgcMCQAAFP8KDBUO/wEAAQAAAAAAAAAAAABfDzz1AAAD6AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA" +
        "AAAAAAABAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAABAH0AAACWAAKA+gAFAK8AB4ABQAFAAEAAAAGAAAAAAAAAAAA" +
        "AAAAAAAAAAAAAAAAAAAAAAAF/zL8/mT9A+j6A/r/lv2AAP1///8A///+Bv7//QL0+vn6/wD6/v/9/QwABwn8Cw0BAgMEAf8yKxAg" +
        "LCs=";

    private const string MtxBlocksVersion1Base64 =
        "AQJgADcAAQAAAAsAAAAAAABEU0lHAAAAAQAAALwAAAAIVkRNWDiPLRQAAADEAAAALWN2dCAWl2ghAAAA9AAAAB1mcGdtsAAsLQAA" +
        "ARQAAAAEZ2x5ZkpRzw0AAAEYAAAAgWhkbXjWzA4TAAABnAAAADFoZWFkXxBA3QAAAdAAAAA2aGhlYQABAAQAAAIIAAAAJGhtdHgK" +
        "9QBBAAACLAAAABRsb2NhAAAAAAAAAAAAAAAAbWF4cAAHAAAAAAJAAAAAIAAAAAEAAAAAAAEAAgADAQEBAQEBAgIAAAAAABgAQAAY" +
        "AAYH0wJBAFL4//+fBgACCSoBIRMKAAAAAA4A7fgAAf//9//3/+8B7nvE7hWg7vUvAe6ADAAAAACwACwtAAAAAgMDAQ0FDN0N2gD0" +
        "vPRjVyyV8xwDf/8AAQAA/+wAUAB4AhcLVpkyGE8DAf///87/xAOEAyAAKwAB/84BLCAAAGIAAgr2QAAwAAGCAAUAAEAAAQD/AEAA" +
        "AQEAAAABCQELCwsL//x7eZUACgoKChNgE4gfQBMkAAUUzk1IAAIAAAAAAAAAAgAAAAgMDBT/yL//Ev//////////////////////" +
        "//////////////////n/AgAAAAABAAAAAAAAAAAAAF8PPPUAAAPoAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA" +
        "AAEAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAEAfQAAAJYAAoD6AAUArwAHgAFAAUAAQAAAAYAAAAAAAAAAAAAAAAA" +
        "AAAAAAAAAAAAAAAAAAX/Mvz+ZP0D6PoD+v+W/YAA/X///wD///4G/v/9AvT6+fr/APr+//39DAAHCfwLDQECAwQB/zIrECAsKw==";

    private const string MtxBlocksRunLengthBase64 =
        "gwHLADgRAAEAAAALEQYARFNJRwAAAAEAAAC8AAAACFZETVg4jy0UAAAAxAAAAC1jdnQgFpdoIQAAAPQAAAAdZnBnbbAALC0AAAEU" +
        "AAAABGdseWZKUc8NAAABGAAAAIFoZG141swOEwAAAZwAAAAxaGVhZF8QQN0AAAHQAAAANmhoZWEAAQAEAAACCAAAACRobXR4CvUA" +
        "QQAAAiwAAAAUbG9jYREMAG1heHAABxEEAAJAAAAAIAAAAAERBQABAAIAAxEGAQICEQUAGABAABgABgfTAkEAUvj//58GAAIJKgEh" +
        "EwoRBAAOAO34AAH///f/9//vAe57xO4VoO71LwHugAwRBACwACwtAAAAAgMDAQ0FDN0N2gD0vPRjVyyV8xwDf/8AAQAA/+wAUAB4" +
        "AhcLVpkyGE8DAf///87/xAOEAyAAKwAB/84BLCAAAGIAAgr2QAAwAAGCAAUAAEAAAQD/AEAAAQEAAAABCQERBAv//Ht5lQARBAoT" +
        "YBOIH0ATJAAFFM5NSAACEQcAAgAAAAgMDBT/yL//EhEe//n/AhEEAAERCgBfDzz1AAAD6BElAAERIQAEAfQAAAJYAAoD6AAUArwA" +
        "HgAFAAUAAQAAAAYRGgAIBf8y/P5k/QPo+gP6/5b9gAD9f///AP///gb+//0C9Pr5+v8A+v7//f0MAAcJ/AsNAQIDBAH/MgArECAs" +
        "Kw==";
    private static readonly byte[] s_sfnt = Convert.FromBase64String(SfntBase64);
    private static readonly byte[] s_mtxDefault = Convert.FromBase64String(MtxDefaultBase64);
    private static readonly byte[] s_mtxRunLength = Convert.FromBase64String(MtxRunLengthBase64);
    private static readonly byte[] s_mtxVersion1 = Convert.FromBase64String(MtxVersion1Base64);
    private static readonly byte[] s_mtxStoredMetrics = Convert.FromBase64String(MtxStoredMetricsBase64);
    private static readonly byte[] s_mtxRunBomb = Convert.FromBase64String(MtxRunBombBase64);
    private static readonly byte[] s_woff2Transformed = Convert.FromBase64String(Woff2TransformedBase64);
    private static readonly byte[] s_woff2ExplicitBoxes = Convert.FromBase64String(Woff2ExplicitBoxesBase64);
    private static readonly byte[] s_woff2Collection = Convert.FromBase64String(Woff2CollectionBase64);
    private static readonly byte[] s_woff2TablesTransformed = Convert.FromBase64String(Woff2TablesTransformedBase64);
    private static readonly byte[] s_woff2TablesExplicitBoxes = Convert.FromBase64String(Woff2TablesExplicitBoxesBase64);
    private static readonly byte[] s_woff2TablesCollection = Convert.FromBase64String(Woff2TablesCollectionBase64);
    private static readonly byte[] s_mtxBlocksDefault = Convert.FromBase64String(MtxBlocksDefaultBase64);
    private static readonly byte[] s_mtxBlocksStoredMetrics = Convert.FromBase64String(MtxBlocksStoredMetricsBase64);
    private static readonly byte[] s_mtxBlocksVersion1 = Convert.FromBase64String(MtxBlocksVersion1Base64);
    private static readonly byte[] s_mtxBlocksRunLength = Convert.FromBase64String(MtxBlocksRunLengthBase64);

    /// <summary>Gets the seed TrueType font.</summary>
    public static ReadOnlyMemory<byte> Sfnt => s_sfnt;

    /// <summary>Gets the font as MicroType Express 1.0 (version 3) with the default options of the test encoder: copies, duplicates and hop codes.</summary>
    public static ReadOnlyMemory<byte> MtxDefault => s_mtxDefault;

    /// <summary>Gets the font as MicroType Express with the run-length pre-pass.</summary>
    public static ReadOnlyMemory<byte> MtxRunLength => s_mtxRunLength;

    /// <summary>Gets the font as MicroType Express version 1, whose blocks have no run-length flag.</summary>
    public static ReadOnlyMemory<byte> MtxVersion1 => s_mtxVersion1;

    /// <summary>Gets the font as MicroType Express with its <c>hdmx</c> and <c>VDMX</c> tables stored.</summary>
    public static ReadOnlyMemory<byte> MtxStoredMetrics => s_mtxStoredMetrics;

    /// <summary>Gets a MicroType Express file of 61 bytes whose three blocks are 4,000 zeros each in the run-length pre-pass.</summary>
    public static ReadOnlyMemory<byte> MtxRunBomb => s_mtxRunBomb;

    /// <summary>Gets the font as WOFF 2.0 with the transformed <c>glyf</c> and <c>hmtx</c> tables.</summary>
    public static ReadOnlyMemory<byte> Woff2Transformed => s_woff2Transformed;

    /// <summary>Gets the font as WOFF 2.0 whose transformed <c>glyf</c> table has an explicit bounding box for every glyph.</summary>
    public static ReadOnlyMemory<byte> Woff2ExplicitBoxes => s_woff2ExplicitBoxes;

    /// <summary>Gets two faces of the font as a WOFF 2.0 collection.</summary>
    public static ReadOnlyMemory<byte> Woff2Collection => s_woff2Collection;

    /// <summary>Gets <see cref="Woff2Transformed"/> in the layout of the <c>woff2-tables</c> target (<see cref="Woff2TablesLayout"/>).</summary>
    public static ReadOnlyMemory<byte> Woff2TablesTransformed => s_woff2TablesTransformed;

    /// <summary>Gets <see cref="Woff2ExplicitBoxes"/> in the layout of the <c>woff2-tables</c> target.</summary>
    public static ReadOnlyMemory<byte> Woff2TablesExplicitBoxes => s_woff2TablesExplicitBoxes;

    /// <summary>Gets <see cref="Woff2Collection"/> in the layout of the <c>woff2-tables</c> target.</summary>
    public static ReadOnlyMemory<byte> Woff2TablesCollection => s_woff2TablesCollection;

    /// <summary>Gets the three blocks of <see cref="MtxDefault"/> before LZCOMP, in the layout of the <c>mtx-blocks</c> target (<see cref="MtxBlocksLayout"/>).</summary>
    public static ReadOnlyMemory<byte> MtxBlocksDefault => s_mtxBlocksDefault;

    /// <summary>Gets the three blocks of <see cref="MtxStoredMetrics"/> before LZCOMP, in the layout of the <c>mtx-blocks</c> target.</summary>
    public static ReadOnlyMemory<byte> MtxBlocksStoredMetrics => s_mtxBlocksStoredMetrics;

    /// <summary>Gets the three blocks of <see cref="MtxVersion1"/> before LZCOMP, in the layout of the <c>mtx-blocks</c> target.</summary>
    public static ReadOnlyMemory<byte> MtxBlocksVersion1 => s_mtxBlocksVersion1;

    /// <summary>Gets the three blocks of <see cref="MtxRunLength"/> before LZCOMP, run-length coded, in the layout of the <c>mtx-blocks</c> target.</summary>
    public static ReadOnlyMemory<byte> MtxBlocksRunLength => s_mtxBlocksRunLength;
}
