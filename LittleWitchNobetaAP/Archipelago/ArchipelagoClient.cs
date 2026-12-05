using Archipelago.MultiClient.Net;
using Archipelago.MultiClient.Net.BounceFeatures.DeathLink;
using Archipelago.MultiClient.Net.Enums;
using Archipelago.MultiClient.Net.Helpers;
using Archipelago.MultiClient.Net.Models;
using Archipelago.MultiClient.Net.Packets;
using System.Collections.Concurrent;
using HarmonyLib;
using Il2Cpp;
using LittleWitchNobetaAP.Patches;
using LittleWitchNobetaAP.Utils;
using MelonLoader;
using UnityEngine;
using Random = System.Random;

namespace LittleWitchNobetaAP.Archipelago;

public class ArchipelagoClient : MonoBehaviour
{
    public const string APVersion = "0.6.7";
    private const string Game = "Little Witch Nobeta";

    public static readonly ArchipelagoSessionData ServerData = new();
    private static bool _isAttemptingConnection;
    private static int _connectionAttemptCount;

    public static bool IsAuthenticated { get; private set; }
    public static DeathLinkHandler? DeathLinkHandler { get; private set; }
    public static ArchipelagoSaveFile? ApSaveFile { get; set; }
    public static ArchipelagoSession? Session { get; private set; }

    private static ConcurrentQueue<Tuple<ItemInfo, int>> PendingItems { get; } = new();
    private static readonly ConcurrentQueue<(ArchipelagoSession Session, ItemInfo Item, int Index)> ReceivedItems = new();
    private static bool _isLoadingSave = true;
    private static bool _receivedSnapshotPending;
    public static bool CanWriteApSaveFile => IsAuthenticated && !_isLoadingSave && Session is not null
        && ServerData.Settings is not null && (!_receivedSnapshotPending || Session.Items.AllItemsReceived.Count == 0)
        && ReceivedItems.IsEmpty && PendingItems.IsEmpty;
    private static readonly Random Random = new();

    /// <summary>
    ///     call to connect to an Archipelago session. Connection info should already be set up on ServerData
    /// </summary>
    public void Connect()
    {
        if (IsAuthenticated || _isAttemptingConnection) return;
        _isAttemptingConnection = true;
        _isLoadingSave = true;
        _receivedSnapshotPending = true;
        LwnApMod.ShowApConnectionUI = false;
        var attempt = ++_connectionAttemptCount;
        try
        {
            if (ApSaveFile?.SaveSlot != LwnApMod.SelectedSaveSlot) ApSaveFile = new ArchipelagoSaveFile();
            ApSaveFile.SaveServerData(ServerData);
            var session = ArchipelagoSessionFactory.CreateSession(ServerData.Hostname, Convert.ToInt32(ServerData.Port));
            Session = session;
            SetupSession();
            ThreadPool.QueueUserWorkItem(_ =>
            {
                LoginResult result;
                try
                {
                    result = session.TryConnectAndLogin(Game, ServerData.SlotName, ItemsHandlingFlags.AllItems,
                        new Version(APVersion), password: ServerData.Password, requestSlotData: true);
                }
                catch (Exception e)
                {
                    result = new LoginFailure(e.Message);
                }
                LwnApMod.QueueOnMainThread(() =>
                {
                    if (attempt != _connectionAttemptCount || !ReferenceEquals(Session, session)) return;
                    try { HandleConnectResult(result); }
                    catch (Exception e)
                    {
                        Melon<LwnApMod>.Logger.Error(e);
                        HandleFailedConnection();
                    }
                });
            });
        }
        catch (Exception e)
        {
            Melon<LwnApMod>.Logger.Error(e);
            HandleFailedConnection();
        }
    }

    private void SetupSession()
    {
        var session = Session;
        if (session is null) return;
        session.MessageLog.OnMessageReceived += message =>
        {
            LwnApMod.QueueOnMainThread(() =>
            {
                if (ReferenceEquals(Session, session)) ArchipelagoConsole.LogMessage(message.ToString());
            });
        };
        session.Items.ItemReceived += OnItemReceived;
        session.Socket.ErrorReceived += (error, message) =>
        {
            LwnApMod.QueueOnMainThread(() =>
            {
                if (ReferenceEquals(Session, session)) OnSessionErrorReceived(error, message);
            });
        };
        session.Socket.SocketClosed += reason =>
        {
            LwnApMod.QueueOnMainThread(() =>
            {
                if (ReferenceEquals(Session, session) && !_isAttemptingConnection) OnSessionSocketClosed(reason);
            });
        };
    }

