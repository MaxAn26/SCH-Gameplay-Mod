using BaseMod.Core;
using BaseMod.Core.Extensions;
using BaseMod.Core.Utils;
using Il2Cpp;
using MelonLoader;
using Solas.GameplayMod.Components;
using Solas.GameplayMod.Enums;
using static BaseMod.Core.ModConfig;

namespace Solas.GameplayMod.Mods;
internal class RandomEnemyRoleMod
{
    #region Configuration
    internal static MelonPreferences_Entry<bool> Enabled;
    internal static MelonPreferences_Entry<int> MaleChance;
    internal static MelonPreferences_Entry<int> FemaleChance;
    #endregion

    #region States
    internal static bool IsModActive => Enabled.Value;
    internal static bool? MaleDefaultActive = null;
    internal static bool? FemaleDefaultActive = null;

    internal static bool? EnemyActive = null;
    internal static bool EnemyFuta = false;
    #endregion

    #region Storage
    internal static CharacterData Character => CharacterData.Instance;
    #endregion

    internal static void Load(ModConfig config)
    {
        try
        {
            Enabled = config.Entry(nameof(RandomEnemyRoleMod), nameof(Enabled), false,
                "Activates the modification", new AcceptableValueList<bool>([true, false]));
            FemaleChance = config.Entry(nameof(RandomEnemyRoleMod), nameof(FemaleChance), 15,
                "Chance for a female character to change to the opposite role", new AcceptableValueRange<int>(0, 100));
            MaleChance = config.Entry(nameof(RandomEnemyRoleMod), nameof(MaleChance), 15,
                "Chance for a male character to change to the opposite role", new AcceptableValueRange<int>(0, 100));

        }
        catch (Exception ex)
        {
            Core.LogError(ex);
        }
    }

    internal static void Apply(SexSystem sexSystem)
    {
        try
        {
            if (!Enabled.Value)
            {
                return;
            }

            if (sexSystem.Enemy.TryGetComponentWithCast(out GameplayModComponent enemyComponent) && enemyComponent.IsActive)
            {
                if (SexSystem.PlayerAttacker)
                {
                    sexSystem.TargetActive = enemyComponent.IsActive;
                    sexSystem.TargetFuta = enemyComponent.IsFuta;
                }
                else
                {
                    sexSystem.CasterActive = enemyComponent.IsActive;
                    sexSystem.CasterFuta = enemyComponent.IsFuta;
                }

                if (sexSystem.IsThreesome)
                {
                    sexSystem.AssistActive = sexSystem.CasterActive;
                    sexSystem.AssistFuta = !sexSystem.AssistMale && sexSystem.CasterFuta;
                }
            }

        }
        catch (Exception ex)
        {
            Core.LogError(ex);
            return;
        }
    }

    internal static CharacterRole GetRandomRole(bool isMale, CharacterRole defaultRole)
    {
        if (defaultRole is CharacterRole.Any)
        {
            return defaultRole;
        }

        int chance = isMale ? MaleChance.Value : FemaleChance.Value;
        if (RandomUtils.Chance(chance))
        {
            return defaultRole switch
            {
                CharacterRole.Active => CharacterRole.Passive,
                CharacterRole.Passive => CharacterRole.Active,
                _ => defaultRole,
            };
        }

        return defaultRole;
    }
}
