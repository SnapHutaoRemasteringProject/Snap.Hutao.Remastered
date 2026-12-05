// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

using Snap.Hutao.Remastered.Model.Intrinsic.Frozen;
using Snap.Hutao.Remastered.Model.Intrinsic;
using Snap.Hutao.Remastered.ViewModel.Cultivation;
using System.Text.RegularExpressions;

namespace Snap.Hutao.Remastered.Model.Metadata.Item;

/// <summary>
/// A material entry. The bundle carries it as a <see cref="DisplayItem"/> sub-message: fields 1-8 at
/// the message root, fields 9-10 in the field-100 sub-message (see <c>Proto/material.proto</c>).
/// </summary>
[ProtoContract]
public sealed partial class Material : DisplayItem
{
    public static readonly Material Default = new()
    {
        Name = "？？？",
        Id = default,
        RankLevel = default,
        ItemType = default,
        Icon = default!,
        Description = "？？？",
        TypeDescription = "？？？",
    };

    [ProtoMember(9)]
    public MaterialType MaterialType { get; init => SetProperty(ref field, value); }

    [ProtoMember(10)]
    public string? EffectDescription { get; init => SetProperty(ref field, value); }

    public bool IsInventoryItem()
    {
        // 原质
        if (Id == 112001U)
        {
            return false;
        }

        // 摩拉 无主的命星
        if (Id == MaterialIds.Mora || Id == MaterialIds.MasterlessStellaFortuna)
        {
            return true;
        }

        if (TypeDescription is null)
        {
            return false;
        }

        if (Regex.IsMatch(TypeDescription, SHRegex.ModelMetadataMaterialLocalSpecialtyRegex))
        {
            return true;
        }

        // Character and Weapon Enhancement Material // 角色与武器培养素材 | 普通/精英怪物掉落
        // Character EXP Material                    // 角色经验素材 | 经验书
        // Character Ascension Material              // 角色突破素材 | 元素晶石
        // Character Talent Material                 // 角色天赋素材 | 天赋本
        // Character Level-Up Material               // 角色培养素材 | 40体BOSS/周本掉落
        // Weapon Enhancement Material               // 武器强化素材 | 魔矿
        // Weapon Ascension Material                 // 武器突破素材 | 武器本
        return IntrinsicFrozen.MaterialTypeDescriptions.Contains(TypeDescription);
    }

    public bool IsResinItem()
    {
        if (Id == MaterialIds.Mora || Id == MaterialIds.WanderersAdvice || Id == MaterialIds.AdventurersExperience || Id == MaterialIds.HeroesWit)
        {
            return true;
        }

        // 无类型 智识之冕
        if (TypeDescription is null || Id == MaterialIds.CrownOfInsight)
        {
            return false;
        }

        return IntrinsicFrozen.ResinMaterialTypeDescriptions.Contains(TypeDescription);
    }

    public bool IsItemOfToday(in TimeSpan offset, bool treatSundayAsTrue = false, bool treatAllMaterialsAsOpenToday = false)
    {
        bool isRotational = MaterialIds.MondayThursdayItems.Contains(Id)
            || MaterialIds.TuesdayFridayItems.Contains(Id)
            || MaterialIds.WednesdaySaturdayItems.Contains(Id);

        if (treatAllMaterialsAsOpenToday)
        {
            // 卡池/版本全开窗口仅豁免“按星期轮换”的副本素材；
            // 无日期限制的素材(首领/周本等)本就天天可刷，不额外标绿
            return isRotational;
        }

        return (DateTimeOffset.Now.ToOffset(offset) - TimeSpan.FromHours(4)).DayOfWeek switch
        {
            DayOfWeek.Monday or DayOfWeek.Thursday => MaterialIds.MondayThursdayItems.Contains(Id),
            DayOfWeek.Tuesday or DayOfWeek.Friday => MaterialIds.TuesdayFridayItems.Contains(Id),
            DayOfWeek.Wednesday or DayOfWeek.Saturday => MaterialIds.WednesdaySaturdayItems.Contains(Id),
            _ => treatSundayAsTrue && isRotational,
        };
    }

    public DaysOfWeek GetDaysOfWeek()
    {
        return MaterialIds.GetDaysOfWeek(Id);
    }
}
