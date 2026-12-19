// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

using Snap.Hutao.Remastered.Model;
using Snap.Hutao.Remastered.Model.Intrinsic;
using Snap.Hutao.Remastered.Model.Metadata;
using Snap.Hutao.Remastered.Model.Metadata.Avatar;
using Snap.Hutao.Remastered.Model.Metadata.Converter;
using Snap.Hutao.Remastered.Model.Metadata.Weapon;
using Snap.Hutao.Remastered.Model.Primitive;
using Snap.Hutao.Remastered.Service.AvatarInfo.Factory.Builder;
using Snap.Hutao.Remastered.Service.Metadata.ContextAbstraction;
using Snap.Hutao.Remastered.ViewModel.AvatarProperty;
using Snap.Hutao.Remastered.ViewModel.Wiki;
using Snap.Hutao.Remastered.Web.Hoyolab.Takumi.GameRecord.Avatar;
using System.Collections.Frozen;
using System.Collections.Immutable;
using EntityAvatarInfo = Snap.Hutao.Remastered.Model.Entity.AvatarInfo;
using MetadataAvatar = Snap.Hutao.Remastered.Model.Metadata.Avatar.Avatar;
using MetadataWeapon = Snap.Hutao.Remastered.Model.Metadata.Weapon.Weapon;

namespace Snap.Hutao.Remastered.Service.AvatarInfo.Factory;

public sealed class SummaryAvatarFactory
{
    private readonly DetailedCharacter character;
    private readonly SummaryFactoryMetadataContext context;

    public SummaryAvatarFactory(SummaryFactoryMetadataContext context, EntityAvatarInfo avatarInfo)
    {
        ArgumentNullException.ThrowIfNull(avatarInfo.Info2);

        this.context = context;
        character = avatarInfo.Info2;
    }

    public static AvatarView Create(SummaryFactoryMetadataContext context, EntityAvatarInfo avatarInfo)
    {
        return new SummaryAvatarFactory(context, avatarInfo).Create();
    }

    public AvatarView Create()
    {
        MetadataAvatar avatar = context.GetAvatar(character.Base.Id);

        // A character newer than the local metadata has no skill or constellation data to match against.
        bool isUnknown = UnknownMetadata.IsUnknown(avatar);
        FrozenSet<SkillId> activatedConstellations = FrozenSet<SkillId>.Empty;
        FrozenDictionary<SkillId, SkillLevel> extraLevels = FrozenDictionary<SkillId, SkillLevel>.Empty;
        if (!isUnknown)
        {
            ProcessConstellations(avatar.SkillDepot, character.Constellations, out activatedConstellations, out extraLevels);
        }

        ImmutableArray<AvatarProperty> properties = character.SelectedProperties.SelectAsArray(FightPropertyFormat.ToAvatarProperty);
        properties.SortInPlace(InGameAvatarPropertyComparer.Shared);

        ImmutableArray<FightProperty> recommendedSubProperties = character.RecommendRelicProperty.RecommendProperties.SubPropertyList;
        EnergyType energyType = avatar.SkillDepot.EnergySkill.SpecialEnergyType;
        bool isCritEffective = AvatarIds.IsCritEffective(avatar.Id);

        ImmutableArray<ReliquaryView> reliquaries = character.Relics.SelectAsArray(
            (relic, ctx) => SummaryReliquaryFactory.Create(ctx.context, relic, ctx.recommendedSubProperties, ctx.energyType, ctx.isCritEffective),
            (context: context, recommendedSubProperties: recommendedSubProperties, energyType: energyType, isCritEffective: isCritEffective));

        AvatarView propertyAvatar = new AvatarViewBuilder()
            .SetId(avatar.Id)
            .SetName(isUnknown && !string.IsNullOrEmpty(character.Base.Name) ? character.Base.Name : avatar.Name)
            .SetQuality(avatar.Quality)
            .SetNameCard(AvatarNameCardPicConverter.IconNameToUri(avatar.NameCard.PicturePrefix))
            .SetElement(ElementNameIconConverter.ElementNameToElementType(avatar.FetterInfo.VisionBefore))
            .SetConstellations(avatar.SkillDepot.Talents, activatedConstellations)
            .SetSkills(isUnknown ? [] : avatar.SkillDepot.CompositeSkillsNoInherents, character.Skills.ToFrozenDictionary(s => s.SkillId, s => s.Level), extraLevels)
            .SetFetterLevel(character.Base.Fetter)
            .SetProperties(properties)
            .SetLevelNumber(character.Base.Level)
            .SetWeapon(CreateWeapon(character.Weapon))
            .SetRecommendedProperties(character.RecommendRelicProperty.RecommendProperties)
            .SetReliquaries(reliquaries)
            .SetReliquaryScoreContext(recommendedSubProperties, energyType, isCritEffective)
            .SetScore(reliquaries.Sum(static reliquary => reliquary.ScoreValue))
            .SetCostumeIconOrDefault(character, avatar)
            .SetPromoteLevel(character.Base.PromoteLevel)
            .View;

        return propertyAvatar;
    }

