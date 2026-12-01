using HarmonyLib;
using Il2Cpp;
using LittleWitchNobetaAP.Archipelago;
using LittleWitchNobetaAP.Utils;

namespace LittleWitchNobetaAP.Patches;

public static class DeathLinkPatches
{
    [HarmonyPatch(typeof(WizardGirlManage), nameof(WizardGirlManage.Update))]
    private static class PlayerDeath
    {
        [HarmonyPostfix]
        private static void Postfix(WizardGirlManage __instance)
        {
            if (!ArchipelagoClient.IsAuthenticated || __instance.Pointer != Singletons.WizardGirl?.Pointer) return;
            if (__instance.playerController.GetIsDead())
                ArchipelagoClient.DeathLinkHandler?.SendDeathLink();
            else
                ArchipelagoClient.DeathLinkHandler?.RaisePlayerAlive();
        }
    }

    [HarmonyPatch(typeof(Game), nameof(Game.EnterLoaderScene))]
    [HarmonyPatch(typeof(SceneManager), nameof(SceneManager.ResetAllEnemy))]
    [HarmonyPatch(typeof(SceneManager), nameof(SceneManager.OnSceneInitComplete))]
    private static class DeathStateReset
    {
        [HarmonyPrefix]
        private static void Prefix() => ArchipelagoClient.DeathLinkHandler?.ResetDeathState();
    }
}
