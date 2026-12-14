using System;

/// <summary>
/// The 95 pieces the museum takes: 42 artifacts and 53 minerals (Data/ObjectInformation types
/// "Arch" and "Minerals"), by object index. Every one is the catalog item "object_N".
/// </summary>
internal static class MuseumPieces
{
    internal static readonly int[] Artifacts =
    {
        96, 97, 98, 99, 100, 101, 103, 104, 105, 106, 107, 108, 109, 110, 111, 112, 113, 114, 115, 116, 117, 118, 119,
        120, 121, 122, 123, 124, 125, 126, 127, 579, 580, 581, 582, 583, 584, 585, 586, 587, 588, 589
    };

    internal static readonly int[] Minerals =
    {
        60, 62, 64, 66, 68, 70, 72, 74, 80, 82, 84, 86, 538, 539, 540, 541, 542, 543, 544, 545, 546, 547, 548, 549,
        550, 551, 552, 553, 554, 555, 556, 557, 558, 559, 560, 561, 562, 563, 564, 565, 566, 567, 568, 569, 570, 571,
        572, 573, 574, 575, 576, 577, 578
    };

    internal static int Total => Artifacts.Length + Minerals.Length;

    /// <summary>The object index of a museum piece's item id ("object_96" is 96), or -1.</summary>
    internal static int IndexOf(string itemId)
    {
        if (itemId == null || !itemId.StartsWith("object_", StringComparison.Ordinal) ||
            !int.TryParse(itemId.AsSpan(7), out int index)) return -1;
        return Array.IndexOf(Artifacts, index) >= 0 || Array.IndexOf(Minerals, index) >= 0 ? index : -1;
    }

    internal static bool IsArtifact(int index) => Array.IndexOf(Artifacts, index) >= 0;

    /// <summary>A piece the museum would take now: a museum kind it does not hold yet.</summary>
    internal static bool CanDonate(string itemId, int[] donated)
    {
        int index = IndexOf(itemId);
        return index >= 0 && (donated == null || Array.IndexOf(donated, index) < 0);
    }
}
