using BaseMod.Core.Extensions;
using BaseMod.Core.Interfaces;
using BaseMod.Core.Utils;
using Il2Cpp;
using Il2CppInterop.Runtime.Attributes;
using Il2CppInterop.Runtime.Injection;
using MelonLoader;
using Solas.GameplayMod.Enums;
using Solas.GameplayMod.Models;
using Solas.GameplayMod.Mods;
using UnityEngine;

namespace Solas.GameplayMod.Components;

[RegisterTypeInIl2Cpp]
public class GameplayModComponent : MonoBehaviour, IInitializeComponent
{
    internal SexSystem SexSystem;
    internal bool IsPlayer = false;

    [HideFromIl2Cpp]
    internal CharacterGender Gender { get; private set; } = CharacterGender.None;

    [HideFromIl2Cpp]
    internal CharacterRole Role { get; private set; } = CharacterRole.None;

    internal bool IsActive => Role switch { 
        CharacterRole.Active => true,
        CharacterRole.Passive => false,
        _ => RandomUtils.Chance(50)
    };
    internal bool IsFuta => Gender.HasFlag(CharacterGender.Futa);
    internal bool IsMale => Gender.HasFlag(CharacterGender.Male);

    // Player
    internal PlayerCombat PlayerCombat;

    // Enemy
    internal EnemyAI EnemyAI;
    internal EnemyTraitModel EnemyTrait;
    internal EnemySexModel EnemySexTypes;

    internal Fetish EnemyFetish = Fetish.NoFetish;
    internal Weaknesses AsCasterWeaknesses = Weaknesses.NoWeaknesses;
    internal Weaknesses AsTargetWeaknesses = Weaknesses.NoWeaknesses;
    internal int CorruptionChance;

    #region Il2Cpp .ctor
    static GameplayModComponent() => ClassInjector.RegisterTypeInIl2Cpp<GameplayModComponent>();

    public GameplayModComponent() : base(ClassInjector.DerivedConstructorPointer<GameplayModComponent>()) => ClassInjector.DerivedConstructorBody(this);

    public GameplayModComponent(IntPtr pointer) : base(pointer)
    {

    }
    #endregion

    public void Initialize()
    {
        try
        {
            if (gameObject.TryGetComponentWithCast(out EnemyAI enemyAI))
            {
                Core.LogDebug("Try init enemy...");
                EnemyAI = enemyAI;
                SexSystem = enemyAI.Sexscript;

                InitEnemy();
            }
            else if (gameObject.TryGetComponentWithCast(out PlayerCombat playerCombat))
            {
                Core.LogDebug("Try init player...");
                PlayerCombat = playerCombat;
                SexSystem = playerCombat.Sexscript;

                InitPlayer();
            }
            else
            {
                Destroy(this);
            }

            
        }
        catch (Exception e)
        {
            Core.LogError(e);
            Destroy(this);
        }

        void InitEnemy()
        {
            Gender = EnemyAI.EnSex.EnemyMale ? CharacterGender.Male : CharacterGender.Female;
            Role = EnemyAI.EnSex.EnemyMale 
                ? GetRole(CharacterData.Instance.adultSettingsDATA.EnemyRole) 
                : GetRole(CharacterData.Instance.adultSettingsDATA.EnemyRoleM);

            if (Gender is CharacterGender.Female && RandomFutaMod.BecomeFuta())
            {
                Gender |= CharacterGender.Futa;
            }

            if (RandomEnemyRoleMod.IsModActive)
            {
                Role = RandomEnemyRoleMod.GetRandomRole(EnemyAI.EnSex.EnemyMale, Role);
            }

            if (EnemyTraitsMod.IsModActive)
            {
                EnemyTraitModel trait = EnemyTraitsMod.GetEnemyTrait(EnemyAI.typeOfEnemy);
                if (trait is not null)
                {
                    EnemyTraitsMod.ApplyTrait(EnemyAI, trait);
                    EnemyTrait = trait;
                    Core.LogInfo($"Enemy '{EnemyAI.enemyName}' get {trait.Name} ({trait.TraitType}) trait");
                }
            }

            if (EnemySexExtendMod.IsModActive)
            {
                EnemySexModel sexTypes = EnemySexExtendMod.GetEnemySexModel(EnemyAI.typeOfEnemy);
                if (sexTypes is not null)
                {
                    EnemySexTypes = sexTypes;
                    EnemyFetish = RandomUtils.Flag(EnemySexTypes.AllowedFetishes);
                    AsCasterWeaknesses = RandomUtils.Flag(EnemySexTypes.CasterWeaknesses);
                    AsTargetWeaknesses = RandomUtils.Flag(EnemySexTypes.TargetWeaknesses);
                    CorruptionChance = EnemySexExtendMod.CalculateCorruption(EnemySexTypes.CorruptionChance, EnemyFetish);
                }
            }
        }

        void InitPlayer()
        {
            Gender = CharacterData.Instance.Ismale ? CharacterGender.Male : CharacterGender.Female;
            Role = GetRole(CharacterData.Instance.adultSettingsDATA.PlayerRole);

            if (CharacterData.Instance.adultSettingsDATA.FutaPlayerMode)
            {
                Gender |= CharacterGender.Futa;
            }
        }

        CharacterRole GetRole(int roleId)
        {
            return roleId switch
            {
                0 => CharacterRole.Passive,
                1 => CharacterRole.Active,
                _ => CharacterRole.Any,
            };
        }
    }
}
