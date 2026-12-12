using BaseMod.Core;
using BaseMod.Core.Extensions;
using BaseMod.Core.Utils;
using Il2Cpp;
using Il2CppInterop.Runtime;
using MelonLoader;
using Solas.GameplayMod.Components;
using Solas.GameplayMod.Enums;
using Solas.GameplayMod.Models;

using UnityEngine;
using UnityEngine.SceneManagement;

namespace Solas.GameplayMod.Mods;
internal class SexMoveChoiceMod
{
    #region Configuration
    internal static MelonPreferences_Entry<bool> Enabled;
    internal static MelonPreferences_Entry<bool> ArousalExtention;
    internal static MelonPreferences_Entry<bool> UsePlayerPreferredPositions;
    internal static MelonPreferences_Entry<bool> UsePoseSelectionSystem;
    #endregion

    #region States
    internal static bool IsModActive => Enabled.Value;
    internal static List<SexMoveExtended> SexMoves { get; set; } = [];
    internal static int InteractionCounts { get; set; } = 0;
    #endregion

    #region Storage
    internal static CharacterData Character => CharacterData.Instance;
    internal static SexSystem SexSystem;
    internal static SexMoveExtended LastSexMove;
    #endregion

    internal static void Load(ModConfig config)
    {
        try
        {
            Enabled = config.Entry(nameof(SexMoveChoiceMod), nameof(Enabled), false,
                "Activates the modification", new ModConfig.AcceptableValueList<bool>([true, false]));
            ArousalExtention = config.Entry(nameof(SexMoveChoiceMod), nameof(ArousalExtention), false,
                "Gain arousal according with animation", new ModConfig.AcceptableValueList<bool>([true, false]));
            UsePlayerPreferredPositions = config.Entry(nameof(SexMoveChoiceMod), nameof(UsePlayerPreferredPositions), false,
                "ONLY use preferred positions for player", new ModConfig.AcceptableValueList<bool>([true, false]));
            UsePoseSelectionSystem = config.Entry(nameof(SexMoveChoiceMod), nameof(UsePoseSelectionSystem), true,
                "Use position selection system. Than lower target aroused then higher chance to start a foreplay", new ModConfig.AcceptableValueList<bool>([true, false]));

        }
        catch (Exception ex)
        {
            Core.LogError(ex);
        }
    }

    internal static void Prepare()
    {
        try
        {
            bool fromFile = false;
            if (JsonUtils.TryDeserialize(Core.PluginResources, "SexMoves.json", out List<SexMoveExtended> extendedSexMoves))
            {
                fromFile = true;
            }
            else
            {
                extendedSexMoves = GetExtendedSexMoves();
            }

            if (!fromFile)
            {
                Core.LogInfo("Creating SexMoves.json...");
                List<SexMoveExtended> poses = [];

                Core.LogInfo("Try find SexMoves in Resources");
                Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<UnityEngine.Object> sexMoveObj = Resources.FindObjectsOfTypeAll(Il2CppType.From(typeof(SexMove)));
                foreach (UnityEngine.Object moveObj in sexMoveObj)
                {
                    SexMove sexMove = moveObj.TryCast<SexMove>();
                    if (sexMove is not null)
                    {
                        SexMoveExtended move = extendedSexMoves.FirstOrDefault(em => em.ID == sexMove.ID);
                        if (move is null)
                        {
                            move = SexMoveExtended.FromSexMove(sexMove);
                            move.IsDisabled = true;
                        }

                        move.Name = sexMove.Name;
                        poses.Add(move);
                    }
                }
                Core.LogInfo($"Add {poses.Count}/{sexMoveObj.Count}");

                poses.Sort();
                if (JsonUtils.TrySerialize(Core.PluginResources, "SexMoves.json", poses))
                {
                    extendedSexMoves = poses;
                    Core.LogInfo($"SexMoves.json was created in {Core.PluginResources}");
                    File.WriteAllText($"{Core.PluginResources}/KnownIds.txt", string.Join(", ", extendedSexMoves.Select(m => m.ID)));
                }
                else
                {
                    Core.LogInfo($"SexMoves.json was not created");
                }
            }

            if (extendedSexMoves.Count > 0)
            {
                SexMoves.Clear();
            }

            foreach (SexMoveExtended sexMove in extendedSexMoves)
            {
                if (!Character.statusDATA.DislikedSex.Contains(sexMove.ID))
                {
                    SexMoves.Add(sexMove);
                }
            }
        }
        catch (Exception ex)
        {
            Core.LogError(ex);
        }
    }

    internal static void SetSexID()
    {
        try
        {
            if (!Enabled.Value || SceneManager.GetActiveScene().buildIndex <= 4)
            {
                return;
            }

            if (SexSystem is null)
            {
                return;
            }

            if (SexMoves.Count == 0)
            {
                return;
            }

            if (!SexSystem.Caster.TryGetComponentWithCast(out GameplayModComponent casterComponent) || !SexSystem.Target.TryGetComponentWithCast(out GameplayModComponent targetComponent))
            {
                return;
            }

            SexMoveExtended move = GetSexMove(casterComponent, targetComponent);
            InteractionCounts++;

            if (move is null)
            {
                Core.LogInfo("SexMove is NULL");
                return;
            }

            Core.LogInfo($"Set SexMove: ID: {move.ID}({move.Type}) Name: '{move.Name}'");
            if (move.Type <= 5)
            {
                if (!SexSystem.CasterMale && SexSystem.CasterActive && !SexSystem.CasterFuta)
                {
                    Core.LogInfo("Reset Caster role for Foreplay");
                    SexSystem.CasterActive = false;

                    if (SexSystem.IsThreesome && SexSystem.Assist is not null)
                    {
                        SexSystem.AssistActive = SexSystem.CasterActive;
                    }
                }

                if (!SexSystem.TargetMale && SexSystem.TargetActive && !SexSystem.TargetFuta)
                {
                    Core.LogInfo("Reset Target role for Foreplay");
                    SexSystem.TargetActive = false;
                }
            }

            if (SexSystem.IsThreesome)
            {
                SexSystem.SexType = move.Type;
            }
            else
            {
                SexSystem.SexID = move.ID;
            }
        }
        catch (Exception ex)
        {
            Core.LogError(ex);
        }
    }

    internal static void CheckPlayerArousal(ref int ecstasy)
    {
        try
        {
            if (!Enabled.Value || SceneManager.GetActiveScene().buildIndex <= 4)
            {
                return;
            }

            if (!ArousalExtention.Value)
            {
                return;
            }

            if (SexSystem is null || SexSystem.IsThreesome || SexSystem.SexType is 0 or > 8 || !SexSystem.Player.TryGetComponentWithCast(out PlayerHealthSystem playerHealthSystem))
            {
                return;
            }

            if (LastSexMove is null)
            {
                return;
            }

            if (playerHealthSystem.CurrentAr < playerHealthSystem.MaxAr)
            {
                return;
            }

            CharacterCumCondition cumCondition = SexSystem.PlayerAttacker ? LastSexMove.Caster.Cum : LastSexMove.Target.Cum;

            if (!cumCondition.HasFlag(CharacterCumCondition.Always))
            {
                if (cumCondition.HasFlag(CharacterCumCondition.SexToy))
                {
                    if (Character.statusDATA.IsBoundVibrator == 0 && Character.statusDATA.IsBoundPlug == 0 && Character.statusDATA.IsBoundNippleClamps == 0)
                    {
                        ecstasy /= 2;
                    }
                }
                else
                {
                    switch (SexSystem.Stage)
                    {
                        case 1:
                            if (!cumCondition.HasFlag(CharacterCumCondition.Dominated) && !cumCondition.HasFlag(CharacterCumCondition.FullDominated))
                            {
                                ecstasy = RandomUtils.Chance(30, 1, 0);
                            }

                            break;
                        case 2:
                            if (!cumCondition.HasFlag(CharacterCumCondition.Dominated) && !cumCondition.HasFlag(CharacterCumCondition.PreDominated))
                            {
                                ecstasy = RandomUtils.Chance(30, 1, 0);
                            }

                            break;
                        case 3:
                            if (!cumCondition.HasFlag(CharacterCumCondition.Idle))
                            {
                                ecstasy = RandomUtils.Chance(30, 1, 0);
                            }

                            break;
                        case 4:
                            if (!cumCondition.HasFlag(CharacterCumCondition.Dominating) && !cumCondition.HasFlag(CharacterCumCondition.PreDominating))
                            {
                                ecstasy = RandomUtils.Chance(30, 1, 0);
                            }

                            break;
                        case 5:
                            if (!cumCondition.HasFlag(CharacterCumCondition.Dominating) && !cumCondition.HasFlag(CharacterCumCondition.FullDominating))
                            {
                                ecstasy = RandomUtils.Chance(30, 1, 0);
                            }

                            break;
                        default:
                            break;
                    }
                }
            }

        }
        catch (Exception ex)
        {
            Core.LogError(ex);
        }
    }

