// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

using Snap.Hutao.Remastered.Model.Entity.Abstraction;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Snap.Hutao.Remastered.Model.Entity;

[Table("launch_game_preset_config")]
public sealed class LaunchGamePresetConfig : IAppDbEntity
{
    [Key]
    public Guid InnerId { get; set; }

    public string Name { get; set; } = string.Empty;

    public bool IsActive { get; set; }

    public string SettingsJson { get; set; } = "{}";

    /// <summary>
    /// 尚未命名且没有落库的临时配置，应用时只作为当前设置生效，不写入数据库
    /// </summary>
    [NotMapped]
    public bool IsTransient => InnerId == Guid.Empty && string.IsNullOrWhiteSpace(Name);

    public LaunchGamePresetConfig Clone()
    {
        return new()
        {
            InnerId = InnerId,
            Name = Name,
            IsActive = IsActive,
            SettingsJson = SettingsJson,
        };
    }
}
