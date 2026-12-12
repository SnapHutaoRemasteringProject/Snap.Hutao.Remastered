// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

namespace Snap.Hutao.Remastered.Model.Metadata;

// ChapterExcelConfigData.CityId
[ExtendedEnum]
public enum City : uint
{
    None = 0,

    [LocalizationKey(nameof(SH.ModelMetadataCityMondstadt))]
    Mondstadt = 1,

    [LocalizationKey(nameof(SH.ModelMetadataCityLiyue))]
    Liyue = 2,

    [LocalizationKey(nameof(SH.ModelMetadataCityInazuma))]
    Inazuma = 3,

    [LocalizationKey(nameof(SH.ModelMetadataCitySumeru))]
    Sumeru = 4,

    [LocalizationKey(nameof(SH.ModelMetadataCityFontaine))]
    Fontaine = 5,

    [LocalizationKey(nameof(SH.ModelMetadataCityNatlan))]
    Natlan = 6,

    [LocalizationKey(nameof(SH.ModelMetadataCityNodKrai))]
    NodKrai = 7,

    [LocalizationKey(nameof(SH.ModelMetadataCitySnezhnaya))]
    Snezhnaya = 8,
}
