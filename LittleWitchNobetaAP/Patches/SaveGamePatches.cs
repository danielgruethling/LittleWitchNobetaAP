using HarmonyLib;
using Il2Cpp;
using LittleWitchNobetaAP.Archipelago;
using MelonLoader;

namespace LittleWitchNobetaAP.Patches;

public static class SaveGamePatches
{
    [HarmonyPatch(typeof(UIGameSavePage), nameof(UIGameSavePage.UpdateContent))]
    private static class SaveSlotMarker
    {
        [HarmonyPostfix]
        // ReSharper disable once InconsistentNaming UnusedMember.Local
        private static void Postfix(UIGameSavePage __instance)
        {
            SaveSlotDetails.RefreshSprites();
            for (var i = 0; i < __instance.saveDataHandlers.Length; i++)
            {
                SaveSlotDetails.Update(__instance.saveDataHandlers[i]!, __instance.pageIndex * 3 + i + 1,
                    Game.PreviewGameSave[__instance.pageIndex * 3 + i]!.hasFile);
            }
        }
    }

    [HarmonyPatch(typeof(UIGameSave), nameof(UIGameSave.CreateNewGameSave))]
    private static class UIGameSaveCreateNewGameSave
    {
        [HarmonyPrefix]
        // ReSharper disable once InconsistentNaming UnusedMember.Local
        private static bool UIGameSaveCreateNewGameSavePrefix(UIGameSave __instance, GameDifficulty difficulty)
        {
            Melon<LwnApMod>.Logger.Msg("Interrupting create new game save");
            LwnApMod.BeginSlotConnection((__instance.pageIndex * 3) + __instance.lastSelectedSaveNumber + 1, true);
            LwnApMod.GameDifficulty = difficulty;

            return false;
        }
    }

    [HarmonyPatch(typeof(UIGameSave), nameof(UIGameSave.LoadGameSave))]
    private static class UIGameSaveLoadGameSave
    {
        [HarmonyPrefix]
        // ReSharper disable once InconsistentNaming UnusedMember.Local UnusedParameter.Local
        private static bool UIGameSaveLoadGameSavePrefix(UIGameSave __instance, int previewDataIndex)
        {
            Melon<LwnApMod>.Logger.Msg("Interrupting load game save");
            LwnApMod.BeginSlotConnection(previewDataIndex + 1, false);

            return false;
        }
    }

    [HarmonyPatch(typeof(Game), nameof(Game.DeleteGameSave))]
    private static class GameDeleteGameSave
    {
        [HarmonyPostfix]
        // ReSharper disable once UnusedMember.Local
        private static void GameDeleteGameSavePostfix(int index)
        {
            Melon<LwnApMod>.Logger.Msg($"Triggered archipelago delete data save on delete game save, index: {index}");
            if (ArchipelagoClient.ApSaveFile?.SaveSlot == index + 1) ArchipelagoClient.ApSaveFile = null;
            var saveFilePath = ArchipelagoSaveFile.FilePath(index + 1);
            if (File.Exists(saveFilePath)) File.Delete(saveFilePath);
        }
    }
    
    [HarmonyPatch(typeof(Game), nameof(Game.SwitchTitleScene))]
    private static class GameSwitchTitleScene
    {
        [HarmonyPrefix]
        // ReSharper disable once UnusedMember.Local
        private static void Prefix(bool writeGameSave)
        {
            if (writeGameSave) ArchipelagoClient.ApSaveFile?.Save();
        }
    }

    [HarmonyPatch(typeof(Game), nameof(Game.WriteGameSave), new Type[] { })]
    private static class GameWriteGameSave
    {
        [HarmonyPostfix]
        // ReSharper disable once UnusedMember.Local
        private static void GameWriteGameSavePostfix()
        {
            Melon<LwnApMod>.Logger.Msg("Triggered archipelago data save on game save");
            ArchipelagoClient.ApSaveFile?.Save();
        }
    }
}