    private static void HandleFailedConnection()
    {
        Disconnect();
        MovementPatches.BlockInput = true;
        LwnApMod.ShowApConnectionUI = true;
    }

    /// <summary>
    ///     handle the connection result and do things
    /// </summary>
    /// <param name="result"></param>
    private void HandleConnectResult(LoginResult result)
    {
        GameSave gameSave;
        string outText;

        if (result.Successful && Session is not null)
        {
            var success = (LoginSuccessful)result;
            var stage = GameStage.Act02_01;
            var savePoint = -1;
            Dictionary<string, object> slotData = success.SlotData;
            
            // do version check first
            if (slotData.TryGetValue("world_version", out var version))
            {
                var worldVersion = version.ToString();
                if (worldVersion != MyPluginInfo.PluginVersion)
                {
                    outText = $"Apworld version({worldVersion} " +
                              $"is different to mod version {MyPluginInfo.PluginVersion}, disconnecting...)";
                    Melon<LwnApMod>.Logger.Error(outText);
                    ArchipelagoConsole.LogMessage(outText);
                            
                    HandleFailedConnection();
                    return;
                }
            }
            else
            {
                outText = $"Apworld version is missing in slot data, disconnecting because apworld is too old...)";
                Melon<LwnApMod>.Logger.Error(outText);
                ArchipelagoConsole.LogMessage(outText);
                            
                HandleFailedConnection();
                return;
            }

            ServerData.SetupSession(success.SlotData, Session.RoomState.Seed);
            IsAuthenticated = true;

            DeathLinkHandler = new DeathLinkHandler(Session.CreateDeathLinkService(), ServerData.SlotName);
            Session.Locations.CompleteLocationChecksAsync(ServerData.CheckedLocations.ToArray());
                
            MovementPatches.BlockInput = false;
            
            foreach (var optionName in slotData.Keys)
            {
                Melon<LwnApMod>.Logger.Msg($"Setting option {optionName} to {slotData[optionName]}");

                switch (optionName)
                {
                    case "death_link" when Convert.ToBoolean(slotData[optionName]):
                        DeathLinkHandler.ToggleDeathLink();
                        break;
                    case "trial_keys" when Convert.ToBoolean(slotData[optionName]):
                        TrialKeysPatches.TrialKeysEnabled = true;
                        break;
                    case "starting_area":
                        stage = Convert.ToInt32(slotData[optionName]) switch
                        {
                            0 => GameStage.Act02_01,
                            1 => GameStage.Act03_01,
                            2 => GameStage.Act04_01,
                            3 => GameStage.Act05_02,
                            _ => stage
                        };
                        savePoint = SceneUtils.SceneStartSavePoint(SceneUtils.SceneNumberFromName(stage.ToString()));

                        break;
                }
            }
            
            var connectionAttempt = _connectionAttemptCount;
            MelonCoroutines.Start(LwnApMod.RunOnMainThread(() =>
            {
                if (connectionAttempt != _connectionAttemptCount || !IsAuthenticated) return;
                if (LwnApMod.IsNewGame)
                {
                    // Generate the save and apply flag modifications
                    gameSave = new GameSave(LwnApMod.SelectedSaveSlot, LwnApMod.GameDifficulty)
                    {
                        basic =
                        {
                            showTeleportMenu = true,
                            // Set save point to avoid "Return to Statue" early
                            stage = stage,
                            savePoint = savePoint
                        },
                        stats =
                        {
                            // Give souls scaling on start level
                            //currentMoney = SceneUtils.SceneStartSouls(runtimeVariables.StartScene) * settings.StartSoulsModifier
                        }
                    };
                    Il2Cpp.Game.WriteGameSave(gameSave);
                }
                else
                {
                    Il2Cpp.Game.ReadGameSave(LwnApMod.SelectedSaveSlot, out gameSave);
                }

                // Before connecting, reset magic levels to 0 and get them from AP
                Melon<LwnApMod>.Logger.Msg("Resyncing magic levels");
                gameSave.stats.secretMagicLevel = 0;
                gameSave.stats.iceMagicLevel = 0;
                gameSave.stats.fireMagicLevel = 0;
                gameSave.stats.thunderMagicLevel = 0;
                gameSave.stats.windMagicLevel = 0;
                gameSave.stats.manaAbsorbLevel = 0;
                gameSave.props.inventorySlots = Math.Clamp(gameSave.props.inventorySlots, 4, 8);
                gameSave.props.currentInventoryIndex = Math.Clamp(gameSave.props.currentInventoryIndex,
                    0, gameSave.props.inventorySlots - 1);
                
                // Load save
                var switchData = new SceneSwitchData(gameSave.basic.stage, gameSave.basic.savePoint, false);
                Il2Cpp.Game.SwitchGameSave(gameSave);
                ApSaveFile?.Save();
                Il2Cpp.Game.SwitchScene(switchData);
            }));
            
            outText = $"Successfully connected to {ServerData.Hostname} as {ServerData.SlotName}!";
            ArchipelagoConsole.LogMessage(outText);
        }
        else
        {
            var failure = (LoginFailure)result;
            outText = $"Failed to connect to {ServerData.Hostname} as {ServerData.SlotName}.";
            outText = failure.Errors.Aggregate(outText, (current, error) => current + $"\n    {error}");

            Melon<LwnApMod>.Logger.Error(outText);

            HandleFailedConnection();
        }

        ArchipelagoConsole.LogMessage(outText);
        _isAttemptingConnection = false;
    }

