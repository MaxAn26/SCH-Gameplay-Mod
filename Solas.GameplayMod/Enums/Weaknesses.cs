namespace Solas.GameplayMod.Enums;

[Flags]
internal enum Weaknesses
{
    None = 0,
    NoWeaknesses = 1 << 0,
    Homosexual = 1 << 1,
    Threesome = 1 << 2,
    Bondage = 1 << 3,

    OralTaker = 1 << 4,
    OralSuck = 1 << 5,
    OralLick = 1 << 6,

    HandJobs = 1 << 7,
    BreastPlay = 1 << 8,
    FootPlay = 1 << 9,

    SexPenetrate = 1 << 10,
    SexPenetrated = 1 << 11,

    SexMissionaryPenetrate = 1 << 12,
    SexMissionaryPenetrated = 1 << 13,

    SexDoggyPenetrate = 1 << 14,
    SexDoggyPenetrated = 1 << 15,

    SexMountingPenetrate = 1 << 16,
    SexMountingPenetrated = 1 << 17,

    MissionaryPenetrate = SexPenetrate | SexMissionaryPenetrate,
    MissionaryPenetrated = SexPenetrated | SexMissionaryPenetrated,   

    DoggyPenetrate = SexPenetrate | SexDoggyPenetrate,
    DoggyPenetrated = SexPenetrated | SexDoggyPenetrated,
    
    MountingPenetrate = SexPenetrate | SexMountingPenetrate,
    MountingPenetrated = SexPenetrated | SexMountingPenetrated,    

    Orals = OralTaker | OralSuck | OralLick,
    MissionaryStyle = MissionaryPenetrate | MissionaryPenetrated,
    DoggyStyle = DoggyPenetrate | DoggyPenetrated,
    MountingStyle = MountingPenetrate | MountingPenetrated,
    SexStyle = MissionaryStyle | DoggyStyle | MountingStyle,
}