    private static void ProcessConstellations(
        SkillDepot depot,
        ImmutableArray<Constellation> dataConstellations,
        out FrozenSet<SkillId> activatedConstellationIds,
        out FrozenDictionary<SkillId, SkillLevel> extraLevels)
    {
        HashSet<SkillId> constellationIds = [];

        Verify.Operation(depot.Talents.Length == dataConstellations.Length, "Constellation count mismatch");
        foreach ((Model.Metadata.Avatar.Skill _, Constellation dataConstellation) in depot.Talents.Zip(dataConstellations))
        {
            // Constellations are activated in order, so if the current constellation is
            // not activated, all the subsequent constellations will not be activated.
            if (!dataConstellation.IsActived)
            {
                break;
            }

            constellationIds.Add(dataConstellation.Id);
        }

        activatedConstellationIds = constellationIds.ToFrozenSet();
        extraLevels = AvatarSkillExtraLevelResolver.Resolve(depot, dataConstellations);
    }

    private WeaponView CreateWeapon(DetailedWeapon detailedWeapon)
    {
        MetadataWeapon metadataWeapon = context.GetWeapon(detailedWeapon.Id);

        BaseValueInfoMetadataContext baseValueContext = new()
        {
            GrowCurveMap = context.LevelDictionaryWeaponGrowCurveMap,

            // A weapon newer than the local metadata has no grow curves, so its promote data is never read.
            PromoteMap = context.IdDictionaryWeaponLevelPromoteMap.GetValueOrDefault(metadataWeapon.PromoteId) ?? ImmutableDictionary<PromoteLevel, Promote>.Empty,
        };

        ImmutableArray<NameValue<string>> baseValues = BaseValueInfoConverter.ToNameValues(metadataWeapon.GrowCurves.ToPropertyCurveValues(), detailedWeapon.Level, detailedWeapon.PromoteLevel, baseValueContext);

        return new WeaponViewBuilder()
            .SetName(metadataWeapon.Name)
            .SetIcon(EquipIconConverter.IconNameToUri(metadataWeapon.Icon))
            .SetDescription(metadataWeapon.Description)
            .SetLevel(LevelFormat.Format(detailedWeapon.Level))
            .SetQuality(metadataWeapon.Quality)
            .SetEquipType(EquipType.EQUIP_WEAPON)
            .SetId(metadataWeapon.Id)
            .SetLevelNumber(detailedWeapon.Level)
            .SetMainProperty(baseValues.ElementAtOrDefault(0))
            .SetSubProperty(baseValues.ElementAtOrDefault(1))
            .SetAffixLevelNumber(detailedWeapon.AffixLevel)
            .SetAffixName(metadataWeapon.Affix?.Name)
            .SetAffixDescription(metadataWeapon.Affix?.Descriptions.Single(a => a.Level == (detailedWeapon.AffixLevel - 1)).Description)
            .SetWeaponType(metadataWeapon.WeaponType)
            .SetPromoteLevel(detailedWeapon.PromoteLevel)
            .View;
    }
}