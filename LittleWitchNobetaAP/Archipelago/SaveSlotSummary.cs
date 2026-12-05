using Il2Cpp;

namespace LittleWitchNobetaAP.Archipelago;

public sealed class SaveSlotSummary
{
    public static readonly string[] Bosses = { "Specter Armor", "Enraged Armor", "Tania", "Monica", "Vanessa", "Vanessa V2" };
    public static readonly string[] TrialAreas = { "Underground", "Lava Ruins", "Dark Tunnel" };
    public bool HasProgress;
    public string PlayerName = "";
    public string Goal = "";
    public int CollectedLocationCount;
    public int TotalLocationCount;
    public int[] MagicLevels = new int[6];
    public int BagSize;
    public bool ShowSouls;
    public bool ShowTokens;
    public bool ShowKeys;
    public bool[] Souls = new bool[6];
    public bool[] Tokens = new bool[6];
    public bool[] Keys = new bool[3];

    [Newtonsoft.Json.JsonIgnore]
    public bool IsValid => MagicLevels is { Length: 6 } && Souls is { Length: 6 }
        && Tokens is { Length: 6 } && Keys is { Length: 3 } && CollectedLocationCount >= 0 && TotalLocationCount >= CollectedLocationCount;

    public static SaveSlotSummary Capture(GameSave save)
    {
        var session = ArchipelagoClient.Session!;
        var settings = ArchipelagoClient.ServerData.Settings!;
        var items = session.Items.AllItemsReceived.Select(i => i.ItemName).ToHashSet();
        var locations = session.Locations.AllLocations.ToHashSet();
        var stats = save.stats;
        var result = new SaveSlotSummary
        {
            HasProgress = true,
            PlayerName = ArchipelagoClient.ServerData.SlotName,
            CollectedLocationCount = session.Locations.AllLocationsChecked.Count(locations.Contains),
            TotalLocationCount = locations.Count,
            MagicLevels = new[] { stats.secretMagicLevel, stats.iceMagicLevel, stats.fireMagicLevel,
                stats.thunderMagicLevel, stats.windMagicLevel, stats.manaAbsorbLevel },
            BagSize = Math.Clamp(save.props.inventorySlots, 4, 8),
            ShowSouls = settings.RandomizeBossSoulsEnabled,
            ShowTokens = settings.RandomizedBossTokensEnabled || settings.Goal == ArchipelagoSettings.GoalType.BossHunt
                || settings.AbyssTrialRequirement == ArchipelagoSettings.AbyssTrialRequirementType.BossHunt,
            ShowKeys = settings.TrialKeysEnabled,
            Souls = Bosses.Select(b => items.Contains(b + " Soul")).ToArray(),
            Tokens = Bosses.Select(b => items.Contains(b + " Token")).ToArray(),
            Keys = TrialAreas.Select(a => items.Contains(a + " Trial Key")).ToArray()
        };
        result.Goal = settings.Goal switch
        {
            ArchipelagoSettings.GoalType.BossHunt => $"Boss Hunt {result.Tokens.Count(t => t)}/6",
            ArchipelagoSettings.GoalType.MagicMaster => $"Magic Master {result.MagicLevels.Take(4).Count(m => m >= (settings.CondensedMagic ? 1 : settings.MaxMagicLevel))}/4 spells",
            ArchipelagoSettings.GoalType.LoreKeeper => $"Lore Keeper {save.props.GetPropCollectionAmount()}/{(settings.RandomizeLoreEnabled == ArchipelagoSettings.RandomizeLore.Vanilla ? 102 : 103)}",
            _ => "Vanilla"
        };
        return result;
    }
}