    /// <summary>
    ///     something went wrong, or we need to properly disconnect from the server. cleanup and re-null our session
    /// </summary>
    public static void Disconnect()
    {
        _isAttemptingConnection = false;
        Melon<LwnApMod>.Logger.Msg("disconnecting from server...");
#if NET35
        session?.Socket.Disconnect();
#else
        Session?.Socket.DisconnectAsync();
#endif
        Session = null;
        IsAuthenticated = false;
        _isLoadingSave = true;
        ReceivedItems.Clear();
        PendingItems.Clear();
    }

    public new void SendMessage(string message)
    {
        Session?.Socket.SendPacketAsync(new SayPacket { Text = message });
    }

    /// <summary>
    ///     we received an item so reward it here
    /// </summary>
    /// <param name="helper">item helper which we can grab our item from</param>
    private static void OnItemReceived(ReceivedItemsHelper helper)
    {
        var receivedItem = helper.DequeueItem();
        var session = Session;
        if (session is not null && ReferenceEquals(session.Items, helper))
            ReceivedItems.Enqueue((session, receivedItem, helper.Index));
    }

    private static void HandleReceivedItem(ItemInfo receivedItem, int receivedItemIndex)
    {
        var itemName = ArchipelagoData.Items.Keys.ToArray()[receivedItem.ItemId - 1];
        var itemGroup = ArchipelagoData.Items[itemName];

        if (receivedItemIndex <= ServerData.Index)
        {
            switch (itemGroup)
            {
                case "Attack Magics":
                case "Double Jump":
                case "Counter":
                case "Magic Barrier":
                case "Metal Gate":
                case "Boss Souls":
                case "Lore":
                case "Trial Key":
                case "Bag Upgrade":
                    GiveItem(receivedItem);
                    break;
            }

            return;
        }

        ServerData.Index = receivedItemIndex;

        // reward the item here
        // if items can be received while in an invalid state for actually handling them, they can be placed in a local
        // queue to be handled later
        GiveItem(receivedItem);
    }

    public static void DequeueItems()
    {
        var session = Session;
        if (_isLoadingSave || !IsAuthenticated || session is null
            || Singletons.WizardGirl?.playerController.CharacterControllable != true) return;

        while (ReceivedItems.TryDequeue(out var received))
        {
            if (!ReferenceEquals(session, Session)) return;
            if (!ReferenceEquals(received.Session, session)) continue;
            if (_receivedSnapshotPending)
            {
                ServerData.Index = Math.Min(ServerData.Index, session.Items.AllItemsReceived.Count);
                _receivedSnapshotPending = false;
                // resync bags with AP state
                IncrementWitchAbility("Progressive Bag Upgrade");
            }
            HandleReceivedItem(received.Item, received.Index);
        }

        while (PendingItems.TryDequeue(out var itemInfoTuple))
        {
            GiveItem(itemInfoTuple.Item1);
        }
    }

    [HarmonyPatch(typeof(Game), nameof(Il2Cpp.Game.EnterLoaderScene))]
    [HarmonyPatch(typeof(Game), nameof(Il2Cpp.Game.SwitchScene))]
    private static class ItemSceneLoading
    {
        [HarmonyPrefix]
        private static void Prefix() => _isLoadingSave = true;
    }

    [HarmonyPatch(typeof(SceneManager), nameof(SceneManager.OnSceneInitComplete))]
    private static class ItemSceneReady
    {
        [HarmonyPostfix]
        private static void Postfix() => _isLoadingSave = false;
    }

