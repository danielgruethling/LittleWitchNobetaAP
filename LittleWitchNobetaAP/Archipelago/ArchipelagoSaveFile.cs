using LittleWitchNobetaAP.Utils;
using MelonLoader;
using Tomlet;
using Newtonsoft.Json;

namespace LittleWitchNobetaAP.Archipelago;

public class ArchipelagoSaveFile
{
    private static readonly MelonPreferences_Category ArchipelagoSlotInfoCategory =
        MelonPreferences.CreateCategory("LwnApSaveFileCategory", "LwnApSaveFileCategory", false, false);
    private readonly MelonPreferences_Entry<int> _receivedItemCount;
    private readonly MelonPreferences_Entry<string> _seed;
    private readonly MelonPreferences_Entry<string> _checkedLoreItemLocations;
    private readonly MelonPreferences_Entry<string> _hostname;
    private readonly MelonPreferences_Entry<string> _port;
    private readonly MelonPreferences_Entry<string> _slotName;
    private readonly MelonPreferences_Entry<string> _password;
    private readonly MelonPreferences_Entry<string> _summary;

    public int SaveSlot { get; }
    public static string FilePath(int slot) => $"UserData/Slot{slot}.cfg";

    public ArchipelagoSaveFile(string? seed = null)
    {
        SaveSlot = LwnApMod.SelectedSaveSlot;
        _receivedItemCount = ArchipelagoSlotInfoCategory.HasEntry("ReceivedItemCount")
            ? ArchipelagoSlotInfoCategory.GetEntry<int>("ReceivedItemCount")
            : ArchipelagoSlotInfoCategory.CreateEntry("ReceivedItemCount", 0);

        _seed = ArchipelagoSlotInfoCategory.HasEntry("Seed")
            ? ArchipelagoSlotInfoCategory.GetEntry<string>("Seed")
            : ArchipelagoSlotInfoCategory.CreateEntry("Seed", "-1");

        _checkedLoreItemLocations = ArchipelagoSlotInfoCategory.HasEntry("CheckedLoreItemLocations")
            ? ArchipelagoSlotInfoCategory.GetEntry<string>("CheckedLoreItemLocations")
            : ArchipelagoSlotInfoCategory.CreateEntry("CheckedLoreItemLocations", "");

        _hostname = ArchipelagoSlotInfoCategory.HasEntry("Hostname")
            ? ArchipelagoSlotInfoCategory.GetEntry<string>("Hostname")
            : ArchipelagoSlotInfoCategory.CreateEntry("Hostname", "");

        _port = ArchipelagoSlotInfoCategory.HasEntry("Port")
            ? ArchipelagoSlotInfoCategory.GetEntry<string>("Port")
            : ArchipelagoSlotInfoCategory.CreateEntry("Port", "38281");

        _slotName = ArchipelagoSlotInfoCategory.HasEntry("SlotName")
            ? ArchipelagoSlotInfoCategory.GetEntry<string>("SlotName")
            : ArchipelagoSlotInfoCategory.CreateEntry("SlotName", "Player1");

        _password = ArchipelagoSlotInfoCategory.HasEntry("Password")
            ? ArchipelagoSlotInfoCategory.GetEntry<string>("Password")
            : ArchipelagoSlotInfoCategory.CreateEntry("Password", "");

        _summary = ArchipelagoSlotInfoCategory.HasEntry("Summary")
            ? ArchipelagoSlotInfoCategory.GetEntry<string>("Summary")
            : ArchipelagoSlotInfoCategory.CreateEntry("Summary", "");
        
        foreach (var entry in ArchipelagoSlotInfoCategory.Entries) entry.ResetToDefault();
        ArchipelagoSlotInfoCategory.SetFilePath(FilePath(SaveSlot), false);
        if (File.Exists(FilePath(SaveSlot))) ArchipelagoSlotInfoCategory.LoadFromFile();
        if (seed is null) return;
        if (LwnApMod.IsNewGame)
        {
            _summary.Value = "";
            _receivedItemCount.Value = 0;
            _checkedLoreItemLocations.Value = "";
        }
        if (_seed.Value == "-1" || LwnApMod.IsNewGame) _seed.Value = seed;
        ArchipelagoClient.ServerData.Index = _receivedItemCount.Value;
        ArchipelagoClient.ServerData.CheckedLoreItemLocations = _checkedLoreItemLocations.Value
            .Split(',', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToList();
    }

    public bool TryLoadServerData()
    {
        var data = ArchipelagoClient.ServerData;
        data.Hostname = string.IsNullOrWhiteSpace(_hostname.Value) ? "archipelago.gg" : _hostname.Value;
        data.Port = _port.Value;
        data.SlotName = _slotName.Value;
        data.Password = _password.Value;
        return !string.IsNullOrWhiteSpace(_hostname.Value) && !string.IsNullOrWhiteSpace(_slotName.Value);
    }

    public void SaveServerData(ArchipelagoSessionData serverData)
    {
        _hostname.Value = serverData.Hostname;
        _port.Value = serverData.Port;
        _slotName.Value = serverData.SlotName;
        _password.Value = serverData.Password;
        ArchipelagoSlotInfoCategory.SaveToFile();
    }

    public static bool IsArchipelagoSave(int slot)
    {
        if (!File.Exists(FilePath(slot))) return false;
        try
        {
            var table = TomlParser.ParseFile(FilePath(slot)).GetSubTable("LwnApSaveFileCategory");
            return table.ContainsKey("Seed") && table.GetString("Seed") is not ("" or "-1");
        }
        catch (Exception)
        {
            return false;
        }
    }

    public void UpdateItemCount(int itemCount) => _receivedItemCount.Value = itemCount;

    public void AddCheckedLoreItemLocation(int loreItemLocation)
    {
        var currentList = _checkedLoreItemLocations.Value.Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(int.Parse).ToList();
        currentList.Add(loreItemLocation);
        _checkedLoreItemLocations.Value = string.Join(',', currentList);
    }

    public void Save()
    {
        if (Singletons.GameSave is not { } save) return;
        if (ArchipelagoClient.CanWriteApSaveFile && save.basic.dataIndex == SaveSlot && SaveSlot == LwnApMod.SelectedSaveSlot)
            _summary.Value = JsonConvert.SerializeObject(SaveSlotSummary.Capture(save));
        ArchipelagoSlotInfoCategory.SaveToFile();
    }
}