    internal static void CheckEnemyArousal(ref int damage)
    {
        try
        {
            if (!Enabled.Value || SceneManager.GetActiveScene().buildIndex <= 4)
            {
                return;
            }

            if (!ArousalExtention.Value)
            {
                return;
            }

            if (SexSystem is null || SexSystem.IsThreesome || SexSystem.SexType is 0 or > 8 || SexSystem.Sexstatus is not SEXSTATUS.Fucking)
            {
                return;
            }

            if (LastSexMove is null)
            {
                return;
            }

            CharacterCumCondition cumCondition = !SexSystem.PlayerAttacker ? LastSexMove.Caster.Cum : LastSexMove.Target.Cum;

            if (!cumCondition.HasFlag(CharacterCumCondition.Always))
            {
                if (cumCondition.HasFlag(CharacterCumCondition.SexToy))
                {
                    damage = 0;
                }
                else
                {
                    switch (SexSystem.Stage)
                    {
                        case 1:
                            if (!cumCondition.HasFlag(CharacterCumCondition.Dominated) && !cumCondition.HasFlag(CharacterCumCondition.FullDominated))
                            {
                                damage = RandomUtils.Chance(30, 1, 0);
                            }

                            break;
                        case 2:
                            if (!cumCondition.HasFlag(CharacterCumCondition.Dominated) && !cumCondition.HasFlag(CharacterCumCondition.PreDominated))
                            {
                                damage = RandomUtils.Chance(30, 1, 0);
                            }

                            break;
                        case 3:
                            if (!cumCondition.HasFlag(CharacterCumCondition.Idle))
                            {
                                damage = RandomUtils.Chance(30, 1, 0);
                            }

                            break;
                        case 4:
                            if (!cumCondition.HasFlag(CharacterCumCondition.Dominating) && !cumCondition.HasFlag(CharacterCumCondition.PreDominating))
                            {
                                damage = RandomUtils.Chance(30, 1, 0);
                            }

                            break;
                        case 5:
                            if (!cumCondition.HasFlag(CharacterCumCondition.Dominating) && !cumCondition.HasFlag(CharacterCumCondition.FullDominating))
                            {
                                damage = RandomUtils.Chance(30, 1, 0);
                            }

                            break;
                        default:
                            break;
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Core.LogError(ex);
        }
    }

    internal static bool IsCharacterCorrupted()
    {
        try
        {
            if (!Enabled.Value || SceneManager.GetActiveScene().buildIndex <= 4)
            {
                return false;
            }

            if (!SexSystem.PlayerAttacker)
            {
                return RandomUtils.Chance((Character.statusDATA.TrainedLevel * 0.4f + Character.statusDATA.CorruptionLevel * 0.6f) / 10f);
            }
            else
            {
                int chance = SexSystem.Enemy.GetComponentWithCast<GameplayModComponent>()?.CorruptionChance ?? 0;
                return RandomUtils.Chance(chance);
            }
        }
        catch (Exception ex)
        {
            Core.LogError(ex);
            return false;
        }
    }

    private static SexMoveExtended GetSexMove(GameplayModComponent casterComponent, GameplayModComponent targetComponent)
    {
        GameplayModComponent enemyCharacter = SexSystem.Enemy.GetComponentWithCast<GameplayModComponent>();
        EnemySexModel enemySexTypes = enemyCharacter?.EnemySexTypes;
        bool isCollared = IsCharacterCorrupted();
        SexPositionType positionType = enemyCharacter.EnemyTrait is not null && enemyCharacter.EnemyTrait.SexTypes.Count != 0
            ? SexPositionType.All
            : GetSexPositionType();
        List<SexMoveExtended> sexMoves = [];
        foreach (SexMoveExtended sexMove in SexMoves)
        {
            if (sexMove.IsDisabled)
            {
                continue;
            }

            // Enemy trait sex type should be used always if they setted
            if (enemyCharacter is not null && enemyCharacter.EnemyTrait is not null && enemyCharacter.EnemyTrait.SexTypes.Count != 0 && !enemyCharacter.EnemyTrait.SexTypes.Contains(sexMove.Type))
            {
                continue;
            }
            else
            {
                switch (positionType)
                {
                    case SexPositionType.Foreplay:
                        if (sexMove.Type is >= 5)
                        {
                            continue;
                        }

                        break;
                    case SexPositionType.Other:
                        if (sexMove.Type != 5)
                        {
                            continue;
                        }

                        break;
                    case SexPositionType.Sex:
                        if (sexMove.Type is < 6)
                        {
                            continue;
                        }

                        break;
                    default:
                        break;
                }
            }

            if (sexMove.IsCommand && !isCollared)
            {
                continue;
            }

            if (SexSystem.PlayerAttacker)
            {
                if (UsePlayerPreferredPositions.Value && !Character.statusDATA.PreferredSex.Contains(sexMove.ID))
                {
                    continue;
                }
            }
            else
            {
                if (enemySexTypes is not null)
                {
                    if (!enemySexTypes.UseTag && !enemySexTypes.CheckSexMove(sexMove.ID))
                    {
                        continue;
                    }
                    else if (enemySexTypes.UseTag && !enemySexTypes.CheckSexTag(sexMove))
                    {
                        continue;
                    }
                }
            }

            if ((sexMove.Caster.Gender & casterComponent.Gender) == 0)
            {
                continue;
            }

            if ((sexMove.Caster.Role & casterComponent.Role) == 0)
            {
                continue;
            }

            if ((sexMove.Target.Gender & targetComponent.Gender) == 0)
            {
                continue;
            }

            if ((sexMove.Target.Role & targetComponent.Role) == 0)
            {
                continue;
            }

            sexMoves.Add(sexMove);
        }

        if (sexMoves.Count == 0)
        {
            return null;
        }

        sexMoves.Shuffle();
        SexMoveExtended move = sexMoves.RandomItem();
        LastSexMove = move;
        return move;
    }

    private static SexPositionType GetSexPositionType()
    {
        if (UsePoseSelectionSystem.Value)
        {
            float sexChance = 1f - Mathf.Exp(-InteractionCounts / 2f); // /2 управляет “скоростью” роста
            float foreplayChance = 1f - sexChance;

            float rnd = RandomUtils.Float(0f, 1f);

            if (rnd < foreplayChance * 0.8f)
            {
                return SexPositionType.Foreplay;
            }
            else if (rnd < foreplayChance)
            {
                return SexPositionType.Other;
            }

            return SexPositionType.Sex;
        }

        return SexPositionType.All;
    }

    private static List<SexMoveExtended> GetExtendedSexMoves()
    {
        List<SexMoveExtended> sexMoves = [
            new() {
                IsDisabled = false,
                Type = 1,
                ID = 1,
                Name = "Ground oral",
                Description = "Get to the ground to perform oral",
                Caster = new() {
                    Cum = CharacterCumCondition.SexToy,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Sensual | SexTag.Service | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 1,
                ID = 2,
                Name = "Kneeling oral (Perform)",
                Description = "Get on your knees and perform and give an oral to your partner.",
                Caster = new() {
                    Cum = CharacterCumCondition.SexToy,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Generic | SexTag.Service | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 1,
                ID = 3,
                Name = "Kneeling oral (Command)",
                Description = "Command your partner to get on their knees and give you an oral.",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.SexToy,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = true,
                IsPerform = false,
                SexTags = SexTag.Dominant | SexTag.Generic | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 1,
                ID = 4,
                Name = "Kneeling oral II (Perform)",
                Description = "Get on your knees and perform and give an oral to your ",
                Caster = new() {
                    Cum = CharacterCumCondition.SexToy,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Generic | SexTag.Service | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 1,
                ID = 5,
                Name = "Kneeling oral II (Command)",
                Description = "Command your partner to get on their knees and give you an oral",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.SexToy,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = true,
                IsPerform = false,
                SexTags = SexTag.Dominant | SexTag.Generic | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 1,
                ID = 6,
                Name = "Ground oral II (Perform)",
                Description = "Get on top of your partner and fuck their mouth",
                Caster = new() {
                    Cum = CharacterCumCondition.SexToy,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Rough | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 1,
                ID = 7,
                Name = "Wrestler's oral",
                Description = "Get on top of your partner, and make them give you an oral",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.SexToy,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Universal | SexTag.Wresting
            },
            new() {
                IsDisabled = false,
                Type = 1,
                ID = 8,
                Name = "Trap N suck",
                Description = "Trap your opponent, and sit on top of their face",
                Caster = new() {
                    Cum = CharacterCumCondition.Dominated,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Universal | SexTag.Wresting
            },
            new() {
                IsDisabled = false,
                Type = 1,
                ID = 9,
                Name = "Ground sixty nine",
                Description = "Get to ground with your partner in a sixty nine position",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Generic | SexTag.Service | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 1,
                ID = 10,
                Name = "Standing sixty nine",
                Description = "Grab your partner and give and oral to them, while they give you an oral as well",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Universal | SexTag.Wresting
            },
            new() {
                IsDisabled = false,
                Type = 1,
                ID = 11,
                Name = "Folded pin oral",
                Description = "Sit on your partners face, trying to pin them down.",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female,
                    Role = CharacterRole.Passive
                },
                Target = new() {
                    Cum = CharacterCumCondition.SexToy,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Smothering | SexTag.Wresting
            },
            new() {
                IsDisabled = false,
                Type = 1,
                ID = 12,
                Name = "Ground oral III (Perform)",
                Description = "Get on to the ground and give an oral to your partner.",
                Caster = new() {
                    Cum = CharacterCumCondition.SexToy,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Generic | SexTag.Service | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 1,
                ID = 13,
                Name = "Ground oral III (Command)",
                Description = "Command your partner to get on their knees and give you an oral",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.SexToy,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = true,
                IsPerform = false,
                SexTags = SexTag.Dominant | SexTag.Generic | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 1,
                ID = 14,
                Name = "Kneeling oral III (Perform)",
                Description = "Get on your knees and perform  an oral to your partner",
                Caster = new() {
                    Cum = CharacterCumCondition.SexToy,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Rough | SexTag.Service | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 1,
                ID = 15,
                Name = "Kneeling oral III (Command)",
                Description = "Command your partner to get on their knees and give you an oral",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.SexToy,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = true,
                IsPerform = false,
                SexTags = SexTag.Dominant | SexTag.Rough | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 1,
                ID = 16,
                Name = "Kneeling oral IV (Perform)",
                Description = "Get on your knees and perform  an oral to your partner",
                Caster = new() {
                    Cum = CharacterCumCondition.SexToy,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Rough | SexTag.Service | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 1,
                ID = 17,
                Name = "Kneeling oral IV (Command)",
                Description = "Command your partner to get on their knees and give you an oral",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.SexToy,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = true,
                IsPerform = false,
                SexTags = SexTag.Dominant | SexTag.Rough | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 1,
                ID = 18,
                Name = "Ground oral II (Command)",
                Description = "Get to the ground and command your partner to fuck your mouth",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.SexToy,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = true,
                IsPerform = false,
                SexTags = SexTag.Rough | SexTag.Service | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 1,
                ID = 19,
                Name = "Hips up oral (Perform)",
                Description = "Grab your partners hips up and give them an oral",
                Caster = new() {
                    Cum = CharacterCumCondition.SexToy,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Sensual | SexTag.Service | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 1,
                ID = 20,
                Name = "Hips up oral (Command)",
                Description = "Lay on the ground and command your partner to pick up your hips and give you oral",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.SexToy,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = true,
                IsPerform = false,
                SexTags = SexTag.Dominant | SexTag.Sensual | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 1,
                ID = 21,
                Name = "Kneeling oral V (Perform)",
                Description = "Get on your knees and perform  an oral to your partner",
                Caster = new() {
                    Cum = CharacterCumCondition.SexToy,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Rough | SexTag.Service | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 1,
                ID = 22,
                Name = "Kneeling oral V (Command)",
                Description = "Command your partner to get on their knees and give you an oral",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.SexToy,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = true,
                IsPerform = false,
                SexTags = SexTag.Dominant | SexTag.Rough | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 1,
                ID = 23,
                Name = "Laying oral (perform)",
                Description = "-",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Sensual | SexTag.Service | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 1,
                ID = 24,
                Name = "Laying oral (Command)",
                Description = "",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = true,
                IsPerform = false,
                SexTags = SexTag.Dominant | SexTag.Sensual | SexTag.Universal
            },
            new() {
                IsDisabled = true,
                Type = 1,
                ID = 25,
                Name = "Random Oral (Perform)",
                Description = "Perform a random oral on your partner",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Service | SexTag.Universal
            },
            new() {
                IsDisabled = true,
                Type = 1,
                ID = 26,
                Name = "Random Oral (Command)",
                Description = "Command your partner to perform an oral on you",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = true,
                IsPerform = false,
                SexTags = SexTag.Dominant | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 1,
                ID = 29,
                Name = "Wrestler oral II (Perform)",
                Description = "Get to the ground to perform oral",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Service | SexTag.Universal | SexTag.Wresting
            },
            new() {
                IsDisabled = false,
                Type = 1,
                ID = 30,
                Name = "Wrestler oral II (Command)",
                Description = "Get to the ground to perform oral",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = true,
                IsPerform = false,
                SexTags = SexTag.Dominant | SexTag.Universal | SexTag.Wresting
            },
            new() {
                IsDisabled = false,
                Type = 1,
                ID = 33,
                Name = "Sensual oral (Perform)",
                Description = "Get to the ground to perform oral",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Sensual | SexTag.Service | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 1,
                ID = 34,
                Name = "Sensual oral (Command)",
                Description = "Get to the ground to perform oral",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = true,
                IsPerform = false,
                SexTags = SexTag.Dominant | SexTag.Sensual | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 1,
                ID = 35,
                Name = "Atlantean Oral (Perform)",
                Description = "Get to the ground to perform oral",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Rough | SexTag.Service | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 1,
                ID = 36,
                Name = "Atlantean Oral (Command)",
                Description = "Get to the ground to perform oral",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = true,
                IsPerform = false,
                SexTags = SexTag.Dominant | SexTag.Rough | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 2,
                ID = 51,
                Name = "Standing handjob",
                Description = "While standing perform a handjob on your partner",
                Caster = new() {
                    Cum = CharacterCumCondition.FullDominated,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.PreDominated | CharacterCumCondition.Idle | CharacterCumCondition.Dominating,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Generic | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 2,
                ID = 52,
                Name = "Table handjob",
                Description = "While having your knees on the ground, perform a handjob to your partner (who is also on this position)",
                Caster = new() {
                    Cum = CharacterCumCondition.Dominated | CharacterCumCondition.Idle,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Generic | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 2,
                ID = 53,
                Name = "Piledriver handjob",
                Description = "Perform a piledriver movement, and then a handjob on your partner",
                Caster = new() {
                    Cum = CharacterCumCondition.Dominated,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Futa | CharacterGender.Male,
                    Role = CharacterRole.Active
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Universal | SexTag.Wresting
            },
            new() {
                IsDisabled = false,
                Type = 2,
                ID = 54,
                Name = "Ground handjob",
                Description = "While laying on the ground, perform a handjob to your partner",
                Caster = new() {
                    Cum = CharacterCumCondition.Dominated | CharacterCumCondition.Idle | CharacterCumCondition.PreDominating,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.PreDominated | CharacterCumCondition.Idle | CharacterCumCondition.Dominating,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Sensual | SexTag.Service | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 2,
                ID = 55,
                Name = "Trap handjob",
                Description = "Sit behind your partner, trap their body and then perform a handjob",
                Caster = new() {
                    Cum = CharacterCumCondition.Dominated,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Rough | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 2,
                ID = 56,
                Name = "Trap handjob II",
                Description = "Stand behind your partner and give them a handjob",
                Caster = new() {
                    Cum = CharacterCumCondition.Dominated,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Rough | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 2,
                ID = 57,
                Name = "Legscissor handjob",
                Description = "Trap your partners head with your legs and give them a handjob",
                Caster = new() {
                    Cum = CharacterCumCondition.Dominated,
                    Gender = CharacterGender.Female,
                    Role = CharacterRole.Passive
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Wresting
            },
            new() {
                IsDisabled = false,
                Type = 2,
                ID = 58,
                Name = "Bodyscissors handjob",
                Description = "Trap your partners torso with your legs and give them a handjob",
                Caster = new() {
                    Cum = CharacterCumCondition.Dominated | CharacterCumCondition.Idle | CharacterCumCondition.PreDominating,
                    Gender = CharacterGender.Female,
                    Role = CharacterRole.Passive
                },
                Target = new() {
                    Cum = CharacterCumCondition.PreDominated | CharacterCumCondition.Idle | CharacterCumCondition.Dominating,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Wresting
            },
            new() {
                IsDisabled = false,
                Type = 2,
                ID = 59,
                Name = "Mounting handjob",
                Description = "Mount on your partners chest and perform a handjob.",
                Caster = new() {
                    Cum = CharacterCumCondition.Dominated | CharacterCumCondition.Idle | CharacterCumCondition.PreDominating,
                    Gender = CharacterGender.Female,
                    Role = CharacterRole.Passive
                },
                Target = new() {
                    Cum = CharacterCumCondition.PreDominated | CharacterCumCondition.Idle | CharacterCumCondition.Dominating,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Generic | SexTag.Sensual | SexTag.Service | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 2,
                ID = 60,
                Name = "Legscissor handjob II",
                Description = "Trap your partners head with your legs and give them a handjob",
                Caster = new() {
                    Cum = CharacterCumCondition.Dominated | CharacterCumCondition.Idle | CharacterCumCondition.PreDominating,
                    Gender = CharacterGender.Female,
                    Role = CharacterRole.Passive
                },
                Target = new() {
                    Cum = CharacterCumCondition.PreDominated | CharacterCumCondition.Idle | CharacterCumCondition.Dominating,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Wresting
            },
            new() {
                IsDisabled = false,
                Type = 2,
                ID = 61,
                Name = "Kneeling trap handjob",
                Description = "knee behind your partner, trap their body and then perform a handjob",
                Caster = new() {
                    Cum = CharacterCumCondition.Dominated | CharacterCumCondition.Idle | CharacterCumCondition.PreDominating,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.PreDominated | CharacterCumCondition.Idle | CharacterCumCondition.Dominating,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Generic | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 2,
                ID = 62,
                Name = "Backbreaker handjob",
                Description = "Perform a wrestling movement on your partner and give them a handjob",
                Caster = new() {
                    Cum = CharacterCumCondition.SexToy,
                    Gender = CharacterGender.Futa | CharacterGender.Male,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Rough | SexTag.Universal | SexTag.Wresting
            },
            new() {
                IsDisabled = false,
                Type = 2,
                ID = 63,
                Name = "Wrestler handjob I",
                Description = "Perform a wrestling movement on your partner and give them a handjob",
                Caster = new() {
                    Cum = CharacterCumCondition.Dominated | CharacterCumCondition.Idle | CharacterCumCondition.PreDominating,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.PreDominated | CharacterCumCondition.Idle | CharacterCumCondition.Dominating,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Universal | SexTag.Wresting
            },
            new() {
                IsDisabled = false,
                Type = 2,
                ID = 64,
                Name = "Wrestler handjob II",
                Description = "Perform a wrestling movement on your partner and give them a handjob",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Universal | SexTag.Wresting
            },
            new() {
                IsDisabled = false,
                Type = 2,
                ID = 65,
                Name = "Wrestler handjob III",
                Description = "Perform a wrestling movement on your partner and give them a handjob",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Universal | SexTag.Wresting
            },
            new() {
                IsDisabled = false,
                Type = 2,
                ID = 66,
                Name = "Wrestler handjob IV",
                Description = "Perform a wrestling movement on your partner and give them a handjob",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Universal | SexTag.Wresting
            },
            new() {
                IsDisabled = false,
                Type = 2,
                ID = 67,
                Name = "Kneeling handjob I (Perform)",
                Description = "Get on your knees and perform a handjob to your partner",
                Caster = new() {
                    Cum = CharacterCumCondition.Dominated | CharacterCumCondition.Idle | CharacterCumCondition.PreDominating,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Sensual | SexTag.Service | SexTag.Universal
            },
            new() {
                IsDisabled = true,
                Type = 2,
                ID = 70,
                Name = "Random handjob",
                Description = "Perform a random handjob to your partner",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 2,
                ID = 71,
                Name = "Kneeling handjob I (Command)",
                Description = "Command your partner to get on their knees and perform a handjob to you",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Dominated | CharacterCumCondition.Idle | CharacterCumCondition.PreDominating,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = true,
                IsPerform = false,
                SexTags = SexTag.Dominant | SexTag.Sensual | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 2,
                ID = 72,
                Name = "Kissing handjob",
                Description = "Kiss your partner and give them a handjob",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = false,
                SexTags = SexTag.Sensual | SexTag.Service | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 2,
                ID = 74,
                Name = "Spoiling handjob (Perform)",
                Description = "Grab your partner and perform a handjob",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Sensual | SexTag.Service | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 2,
                ID = 75,
                Name = "Spoiling handjob (Command)",
                Description = "Command your partner to spoil you and give you a handjob",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = true,
                IsPerform = false,
                SexTags = SexTag.Sensual | SexTag.Service | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 3,
                ID = 101,
                Name = "Boob lick",
                Description = "Grab your partners boobs and lick them",
                Caster = new() {
                    Cum = CharacterCumCondition.Dominated,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female | CharacterGender.Futa,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Generic | SexTag.Service | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 3,
                ID = 102,
                Name = "Boob grab",
                Description = "Grab your partners boobs, or make your partner grab yours",
                Caster = new() {
                    Cum = CharacterCumCondition.SexToy,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Generic | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 3,
                ID = 103,
                Name = "Breast smother",
                Description = "Use your boobs to smother your partner",
                Caster = new() {
                    Cum = CharacterCumCondition.Dominated,
                    Gender = CharacterGender.Female | CharacterGender.Futa,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Generic | SexTag.Smothering
            },
            new() {
                IsDisabled = false,
                Type = 3,
                ID = 104,
                Name = "Bearhug titsuck",
                Description = "Perform a bearhug on your partner and then suck her boobs",
                Caster = new() {
                    Cum = CharacterCumCondition.SexToy,
                    Gender = CharacterGender.Futa | CharacterGender.Male,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female | CharacterGender.Futa,
                    Role = CharacterRole.Passive
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Wresting
            },
            new() {
                IsDisabled = false,
                Type = 3,
                ID = 105,
                Name = "Kneeling titjob I (Perform)",
                Description = "Get on your knees and perform a titjob to your partner",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female | CharacterGender.Futa,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Futa | CharacterGender.Male,
                    Role = CharacterRole.Active
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Generic | SexTag.Sensual | SexTag.Service
            },
            new() {
                IsDisabled = false,
                Type = 3,
                ID = 106,
                Name = "Laying titjob (Perform)",
                Description = "Get to the ground and perform a titjob to your partner",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female | CharacterGender.Futa,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Futa | CharacterGender.Male,
                    Role = CharacterRole.Active
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Generic | SexTag.Sensual | SexTag.Service
            },
            new() {
                IsDisabled = false,
                Type = 3,
                ID = 107,
                Name = "Laying titjob II (Perform)",
                Description = "Get on your knees, pick your partners hips up and perform a titjob",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female | CharacterGender.Futa,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Futa | CharacterGender.Male,
                    Role = CharacterRole.Active
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Sensual | SexTag.Service
            },
            new() {
                IsDisabled = false,
                Type = 3,
                ID = 108,
                Name = "Headscissor titjob",
                Description = "Trap your partner with your legs and perform a titjob",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female | CharacterGender.Futa,
                    Role = CharacterRole.Passive
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Futa | CharacterGender.Male,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Wresting
            },
            new() {
                IsDisabled = false,
                Type = 3,
                ID = 109,
                Name = "Trap breast fondle",
                Description = "Sit behind your partner and grab her boobs",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Futa | CharacterGender.Male,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female | CharacterGender.Futa,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Wresting
            },
            new() {
                IsDisabled = false,
                Type = 3,
                ID = 110,
                Name = "Breastsmother II",
                Description = "Attempt to erotically smother your partner with your boobs",
                Caster = new() {
                    Cum = CharacterCumCondition.SexToy,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female | CharacterGender.Futa,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Smothering | SexTag.Universal | SexTag.Wresting
            },
            new() {
                IsDisabled = false,
                Type = 3,
                ID = 111,
                Name = "Laying titjob III (Perform)",
                Description = "Get on your knees, pick your partners hips up and perform a titjob",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female | CharacterGender.Futa,
                    Role = CharacterRole.Passive
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Futa | CharacterGender.Male,
                    Role = CharacterRole.Active
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Service | SexTag.Wresting
            },
            new() {
                IsDisabled = false,
                Type = 3,
                ID = 112,
                Name = "Kneeling titjob II (Perform)",
                Description = "Get on your knees, pick your partners hips up and perform a titjob",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female | CharacterGender.Futa,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Futa | CharacterGender.Male,
                    Role = CharacterRole.Active
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Sensual | SexTag.Service
            },
            new() {
                IsDisabled = false,
                Type = 3,
                ID = 113,
                Name = "Backbreaker tit suck",
                Description = "Perform a wrestling move on your partner and suck their breasts",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Futa | CharacterGender.Male,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female | CharacterGender.Futa,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Rough | SexTag.Universal | SexTag.Wresting
            },
            new() {
                IsDisabled = false,
                Type = 3,
                ID = 114,
                Name = "Ground titfuck II (Perform)",
                Description = "Lay on your partner and fuck their tits",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Futa | CharacterGender.Male,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female | CharacterGender.Futa,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Rough
            },
            new() {
                IsDisabled = false,
                Type = 3,
                ID = 115,
                Name = "Ground titfuck I (Perform)",
                Description = "Get on top of your partner and fuck her tits",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Futa | CharacterGender.Male,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female | CharacterGender.Futa,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Rough
            },
            new() {
                IsDisabled = false,
                Type = 3,
                ID = 116,
                Name = "Kneeling titjob III (Perform)",
                Description = "Get on your knees and grab your breasts to perform a titjob",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female | CharacterGender.Futa,
                    Role = CharacterRole.Passive
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Sensual | SexTag.Service
            },
            new() {
                IsDisabled = false,
                Type = 3,
                ID = 117,
                Name = "Kneeling breastsmother",
                Description = "Attempt to erotically smother your partner with your boobs",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.SexToy,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Smothering | SexTag.Universal | SexTag.Wresting
            },
            new() {
                IsDisabled = false,
                Type = 3,
                ID = 118,
                Name = "Wrestlers breastsmother",
                Description = "Attempt to erotically smother your partner with your boobs",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.SexToy,
                    Gender = CharacterGender.Futa | CharacterGender.Male,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Smothering | SexTag.Universal | SexTag.Wresting
            },
            new() {
                IsDisabled = false,
                Type = 3,
                ID = 119,
                Name = "Kneeling titjob IV (Perform)",
                Description = "Get on your knees, pick your breasts and perform a titjob",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female | CharacterGender.Futa,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Futa | CharacterGender.Male,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Rough | SexTag.Service
            },
            new() {
                IsDisabled = true,
                Type = 3,
                ID = 120,
                Name = "Random breastplay",
                Description = "Perform a random breastplay type movement",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = false,
                SexTags = SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 3,
                ID = 121,
                Name = "Piledriver titjob",
                Description = "Get on your knees, pick your breasts and perform a titjob",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female | CharacterGender.Futa,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Wresting
            },
            new() {
                IsDisabled = false,
                Type = 3,
                ID = 122,
                Name = "Kneeling titjob I (Command)",
                Description = "Command your partner to get on their knees and performa titjob to you",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Futa | CharacterGender.Male,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female | CharacterGender.Futa,
                    Role = CharacterRole.Any
                },
                IsCommand = true,
                IsPerform = false,
                SexTags = SexTag.Dominant | SexTag.Generic
            },
            new() {
                IsDisabled = false,
                Type = 3,
                ID = 123,
                Name = "Kneeling titjob II (Command)",
                Description = "Command your partner to get on their knees and performa titjob to you",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Futa | CharacterGender.Male,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female | CharacterGender.Futa,
                    Role = CharacterRole.Any
                },
                IsCommand = true,
                IsPerform = false,
                SexTags = SexTag.Dominant | SexTag.Sensual
            },
            new() {
                IsDisabled = false,
                Type = 3,
                ID = 124,
                Name = "Kneeling titjob III (Command)",
                Description = "Command your partner to get on their knees and performa titjob to you",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Futa | CharacterGender.Male,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female | CharacterGender.Futa,
                    Role = CharacterRole.Any
                },
                IsCommand = true,
                IsPerform = false,
                SexTags = SexTag.Dominant | SexTag.Sensual
            },
            new() {
                IsDisabled = false,
                Type = 3,
                ID = 125,
                Name = "Kneeling titjob IV (Command)",
                Description = "Command your partner to get on their knees and performa titjob to you",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Futa | CharacterGender.Male,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female | CharacterGender.Futa,
                    Role = CharacterRole.Any
                },
                IsCommand = true,
                IsPerform = false,
                SexTags = SexTag.Dominant | SexTag.Rough
            },
            new() {
                IsDisabled = false,
                Type = 3,
                ID = 126,
                Name = "Laying titjob I (Command)",
                Description = "Command your partner to get on their knees and performa titjob to you",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Futa | CharacterGender.Male,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female | CharacterGender.Futa,
                    Role = CharacterRole.Any
                },
                IsCommand = true,
                IsPerform = false,
                SexTags = SexTag.Dominant | SexTag.Generic
            },
            new() {
                IsDisabled = false,
                Type = 3,
                ID = 127,
                Name = "Laying titjob II (Command)",
                Description = "Command your partner to get on their knees and performa titjob to you",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Futa | CharacterGender.Male,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female | CharacterGender.Futa,
                    Role = CharacterRole.Any
                },
                IsCommand = true,
                IsPerform = false,
                SexTags = SexTag.Dominant | SexTag.Sensual
            },
            new() {
                IsDisabled = false,
                Type = 3,
                ID = 128,
                Name = "Laying titjob III (Command)",
                Description = "Command your partner to get on their knees and performa titjob to you",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Futa | CharacterGender.Male,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female | CharacterGender.Futa,
                    Role = CharacterRole.Any
                },
                IsCommand = true,
                IsPerform = false,
                SexTags = SexTag.Dominant | SexTag.Wresting
            },
            new() {
                IsDisabled = false,
                Type = 3,
                ID = 129,
                Name = "Ground titfuck 1 (Command)",
                Description = "Command your partner to get on their knees and performa titjob to you",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Futa | CharacterGender.Male,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female | CharacterGender.Futa,
                    Role = CharacterRole.Any
                },
                IsCommand = true,
                IsPerform = false,
                SexTags = SexTag.Dominant | SexTag.Rough
            },
            new() {
                IsDisabled = false,
                Type = 3,
                ID = 130,
                Name = "Ground titfuck II (Command)",
                Description = "Command your partner to get on their knees and performa titjob to you",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Futa | CharacterGender.Male,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female | CharacterGender.Futa,
                    Role = CharacterRole.Any
                },
                IsCommand = true,
                IsPerform = false,
                SexTags = SexTag.Dominant | SexTag.Rough
            },
            new() {
                IsDisabled = false,
                Type = 3,
                ID = 131,
                Name = "Sensual laying titjob (Perform)",
                Description = "Seductively perform a titjob on your partner",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female | CharacterGender.Futa,
                    Role = CharacterRole.Passive
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female | CharacterGender.Futa,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Sensual | SexTag.Service
            },
            new() {
                IsDisabled = false,
                Type = 3,
                ID = 132,
                Name = "Sensual laying titjob (Command)",
                Description = "Tell your partner to perform a titjob on you",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = true,
                IsPerform = false,
                SexTags = SexTag.Dominant | SexTag.Sensual | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 3,
                ID = 133,
                Name = "Wrestlers titjob (Perform)",
                Description = "Seductively perform a titjob on your partner",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female | CharacterGender.Futa,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Futa | CharacterGender.Male,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Service | SexTag.Wresting
            },
            new() {
                IsDisabled = false,
                Type = 3,
                ID = 134,
                Name = "Wrestlers titjob (Command)",
                Description = "Tell your partner to perform a titjob on you",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Futa | CharacterGender.Male,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female | CharacterGender.Futa,
                    Role = CharacterRole.Any
                },
                IsCommand = true,
                IsPerform = false,
                SexTags = SexTag.Dominant | SexTag.Universal | SexTag.Wresting
            },
            new() {
                IsDisabled = false,
                Type = 4,
                ID = 151,
                Name = "Standing footjob I",
                Description = "Grab your partners legs and perform a footjob",
                Caster = new() {
                    Cum = CharacterCumCondition.Dominated | CharacterCumCondition.Idle | CharacterCumCondition.PreDominating,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.PreDominated | CharacterCumCondition.Idle | CharacterCumCondition.Dominating,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Generic | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 4,
                ID = 152,
                Name = "Laying footjob",
                Description = "Get to the ground and perform a footjob to your partner",
                Caster = new() {
                    Cum = CharacterCumCondition.Dominated,
                    Gender = CharacterGender.Female | CharacterGender.Futa,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Futa | CharacterGender.Male,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Generic
            },
            new() {
                IsDisabled = false,
                Type = 4,
                ID = 153,
                Name = "Laying footjob II",
                Description = "Get to the ground and perform a footjob to your partner",
                Caster = new() {
                    Cum = CharacterCumCondition.Dominated | CharacterCumCondition.Idle | CharacterCumCondition.PreDominating,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.PreDominated | CharacterCumCondition.Idle | CharacterCumCondition.Dominating,
                    Gender = CharacterGender.Futa | CharacterGender.Male,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Generic | SexTag.Service | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 4,
                ID = 154,
                Name = "Trap footjob",
                Description = "Sit behind your partner, trap their body and perform a footjob",
                Caster = new() {
                    Cum = CharacterCumCondition.Dominated,
                    Gender = CharacterGender.Female | CharacterGender.Futa,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Futa | CharacterGender.Male,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Wresting
            },
            new() {
                IsDisabled = false,
                Type = 4,
                ID = 155,
                Name = "Wrestlers footjob",
                Description = "Trap your partners head with your legs and perform a footjob",
                Caster = new() {
                    Cum = CharacterCumCondition.Dominated,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Futa | CharacterGender.Male,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Universal | SexTag.Wresting
            },
            new() {
                IsDisabled = false,
                Type = 4,
                ID = 156,
                Name = "Asssmother footjob",
                Description = "Drag your partners face to your ass and perform a footjob",
                Caster = new() {
                    Cum = CharacterCumCondition.Dominated,
                    Gender = CharacterGender.Female,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Futa | CharacterGender.Male,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Sensual | SexTag.Smothering
            },
            new() {
                IsDisabled = false,
                Type = 4,
                ID = 157,
                Name = "Facesit footjob (Perform)",
                Description = "Sit on top of your partners face and perform a footjob",
                Caster = new() {
                    Cum = CharacterCumCondition.SexToy,
                    Gender = CharacterGender.Female,
                    Role = CharacterRole.Passive
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Futa | CharacterGender.Male,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Sensual | SexTag.Service
            },
            new() {
                IsDisabled = false,
                Type = 4,
                ID = 158,
                Name = "Laying footjob III",
                Description = "Command your partner to lay down and perform a footjob",
                Caster = new() {
                    Cum = CharacterCumCondition.Dominated,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Futa | CharacterGender.Male,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Rough | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 4,
                ID = 159,
                Name = "Standing footjob II",
                Description = "Grab your partners legs and perform a footjob",
                Caster = new() {
                    Cum = CharacterCumCondition.Dominated | CharacterCumCondition.Idle | CharacterCumCondition.PreDominating,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.PreDominated | CharacterCumCondition.Idle | CharacterCumCondition.Dominating,
                    Gender = CharacterGender.Futa | CharacterGender.Male,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Universal | SexTag.Wresting
            },
            new() {
                IsDisabled = false,
                Type = 4,
                ID = 160,
                Name = "Stepping footjob (Perform)",
                Description = "Make your partner lay on the ground and perform a footjob",
                Caster = new() {
                    Cum = CharacterCumCondition.FullDominated,
                    Gender = CharacterGender.Female,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Futa | CharacterGender.Male,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Rough | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 4,
                ID = 161,
                Name = "Facesit footjob (Command)",
                Description = "Lay on your back and command your partner to sit on top of your face and perform a footjob",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Futa | CharacterGender.Male,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female,
                    Role = CharacterRole.Any
                },
                IsCommand = true,
                IsPerform = false,
                SexTags = SexTag.Dominant | SexTag.Sensual | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 4,
                ID = 162,
                Name = "Seductive footjob (Perform)",
                Description = "",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female | CharacterGender.Futa,
                    Role = CharacterRole.Passive
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Futa | CharacterGender.Male,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Sensual | SexTag.Service
            },
            new() {
                IsDisabled = false,
                Type = 4,
                ID = 163,
                Name = "Seductive footjob (Command)",
                Description = "",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Futa | CharacterGender.Male,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female | CharacterGender.Futa,
                    Role = CharacterRole.Any
                },
                IsCommand = true,
                IsPerform = false,
                SexTags = SexTag.Dominant | SexTag.Sensual | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 4,
                ID = 166,
                Name = "Trap footjob II",
                Description = "Trap your partner and perform a footjob",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Futa | CharacterGender.Male,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Universal | SexTag.Wresting
            },
            new() {
                IsDisabled = true,
                Type = 4,
                ID = 167,
                Name = "Random footjob",
                Description = "Perform a random footjob",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = false,
                SexTags = SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 4,
                ID = 168,
                Name = "Stepping footjob (Command)",
                Description = "Make your partner lay on the ground and perform a footjob",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Futa | CharacterGender.Male,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.FullDominating,
                    Gender = CharacterGender.Female,
                    Role = CharacterRole.Any
                },
                IsCommand = true,
                IsPerform = false,
                SexTags = SexTag.Dominant | SexTag.Rough | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 4,
                ID = 169,
                Name = "Villain footjob (Perform)",
                Description = "Get behind your partner and perform a kinky footjob",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Futa | CharacterGender.Male,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Rough | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 4,
                ID = 170,
                Name = "Villain footjob (Command)",
                Description = "Command your partner to perform a kinky footjob",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Futa | CharacterGender.Male,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female,
                    Role = CharacterRole.Any
                },
                IsCommand = true,
                IsPerform = false,
                SexTags = SexTag.Rough | SexTag.Service | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 4,
                ID = 171,
                Name = "Spoiling footjob (Perform)",
                Description = "Grab your partner and perform a footjob",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Sensual | SexTag.Service | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 4,
                ID = 172,
                Name = "Spoiling footjob (Command)",
                Description = "Command your partner to spoil you and give you a footjob",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = true,
                IsPerform = false,
                SexTags = SexTag.Sensual | SexTag.Service | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 5,
                ID = 201,
                Name = "Standing kiss",
                Description = "While standing grab and kiss your partner",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female | CharacterGender.Futa,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Sensual | SexTag.Service | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 5,
                ID = 202,
                Name = "Ground kiss",
                Description = "Get to the ground with your partner and kiss them",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female | CharacterGender.Futa,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Sensual | SexTag.Service | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 5,
                ID = 203,
                Name = "Ass tease",
                Description = "Stand in front of your partner and teasse them with your ass",
                Caster = new() {
                    Cum = CharacterCumCondition.SexToy,
                    Gender = CharacterGender.Female | CharacterGender.Futa,
                    Role = CharacterRole.Passive
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Futa | CharacterGender.Male,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Sensual | SexTag.Service
            },
            new() {
                IsDisabled = false,
                Type = 5,
                ID = 204,
                Name = "Bearhug",
                Description = "Grab and lift your partner in a bearhug",
                Caster = new() {
                    Cum = CharacterCumCondition.Dominated,
                    Gender = CharacterGender.Futa | CharacterGender.Male,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female | CharacterGender.Futa,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Wresting
            },
            new() {
                IsDisabled = false,
                Type = 5,
                ID = 205,
                Name = "Ass smother",
                Description = "Grab your partner and put their face in your ass",
                Caster = new() {
                    Cum = CharacterCumCondition.Dominated,
                    Gender = CharacterGender.Female,
                    Role = CharacterRole.Passive
                },
                Target = new() {
                    Cum = CharacterCumCondition.Dominating,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Sensual
            },
            new() {
                IsDisabled = false,
                Type = 5,
                ID = 206,
                Name = "Facesit (Perform)",
                Description = "Sit on top of your partners face",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female | CharacterGender.Futa,
                    Role = CharacterRole.Passive
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Generic | SexTag.Smothering
            },
            new() {
                IsDisabled = false,
                Type = 5,
                ID = 207,
                Name = "Assjob",
                Description = "Sit on top of your partner and arouse them with your ass",
                Caster = new() {
                    Cum = CharacterCumCondition.SexToy,
                    Gender = CharacterGender.Female | CharacterGender.Futa,
                    Role = CharacterRole.Passive
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Sensual | SexTag.Service
            },
            new() {
                IsDisabled = false,
                Type = 5,
                ID = 208,
                Name = "Laying thighjob (Perform)",
                Description = "While laying on top of your partner perform a thighjob",
                Caster = new() {
                    Cum = CharacterCumCondition.FullDominated,
                    Gender = CharacterGender.Female,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Futa | CharacterGender.Male,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Service | SexTag.Universal | SexTag.Wresting
            },
            new() {
                IsDisabled = false,
                Type = 5,
                ID = 209,
                Name = "Standing thighjob (Perform)",
                Description = "While standing perform a thighjob on your partner",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female,
                    Role = CharacterRole.Passive
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Futa | CharacterGender.Male,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Generic | SexTag.Service | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 5,
                ID = 210,
                Name = "Standing spanking",
                Description = "While standing spank your partners ass",
                Caster = new() {
                    Cum = CharacterCumCondition.Dominated,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Rough | SexTag.Spanking | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 5,
                ID = 211,
                Name = "Ground spanking",
                Description = "Bring your partner to the ground and spank their ass",
                Caster = new() {
                    Cum = CharacterCumCondition.Dominated | CharacterCumCondition.Idle,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Rough | SexTag.Spanking | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 5,
                ID = 212,
                Name = "Wrestlers spanking",
                Description = "Grapple with your partner and attempt to spank them",
                Caster = new() {
                    Cum = CharacterCumCondition.Dominated,
                    Gender = CharacterGender.Futa | CharacterGender.Male,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Dominating,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Spanking | SexTag.Universal | SexTag.Wresting
            },
            new() {
                IsDisabled = false,
                Type = 5,
                ID = 213,
                Name = "Facesit II",
                Description = "Sit on top of your partners face",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female | CharacterGender.Futa,
                    Role = CharacterRole.Passive
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Generic | SexTag.Smothering | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 5,
                ID = 214,
                Name = "Ground assjob",
                Description = "Lay down and let your partner get on top of you and perform an assjob to them",
                Caster = new() {
                    Cum = CharacterCumCondition.SexToy,
                    Gender = CharacterGender.Female | CharacterGender.Futa,
                    Role = CharacterRole.Passive
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female | CharacterGender.Futa,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Sensual | SexTag.Service
            },
            new() {
                IsDisabled = false,
                Type = 5,
                ID = 215,
                Name = "Facesit (Command)",
                Description = "Command your partner to sit on your face",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Futa | CharacterGender.Male,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female,
                    Role = CharacterRole.Any
                },
                IsCommand = true,
                IsPerform = false,
                SexTags = SexTag.Generic | SexTag.Service | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 5,
                ID = 216,
                Name = "Facesit II (Command)",
                Description = "Command your partner to sit on your face",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Futa | CharacterGender.Male,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female,
                    Role = CharacterRole.Any
                },
                IsCommand = true,
                IsPerform = false,
                SexTags = SexTag.Generic | SexTag.Service | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 5,
                ID = 217,
                Name = "Laying thighjob (Command)",
                Description = "Lay on the ground and command your partner to perform a thighjob",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Futa | CharacterGender.Male,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Dominating,
                    Gender = CharacterGender.Female,
                    Role = CharacterRole.Any
                },
                IsCommand = true,
                IsPerform = false,
                SexTags = SexTag.Dominant | SexTag.Universal | SexTag.Wresting
            },
            new() {
                IsDisabled = false,
                Type = 5,
                ID = 218,
                Name = "Standing thighjob (Command)",
                Description = "Command your partner to perform a thighjob on you",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Futa | CharacterGender.Male,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female,
                    Role = CharacterRole.Any
                },
                IsCommand = true,
                IsPerform = false,
                SexTags = SexTag.Dominant | SexTag.Generic | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 5,
                ID = 219,
                Name = "Standing thighjob II (Perform)",
                Description = "While standing perform a thighjob on your partner",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female | CharacterGender.Futa,
                    Role = CharacterRole.Passive
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Futa | CharacterGender.Male,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Rough | SexTag.Service | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 5,
                ID = 220,
                Name = "Standing thighjob II (Command)",
                Description = "Command your partner to perform a thighjob on you",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Futa | CharacterGender.Male,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female,
                    Role = CharacterRole.Any
                },
                IsCommand = true,
                IsPerform = false,
                SexTags = SexTag.Dominant | SexTag.Rough | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 5,
                ID = 221,
                Name = "Submission spanking (Perform)",
                Description = "Grab your partner, pin them to the ground and spank their butt",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Futa | CharacterGender.Male,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Rough | SexTag.Spanking | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 5,
                ID = 222,
                Name = "Laying thighjob II (Perform)",
                Description = "While laying on top of your partner perform a thighjob",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Futa | CharacterGender.Male,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Sensual | SexTag.Service | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 5,
                ID = 223,
                Name = "Laying thighjob II (Command)",
                Description = "Lay on the ground and command your partner to perform a thighjob",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Futa | CharacterGender.Male,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female,
                    Role = CharacterRole.Any
                },
                IsCommand = true,
                IsPerform = false,
                SexTags = SexTag.Dominant | SexTag.Sensual | SexTag.Universal
            },
            new() {
                IsDisabled = true,
                Type = 5,
                ID = 225,
                Name = "Random other (Perform)",
                Description = "Perform a random movement of the other type",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Service | SexTag.Universal
            },
            new() {
                IsDisabled = true,
                Type = 5,
                ID = 226,
                Name = "Random other (Command)",
                Description = "Perform a random movement of the other type",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = true,
                IsPerform = false,
                SexTags = SexTag.Dominant | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 5,
                ID = 227,
                Name = "Submission spanking (Command)",
                Description = "SexTag.Sensually command your partner to pin you down and spank your butt",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = true,
                IsPerform = false,
                SexTags = SexTag.Rough | SexTag.Spanking | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 5,
                ID = 228,
                Name = "Riding spanking (Perform)",
                Description = "Pin your partner legs and get on top to spank their butt",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female | CharacterGender.Futa,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Futa | CharacterGender.Male,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Spanking | SexTag.Universal | SexTag.Wresting
            },
            new() {
                IsDisabled = false,
                Type = 5,
                ID = 229,
                Name = "Riding spanking (Command)",
                Description = "SexTag.Sensually command your partner to pin you down and spank your butt",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Futa | CharacterGender.Male,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female | CharacterGender.Futa,
                    Role = CharacterRole.Any
                },
                IsCommand = true,
                IsPerform = false,
                SexTags = SexTag.Spanking | SexTag.Universal | SexTag.Wresting
            },
            new() {
                IsDisabled = false,
                Type = 6,
                ID = 251,
                Name = "Laying Missionary I",
                Description = "The classical missionary position.",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Generic | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 6,
                ID = 252,
                Name = "Laying Missionary II",
                Description = "The classical missionary position.",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Generic
            },
            new() {
                IsDisabled = false,
                Type = 6,
                ID = 253,
                Name = "Laying Missionary III",
                Description = "The classical missionary position.",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Rough
            },
            new() {
                IsDisabled = false,
                Type = 6,
                ID = 254,
                Name = "Laying Missionary IV",
                Description = "The classical missionary position.",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Rough
            },
            new() {
            IsDisabled = false,
            Type = 6,
            ID = 255,
            Name = "Laying Missionary V",
            Description = "The classical missionary position.",
            Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Generic | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 6,
                ID = 256,
                Name = "Side missionary",
                Description = "The classical missionary position.",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Generic
            },
            new() {
                IsDisabled = false,
                Type = 6,
                ID = 257,
                Name = "Leg up missionary I",
                Description = "The classical missionary position.",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Generic | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 6,
                ID = 258,
                Name = "Leg up missionary II",
                Description = "The classical missionary position.",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Rough
            },
            new() {
                IsDisabled = false,
                Type = 6,
                ID = 259,
                Name = "Legtrap missionary",
                Description = "Trap your partner with your legs and have missionary sex",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female | CharacterGender.Futa,
                    Role = CharacterRole.Passive
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Wresting
            },
            new() {
                IsDisabled = false,
                Type = 6,
                ID = 260,
                Name = "Piledriver missionary",
                Description = "Perform a piledriver maneuver and have missionary sex with your partner",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Wresting
            },
            new() {
                IsDisabled = false,
                Type = 6,
                ID = 261,
                Name = "Lifted missionary",
                Description = "Lift your partner to have missionary sex",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female | CharacterGender.Futa,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Universal | SexTag.Wresting
            },
            new() {
                IsDisabled = false,
                Type = 6,
                ID = 262,
                Name = "Standing missionary",
                Description = "While standing have missionary sex with your partner",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female | CharacterGender.Futa,
                    Role = CharacterRole.Any
                },
                IsCommand = true,
                IsPerform = false,
                SexTags = SexTag.Dominant | SexTag.Sensual | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 6,
                ID = 263,
                Name = "Leg crossed missionary",
                Description = "While laying, have missionary sex with your partner",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female | CharacterGender.Futa,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Sensual
            },
            new() {
                IsDisabled = false,
                Type = 6,
                ID = 264,
                Name = "Laying missionary VI",
                Description = "While laying, have missionary sex with your partner",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Rough
            },
            new() {
                IsDisabled = false,
                Type = 6,
                ID = 265,
                Name = "Spreader missionary",
                Description = "While laying, have missionary sex with your partner",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Wresting
            },
            new() {
                IsDisabled = false,
                Type = 6,
                ID = 266,
                Name = "Reverse Piledriver missionary",
                Description = "While laying, have missionary sex with your partner",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Wresting
            },
            new() {
                IsDisabled = false,
                Type = 6,
                ID = 267,
                Name = "Dominant missionary",
                Description = "Enter a SexTag.dominant missionary position where you press your partner against the ground",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Rough | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 6,
                ID = 268,
                Name = "Leglock missionary",
                Description = "Perform a double leglock on your partner and enter a missionary position",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Universal | SexTag.Wresting
            },
            new() {
                IsDisabled = false,
                Type = 6,
                ID = 269,
                Name = "Standing missionary II",
                Description = "Enter a missionary position while standing with your partner",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = true,
                IsPerform = false,
                SexTags = SexTag.Sensual | SexTag.Service | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 6,
                ID = 270,
                Name = "Leg up missionary III",
                Description = "Enter a missionary position while picking up your partners leg",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female | CharacterGender.Futa,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Sensual | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 6,
                ID = 271,
                Name = "Leg up missionary IV",
                Description = "Enter a missionary position while picking up your partners leg",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Rough | SexTag.Service | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 6,
                ID = 272,
                Name = "Tight missionary",
                Description = "Enter a very tight missionary position with your partner",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female | CharacterGender.Futa,
                    Role = CharacterRole.Passive
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Sensual | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 6,
                ID = 274,
                Name = "Succubus missionary",
                Description = "Enter a very tight missionary position with your partner",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female | CharacterGender.Futa,
                    Role = CharacterRole.Passive
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Sensual | SexTag.Service | SexTag.Universal
            },
            new() {
                IsDisabled = true,
                Type = 6,
                ID = 276,
                Name = "Random missionary",
                Description = "Perform a random missionary with your partner",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 6,
                ID = 278,
                Name = "Embracing missionary",
                Description = "Embrace your partner into missionary sex",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = false,
                SexTags = SexTag.Sensual | SexTag.Service | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 6,
                ID = 279,
                Name = "Sensual missionary",
                Description = "Get to the ground and have missionary sex",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female | CharacterGender.Futa,
                    Role = CharacterRole.Passive
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = false,
                SexTags = SexTag.Sensual | SexTag.Service
            },
            new() {
                IsDisabled = false,
                Type = 6,
                ID = 280,
                Name = "Dominant lifted missionary",
                Description = "Lift your partner to have missionary sex",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Futa | CharacterGender.Male,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Rough
            },
            new() {
                IsDisabled = false,
                Type = 6,
                ID = 282,
                Name = "Atlantean missionary",
                Description = "Get to the ground to perform oral",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Universal | SexTag.Wresting
            },
            new() {
                IsDisabled = false,
                Type = 6,
                ID = 283,
                Name = "Villain missionary",
                Description = "Get to the ground to perform oral",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Rough | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 6,
                ID = 285,
                Name = "Deep wrestler missionary",
                Description = "Perform a wrestling move on your partner and enter a missionary position",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Rough | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 7,
                ID = 301,
                Name = "Doggystyle I",
                Description = "The classical doggystyle position.",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Generic
            },
            new() {
                IsDisabled = false,
                Type = 7,
                ID = 302,
                Name = "Doggystyle II",
                Description = "The classical doggystyle position.",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female | CharacterGender.Futa,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Generic
            },
            new() {
                IsDisabled = false,
                Type = 7,
                ID = 303,
                Name = "Doggystyle III",
                Description = "The classical doggystyle position.",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Generic | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 7,
                ID = 304,
                Name = "Sitting doggystyle II",
                Description = "The classical doggystyle position.",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female | CharacterGender.Futa,
                    Role = CharacterRole.Passive
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Active
                },
                IsCommand = true,
                IsPerform = false,
                SexTags = SexTag.Sensual | SexTag.Service
            },
            new() {
                IsDisabled = false,
                Type = 7,
                ID = 305,
                Name = "Kneeling doggystyle",
                Description = "The classical doggystyle position.",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = true,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Rough
            },
            new() {
                IsDisabled = false,
                Type = 7,
                ID = 306,
                Name = "Prone doggystyle I",
                Description = "The classical doggystyle position.",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Generic
            },
            new() {
                IsDisabled = false,
                Type = 7,
                ID = 307,
                Name = "Prone doggystyle II",
                Description = "The classical doggystyle position.",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Passive
                },
                IsCommand = true,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Sensual
            },
            new() {
                IsDisabled = false,
                Type = 7,
                ID = 308,
                Name = "Side doggystyle I",
                Description = "The classical doggystyle position.",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female | CharacterGender.Futa,
                    Role = CharacterRole.Any
                },
                IsCommand = true,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Sensual
            },
            new() {
                IsDisabled = false,
                Type = 7,
                ID = 309,
                Name = "Side doggystyle II",
                Description = "The classical doggystyle position.",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = true,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Generic
            },
            new() {
                IsDisabled = false,
                Type = 7,
                ID = 310,
                Name = "Standing doggystyle I",
                Description = "The classical doggystyle position.",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female | CharacterGender.Futa,
                    Role = CharacterRole.Any
                },
                IsCommand = true,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Generic | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 7,
                ID = 311,
                Name = "Standing doggystyle II",
                Description = "The classical doggystyle position.",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female | CharacterGender.Futa,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Wresting
            },
            new() {
                IsDisabled = false,
                Type = 7,
                ID = 312,
                Name = "Prone Doggystyle III",
                Description = "The classical doggystyle position.",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = true,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Rough
            },
            new() {
                IsDisabled = false,
                Type = 7,
                ID = 313,
                Name = "Prone Doggystyle IV",
                Description = "The classical doggystyle position.",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = true,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Rough
            },
            new() {
                IsDisabled = false,
                Type = 7,
                ID = 314,
                Name = "Sitting doggystyle I",
                Description = "The classical doggystyle position.",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Passive
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Active
                },
                IsCommand = true,
                IsPerform = false,
                SexTags = SexTag.Sensual | SexTag.Service
            },
            new() {
                IsDisabled = false,
                Type = 7,
                ID = 315,
                Name = "Doggystyle IV",
                Description = "The classical doggystyle position.",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female | CharacterGender.Futa,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Universal | SexTag.Wresting
            },
            new() {
                IsDisabled = false,
                Type = 7,
                ID = 316,
                Name = "Standing doggystyle III",
                Description = "The classical doggystyle position.",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Wresting
            },
            new() {
                IsDisabled = false,
                Type = 7,
                ID = 317,
                Name = "Prone Doggystyle V",
                Description = "The classical doggystyle position.",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Wresting
            },
            new() {
                IsDisabled = false,
                Type = 7,
                ID = 318,
                Name = "Laying doggystyle",
                Description = "The classical doggystyle position.",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Sensual
            },
            new() {
                IsDisabled = false,
                Type = 7,
                ID = 319,
                Name = "Deep doggystyle",
                Description = "Grab your partner and make them get on their knees and then penetrate them",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Rough
            },
            new() {
                IsDisabled = false,
                Type = 7,
                ID = 320,
                Name = "Bend doggystyle",
                Description = "Grab your partner and make them bend over before penetrating them",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Wresting
            },
            new() {
                IsDisabled = false,
                Type = 7,
                ID = 321,
                Name = "Wheelbarrow doggystyle",
                Description = "Grab your partners legs and penetrate them",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Wresting
            },
            new() {
                IsDisabled = false,
                Type = 7,
                ID = 322,
                Name = "Prone Doggystyle VI",
                Description = "The classical doggystyle position.",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = true,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Generic
            },
            new() {
                IsDisabled = false,
                Type = 7,
                ID = 323,
                Name = "Prone Doggystyle VII",
                Description = "The classical doggystyle position.",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Rough
            },
            new() {
                IsDisabled = true,
                Type = 7,
                ID = 324,
                Name = "Random doggystyle",
                Description = "Perform a random doggystyle possition with your partner",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.None
            },
            new() {
                IsDisabled = false,
                Type = 7,
                ID = 325,
                Name = "Lifted doggystyle",
                Description = "Get to the ground to perform oral",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Wresting
            },
            new() {
                IsDisabled = false,
                Type = 7,
                ID = 326,
                Name = "Villain prone doggystyle",
                Description = "Get on a kinky doggystyle position",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Rough
            },
            new() {
                IsDisabled = false,
                Type = 7,
                ID = 328,
                Name = "Wrestler standing doggystyle",
                Description = "Grab your partner and fuck them doggystyle",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Wresting
            },
            new() {
                IsDisabled = false,
                Type = 7,
                ID = 329,
                Name = "Rough standing doggystyle",
                Description = "Grab your partner and fuck them doggystyle",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Rough
            },
            new() {
                IsDisabled = false,
                Type = 7,
                ID = 330,
                Name = "Pinned doggystyle",
                Description = "Pin your partner in a doggystyle position",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Wresting
            },
            new() {
                IsDisabled = false,
                Type = 7,
                ID = 331,
                Name = "Villain standing doggystyle",
                Description = "Get behind your partner and perform kinky doggystyle",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Rough
            },
            new() {
                IsDisabled = false,
                Type = 7,
                ID = 332,
                Name = "Wrestler doggystyle",
                Description = "Get behind your partner and perform kinky doggystyle",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Wresting
            },
            new() {
                IsDisabled = false,
                Type = 7,
                ID = 333,
                Name = "Villain lifted doggystyle",
                Description = "Grab and lift your partner for kinky sex",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Rough
            },
            new() {
                IsDisabled = false,
                Type = 7,
                ID = 334,
                Name = "Sensual doggystyle",
                Description = "Perform a SexTag.sensual doggystyle sex",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = true,
                IsPerform = true,
                SexTags = SexTag.Sensual | SexTag.Service | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 7,
                ID = 335,
                Name = "Trapped doggystyle",
                Description = "Get your partner into a doggystyle position",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = false,
                SexTags = SexTag.Dominant | SexTag.Generic
            },
            new() {
                IsDisabled = false,
                Type = 7,
                ID = 336,
                Name = "Tight doggystyle",
                Description = "Get your partner into a doggystyle position",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = false,
                SexTags = SexTag.Dominant | SexTag.Generic
            },
            new() {
                IsDisabled = false,
                Type = 7,
                ID = 337,
                Name = "Villain kneeling doggystyle",
                Description = "Get your partner into a doggystyle position",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Rough
            },
            new() {
                IsDisabled = false,
                Type = 8,
                ID = 351,
                Name = "Hugfuck",
                Description = "Hug your partner and have sex",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = true,
                IsPerform = true,
                SexTags = SexTag.Generic | SexTag.Service | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 8,
                ID = 352,
                Name = "Reverse cowgirl",
                Description = "Make your partner ride you while not looking at you",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female | CharacterGender.Futa,
                    Role = CharacterRole.Passive
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Active
                },
                IsCommand = true,
                IsPerform = false,
                SexTags = SexTag.Generic | SexTag.Service
            },
            new() {
                IsDisabled = false,
                Type = 8,
                ID = 353,
                Name = "Cowgirl I",
                Description = "The classic cowgirl position with your partner on top of you",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female | CharacterGender.Futa,
                    Role = CharacterRole.Passive
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = true,
                IsPerform = false,
                SexTags = SexTag.Sensual | SexTag.Service
            },
            new() {
                IsDisabled = false,
                Type = 8,
                ID = 354,
                Name = "Cowgirl II",
                Description = "Your partner rides you in a classic cowgirl motion",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female | CharacterGender.Futa,
                    Role = CharacterRole.Passive
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = true,
                IsPerform = false,
                SexTags = SexTag.Generic | SexTag.Service
            },
            new() {
                IsDisabled = false,
                Type = 8,
                ID = 355,
                Name = "Cowgirl III",
                Description = "Your partner rides you in a classic cowgirl motion",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female | CharacterGender.Futa,
                    Role = CharacterRole.Passive
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = true,
                IsPerform = false,
                SexTags = SexTag.Sensual | SexTag.Service
            },
            new() {
                IsDisabled = false,
                Type = 8,
                ID = 356,
                Name = "Splits cowgirl I",
                Description = "Your partner rides you with their legs completely open",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female | CharacterGender.Futa,
                    Role = CharacterRole.Passive
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = true,
                IsPerform = false,
                SexTags = SexTag.Dominant | SexTag.Rough
            },
            new() {
                IsDisabled = false,
                Type = 8,
                ID = 357,
                Name = "Amazon cowgirl",
                Description = "Your partner rides you while having a great deal of control",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female | CharacterGender.Futa,
                    Role = CharacterRole.Passive
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = true,
                IsPerform = false,
                SexTags = SexTag.Dominant | SexTag.Rough
            },
            new() {
                IsDisabled = false,
                Type = 8,
                ID = 358,
                Name = "Forced rider I",
                Description = "You make your partner ride you, while controling the motion",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Rough
            },
            new() {
                IsDisabled = false,
                Type = 8,
                ID = 359,
                Name = "Forced rider II",
                Description = "You make your partner ride you, while controling the motion",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Rough
            },
            new() {
                IsDisabled = false,
                Type = 8,
                ID = 360,
                Name = "Lifted cowgirl",
                Description = "You lift your partner to have cowgirl style sex",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Rough
            },
            new() {
                IsDisabled = false,
                Type = 8,
                ID = 361,
                Name = "Standing cowgirl",
                Description = "While standing you have cowgirl style sex with your partner",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Generic
            },
            new() {
                IsDisabled = false,
                Type = 8,
                ID = 362,
                Name = "Reverse Cowgirl II",
                Description = "While laying you have cowgirl sex with your partner",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Passive
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Active
                },
                IsCommand = true,
                IsPerform = false,
                SexTags = SexTag.Rough | SexTag.Service | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 8,
                ID = 363,
                Name = "Squat cowgirl",
                Description = "While laying you have cowgirl sex with your partner",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female | CharacterGender.Futa,
                    Role = CharacterRole.Passive
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = true,
                IsPerform = false,
                SexTags = SexTag.Dominant | SexTag.Generic
            },
            new() {
                IsDisabled = false,
                Type = 8,
                ID = 364,
                Name = "Backhug fuck",
                Description = "While sitting, have cowgirl sex with your partner",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Service | SexTag.Universal | SexTag.Wresting
            },
            new() {
                IsDisabled = false,
                Type = 8,
                ID = 365,
                Name = "Rubbing cowgirl",
                Description = "While laying, have cowgirl sex with your partner",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Passive
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = true,
                IsPerform = false,
                SexTags = SexTag.Dominant | SexTag.Service | SexTag.Universal | SexTag.Wresting
            },
            new() {
                IsDisabled = false,
                Type = 8,
                ID = 366,
                Name = "Forced rider III",
                Description = "You make your partner ride you, while controling the motion",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Rough
            },
            new() {
                IsDisabled = false,
                Type = 8,
                ID = 367,
                Name = "Riding cowgirl",
                Description = "While laying, have cowgirl sex with your partner",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = true,
                IsPerform = false,
                SexTags = SexTag.Sensual | SexTag.Service | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 8,
                ID = 368,
                Name = "Standing cowgirl II",
                Description = "While standing you have cowgirl style sex with your partner",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female | CharacterGender.Futa,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Generic | SexTag.Service | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 8,
                ID = 369,
                Name = "Breastsmother cowgirl",
                Description = "While laying, have cowgirl sex with your partner",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female | CharacterGender.Futa,
                    Role = CharacterRole.Passive
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Active
                },
                IsCommand = true,
                IsPerform = false,
                SexTags = SexTag.Dominant | SexTag.Sensual
            },
            new() {
                IsDisabled = false,
                Type = 8,
                ID = 370,
                Name = "Lovers cowgirl",
                Description = "While laying, have cowgirl sex with your partner",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = true,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Sensual | SexTag.Service | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 8,
                ID = 371,
                Name = "Deep cowgirl",
                Description = "While laying, have cowgirl sex with your partner",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = true,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Service | SexTag.Universal | SexTag.Wresting
            },
            new() {
                IsDisabled = false,
                Type = 8,
                ID = 372,
                Name = "Kneeling lifted cowgirl",
                Description = "While laying, have cowgirl sex with your partner",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Passive
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Active
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Generic | SexTag.Service | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 8,
                ID = 373,
                Name = "Piledriver cowgirl",
                Description = "While laying, have cowgirl sex with your partner",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female | CharacterGender.Futa,
                    Role = CharacterRole.Passive
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = true,
                IsPerform = false,
                SexTags = SexTag.Dominant | SexTag.Wresting
            },
            new() {
                IsDisabled = true,
                Type = 8,
                ID = 378,
                Name = "Random cowgirl",
                Description = "Perform a random mounting style possition with your partner",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = true,
                IsPerform = true,
                SexTags = SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 8,
                ID = 381,
                Name = "Splits cowgirl II",
                Description = "Your partner rides you with their legs completely open",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female | CharacterGender.Futa,
                    Role = CharacterRole.Passive
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = true,
                IsPerform = false,
                SexTags = SexTag.Dominant | SexTag.Sensual
            },
            new() {
                IsDisabled = false,
                Type = 8,
                ID = 382,
                Name = "Lifted cowgirl II",
                Description = "Your partner rides you with their legs completely open",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Wresting
            },
            new() {
                IsDisabled = false,
                Type = 8,
                ID = 383,
                Name = "Queens riding",
                Description = "Your partner rides you with their legs completely open",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female | CharacterGender.Futa,
                    Role = CharacterRole.Passive
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Active
                },
                IsCommand = true,
                IsPerform = false,
                SexTags = SexTag.Dominant | SexTag.Sensual
            },
            new() {
                IsDisabled = false,
                Type = 8,
                ID = 384,
                Name = "Sensual reverse riding",
                Description = "Get on top of you partner and ride them",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = true,
                IsPerform = false,
                SexTags = SexTag.Dominant | SexTag.Sensual | SexTag.Service | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 8,
                ID = 386,
                Name = "Villain cowgirl",
                Description = "Get to the ground to perform oral",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Rough | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 8,
                ID = 387,
                Name = "Amazon cowgirl II",
                Description = "Pick your partner hips up and have sex",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female | CharacterGender.Futa,
                    Role = CharacterRole.Passive
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = true,
                IsPerform = false,
                SexTags = SexTag.Dominant | SexTag.Rough
            },
            new() {
                IsDisabled = false,
                Type = 8,
                ID = 389,
                Name = "Standing cowgirl III",
                Description = "Perform standing cowgirl sex",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = false,
                SexTags = SexTag.Dominant | SexTag.Rough | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 8,
                ID = 390,
                Name = "Tight cowgirl",
                Description = "Get to the ground to perform oral",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Generic | SexTag.Universal
            },
            new() {
                IsDisabled = false,
                Type = 8,
                ID = 391,
                Name = "Intimate hugfuck",
                Description = "Hug your partner and have sex",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Female | CharacterGender.Futa,
                    Role = CharacterRole.Passive
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Active
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Sensual | SexTag.Service
            },
            new() {
                IsDisabled = false,
                Type = 8,
                ID = 392,
                Name = "Arcing riding",
                Description = "Get your partner on top of you and make them ride you",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Service | SexTag.Wresting
            },
            new() {
                IsDisabled = false,
                Type = 8,
                ID = 393,
                Name = "Wrestler cowgirl",
                Description = "Grab your partner and make them ride you",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Wresting
            },
            new() {
                IsDisabled = false,
                Type = 8,
                ID = 395,
                Name = "Wrestler riding",
                Description = "Get to the ground to perform oral",
                Caster = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Active
                },
                Target = new() {
                    Cum = CharacterCumCondition.Always,
                    Gender = CharacterGender.Any,
                    Role = CharacterRole.Any
                },
                IsCommand = false,
                IsPerform = true,
                SexTags = SexTag.Dominant | SexTag.Wresting
              }
        ];

        return sexMoves;
    }
}

internal enum SexPositionType
{
    All,
    Foreplay,
    Other,
    Sex
}