    private static void GiveItem(ItemInfo item)
    {
        Melon<LwnApMod>.Logger.Msg($"Got item with Id {item.ItemId}");
        var itemName = ArchipelagoData.Items.Keys.ToArray()[item.ItemId - 1];
        var itemGroup = ArchipelagoData.Items[itemName];

        if (Singletons.SceneManager 
            && Singletons.SceneManager.stageId >= 2
            && Singletons.WizardGirl?.playerController.CharacterControllable == true)
        {
            switch (itemGroup)
            {
                case "Attack Magics":
                case "Double Jump":
                case "Counter":
                case "Bag Upgrade":
                    IncrementWitchAbility(itemName);
                    break;
                case "Boss Tokens": // do nothing, already handled elsewhere
                    break;
                case "Boss Souls":
                    GiveBossSoul(itemName);
                    break;
                case "Trial Key":
                    TrialKeysPatches.CollectedTrialKeys.Add(itemName);
                    break;
                case "Filler":
                    GiveFiller(itemName);
                    break;
                case "Trap":
                    GiveTrap(itemName);
                    break;
                case "Lore":
                    GiveLore(itemName);
                    break;
                case "Magic Barrier":
                case "Metal Gate":
                    BarrierPatches.OpenBarrierByItemName(itemName);
                    break;
                default:
                    Melon<LwnApMod>.Logger.Error($"Item with Id {item.ItemId} is in unknown item group {itemGroup}");
                    break;
            }

            var senderName = $"Unknown player {item.Player}";
            try
            {
                senderName = Session?.Players.GetPlayerName(item.Player);
            }
            catch (Exception)
            {
                // ignored
            }

            var senderLocationName = $"Unknown location {item.LocationId}";
            try
            {
                senderLocationName = item.LocationDisplayName;
            }
            catch (Exception)
            {
                // ignored
            }

            MelonCoroutines.Start(LwnApMod.RunOnMainThread(() =>
            {
                try
                {
                    var message = $"Got {itemName} from {senderName}'s world ({senderLocationName}).";
                    ArchipelagoConsole.LogMessage(message);
                    Il2Cpp.Game.AppearEventPrompt(message);
                }
                catch (Exception)
                {
                    //ignored
                }
            }));
        }
        else
        {
            // queue item here
            Melon<LwnApMod>.Logger.Msg($"Queueing item with Id {item.ItemId}");
            PendingItems.Enqueue(new Tuple<ItemInfo, int>(item, ServerData.Index));
        }
    }

    private static void GiveLore(string itemName)
    {
        var loreItem =
            (from item in ArchipelagoData.Items
                where item.Key == itemName
                select item.Key).FirstOrDefault();
        if (loreItem is not null)
        {
            if (Singletons.GameSave is not null)
            {
                var targetPropertyId = int.Parse(new string(loreItem.TakeWhile(char.IsDigit).ToArray())) - 1;
                Singletons.GameSave.props.UnlockProp(targetPropertyId);
            }
            else
            {
                Melon<LwnApMod>.Logger.Error($"Game save is null");
            }
        }
        else
        {
            Melon<LwnApMod>.Logger.Error($"Did not find lore item: {itemName}");
        }
    }

    private static void GiveSouls(SoulSystem.SoulType soulType)
    {
        var soulAmount = ServerData.Settings?.SoulGainBaseValue ?? 250 
            * Random.Next(1, ServerData.Settings?.SoulGainFactor ?? 2 + 1);
        if (Singletons.WizardGirl != null)
            MelonCoroutines.Start(LwnApMod.RunOnMainThread(() =>
                Il2Cpp.Game.CreateSoul(soulType,
                    Singletons.WizardGirl.transform.position, soulAmount)));
    }

