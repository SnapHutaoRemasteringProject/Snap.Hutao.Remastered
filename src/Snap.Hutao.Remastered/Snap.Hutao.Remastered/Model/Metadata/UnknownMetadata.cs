// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

using Snap.Hutao.Remastered.Model.Intrinsic;
using Snap.Hutao.Remastered.Model.Metadata.Item;
using Snap.Hutao.Remastered.Model.Primitive;
using System.Collections.Concurrent;
using MetadataAvatar = Snap.Hutao.Remastered.Model.Metadata.Avatar.Avatar;
using MetadataWeapon = Snap.Hutao.Remastered.Model.Metadata.Weapon.Weapon;

namespace Snap.Hutao.Remastered.Model.Metadata;

/// <summary>
/// Stand-ins for ids the game or the Hutao server already uses but the local metadata does not have yet,
/// for example a character released before the metadata caught up. Each keeps its id, is named
/// "unknown item" and uses the locked icon, so pages can show it instead of failing.
/// </summary>
/// <remarks>
/// One instance per id: statistics use these objects as dictionary keys.
/// </remarks>
internal static class UnknownMetadata
{
    public const string UnknownIconName = "Item_Unknown";

    private static readonly ConcurrentDictionary<AvatarId, MetadataAvatar> Avatars = [];
    private static readonly ConcurrentDictionary<WeaponId, MetadataWeapon> Weapons = [];
    private static readonly ConcurrentDictionary<MaterialId, Material> Materials = [];

    public static MetadataAvatar GetAvatar(AvatarId id)
    {
        return Avatars.GetOrAdd(id, CreateAvatar);
    }

    public static MetadataWeapon GetWeapon(WeaponId id)
    {
        return Weapons.GetOrAdd(id, CreateWeapon);
    }

    public static Material GetMaterial(MaterialId id)
    {
        return Materials.GetOrAdd(id, CreateMaterial);
    }

    public static bool IsUnknown(MetadataAvatar avatar)
    {
        return Avatars.TryGetValue(avatar.Id, out MetadataAvatar? unknown) && ReferenceEquals(unknown, avatar);
    }

    public static bool IsUnknown(MetadataWeapon weapon)
    {
        return Weapons.TryGetValue(weapon.Id, out MetadataWeapon? unknown) && ReferenceEquals(unknown, weapon);
    }

    private static MetadataAvatar CreateAvatar(AvatarId id)
    {
        string name = SH.ModelMetadataUnknownItemName;
        return new()
        {
            Id = id,
            Name = name,
            Description = string.Empty,
            Icon = UnknownIconName,
            SideIcon = UnknownIconName,
            Quality = QualityType.QUALITY_NONE,
            BaseValue = new(),
            GrowCurves = new(),
            SkillDepot = new()
            {
                EnergySkill = new()
                {
                    Name = name,
                    Description = string.Empty,
                    Icon = UnknownIconName,
                    Proud = new() { Parameters = new() },
                },
            },
            FetterInfo = new()
            {
                Title = string.Empty,
                Detail = string.Empty,
                Native = string.Empty,
                VisionBefore = string.Empty,
                ConstellationBefore = string.Empty,
                CvChinese = string.Empty,
                CvJapanese = string.Empty,
                CvEnglish = string.Empty,
                CvKorean = string.Empty,
            },
            NameCard = new()
            {
                Name = name,
                Description = string.Empty,
                Icon = UnknownIconName,
                PicturePrefix = string.Empty,
            },
        };
    }

    private static MetadataWeapon CreateWeapon(WeaponId id)
    {
        return new()
        {
            Id = id,
            Name = SH.ModelMetadataUnknownItemName,
            Description = string.Empty,
            Icon = UnknownIconName,
            AwakenIcon = UnknownIconName,
            RankLevel = QualityType.QUALITY_NONE,
            GrowCurves = new(),
        };
    }

    private static Material CreateMaterial(MaterialId id)
    {
        return new()
        {
            Id = id,
            Name = SH.ModelMetadataUnknownItemName,
            Icon = UnknownIconName,
            Description = string.Empty,
            TypeDescription = string.Empty,
        };
    }
}