    private static void GiveFiller(string itemName)
    {
        switch (itemName)
        {
            case "Meager Life Crystal":
                GiveGameItem(ItemSystem.ItemType.HPCureTemp);
                break;
            case "Faint Life Crystal":
                GiveGameItem(ItemSystem.ItemType.HPCure);
                break;
            case "Fair Life Crystal":
                GiveGameItem(ItemSystem.ItemType.HPCureMiddle);
                break;
            case "Fine Life Crystal":
                GiveGameItem(ItemSystem.ItemType.HPCureBig);
                break;
            case "Meager Magic Crystal":
                GiveGameItem(ItemSystem.ItemType.MPCureTemp);
                break;
            case "Faint Magic Crystal":
                GiveGameItem(ItemSystem.ItemType.MPCure);
                break;
            case "Fair Magic Crystal":
                GiveGameItem(ItemSystem.ItemType.MPCureMiddle);
                break;
            case "Fine Magic Crystal":
                GiveGameItem(ItemSystem.ItemType.MPCureBig);
                break;
            case "Faint Defense Crystal":
                GiveGameItem(ItemSystem.ItemType.Defense);
                break;
            case "Fair Defense Crystal":
                GiveGameItem(ItemSystem.ItemType.DefenseM);
                break;
            case "Fine Defense Crystal":
                GiveGameItem(ItemSystem.ItemType.DefenseB);
                break;
            case "Faint Arcane Crystal":
                GiveGameItem(ItemSystem.ItemType.Mysterious);
                break;
            case "Fair Arcane Crystal":
                GiveGameItem(ItemSystem.ItemType.MysteriousM);
                break;
            case "Fine Arcane Crystal":
                GiveGameItem(ItemSystem.ItemType.MysteriousB);
                break;
            case "Faint Holy Crystal":
                GiveGameItem(ItemSystem.ItemType.Holy);
                break;
            case "Fair Holy Crystal":
                GiveGameItem(ItemSystem.ItemType.HolyM);
                break;
            case "Fine Holy Crystal":
                GiveGameItem(ItemSystem.ItemType.HolyB);
                break;
            case "Souls":
                GiveSouls(SoulSystem.SoulType.Money);
                break;
            case "HP Souls":
                GiveSouls(SoulSystem.SoulType.HP);
                break;
            case "MP Souls":
                GiveSouls(SoulSystem.SoulType.MP);
                break;
        }
    }

    private static void GiveTrap(string itemName)
    {
        switch (itemName)
        {
            case "Bonk Trap":
                FillerItemPatches.QueueTrap(TrapType.BonkTrap);
                break;
            case "Mana Drain Trap":
                FillerItemPatches.QueueTrap(TrapType.ManaDrainTrap);
                break;
        }
    }

    private static void GiveBossSoul(string itemName)
    {
        BossTriggerPatches.enableBossTriggerOnItem(itemName);
    }

    private static void IncrementWitchAbility(string itemName)
    {
        var save = Singletons.GameSave;
        var session = Session;
        if (save == null || session == null) return;
        var maxLevel = Math.Clamp(ServerData.Settings?.MaxMagicLevel ?? 5, 1, 5);
        var count = session.Items.AllItemsReceived.Count(item => item.ItemName == itemName);
        var magicLevel = ServerData.Settings?.CondensedMagic is true ? maxLevel : Math.Min(count, maxLevel);
        switch (itemName)
        {
            case "Arcane":
                save.stats.secretMagicLevel = magicLevel;
                break;
            case "Ice":
                save.stats.iceMagicLevel = magicLevel;
                break;
            case "Fire":
                save.stats.fireMagicLevel = magicLevel;
                break;
            case "Thunder":
                save.stats.thunderMagicLevel = magicLevel;
                break;
            case "Wind":
                save.stats.windMagicLevel = magicLevel;
                break;
            case "Mana Absorption":
                save.stats.manaAbsorbLevel = magicLevel;
                break;
            case "Progressive Bag Upgrade":
                var items = Singletons.WizardGirl?.g_PlayerItem;
                if (items == null) return;
                var bagSize = Math.Clamp(4 + Math.Min(count, 4), 4,
                    Math.Min(items.GetItemSizeMax(), items.g_HoldItem.Length));
                var itemBar = Singletons.StageUi.itemBar;
                var selectedIndex = Math.Clamp(itemBar.GetItemSelectPos(), 0, bagSize - 1);
                items.g_iItemSize = bagSize;
                save.props.inventorySlots = bagSize;
                save.props.currentInventoryIndex = selectedIndex;
                itemBar.UpdateItemSize(bagSize);
                itemBar.UpdateItemSprite(items.g_HoldItem);
                itemBar.UpdateItemSelectMove(selectedIndex);
                break;
        }
    }

    private static void GiveGameItem(ItemSystem.ItemType itemType)
    {
        FillerItemPatches.QueueDropItem(itemType);
    }

    /// <summary>
    ///     something went wrong with our socket connection
    /// </summary>
    /// <param name="e">thrown exception from our socket</param>
    /// <param name="message">message received from the server</param>
    private static void OnSessionErrorReceived(Exception e, string message)
    {
        Melon<LwnApMod>.Logger.Error(e);
        ArchipelagoConsole.LogMessage(message);
    }

    /// <summary>
    ///     something went wrong closing our connection. disconnect and clean up
    /// </summary>
    /// <param name="reason"></param>
    private void OnSessionSocketClosed(string reason)
    {
        Melon<LwnApMod>.Logger.Error($"Connection to Archipelago lost: {reason}");
        Disconnect();
    }
}