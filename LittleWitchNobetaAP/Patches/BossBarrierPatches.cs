using HarmonyLib;
using Il2Cpp;
using LittleWitchNobetaAP.Archipelago;
using LittleWitchNobetaAP.Utils;
using MelonLoader;

namespace LittleWitchNobetaAP.Patches;

public static class BossBarrierPatches
{
    private static string? _activeBossSoul;

    private static string? GetBarrierBossSoul(MagicWall wall)
    {
        if (!Singletons.SceneManager) return null;
        return ((StageId)Singletons.SceneManager.stageId, UnityUtils.GetObjectPath(wall.gameObject)) switch
        {
            (StageId.Shrine, "/SEM/AreaEvent/RoomBoss/Other/MagicWall") => "Specter Armor Soul",
            (StageId.Shrine, "/SEM/AreaEvent/RoomBoss/Other/MagicWall02") => "Specter Armor Soul",
            (StageId.Shrine, "/SEM/AreaEvent/Room10/Other/04.MagicWall") => "Enraged Armor Soul",
            (StageId.Shrine, "/SEM/AreaEvent/Room10/Other/05.MagicWall") => "Enraged Armor Soul",
            (StageId.Underground, "/SEM/AreaEvent/RoomBoss/Other/09MagicWall01") => "Tania Soul",
            (StageId.Underground, "/SEM/AreaEvent/RoomBoss/Other/10MagicWall02") => "Tania Soul",
            (StageId.DarkTunnel, "/SEM/AreaEvent/RoomBoss/Other/10-1MagicWall") => "Vanessa Soul",
            (StageId.DarkTunnel, "/SEM/AreaEvent/RoomBoss/Other/10-2MagicWall (1)") => "Vanessa Soul",
            _ => null
        };
    }

    internal static bool CheckIsBarrierSuppressed(MagicWall wall)
    {
        if (!ArchipelagoClient.IsAuthenticated
            || !(ArchipelagoClient.ServerData.Settings?.SkippableBossesEnabled ?? false)
            || !Singletons.SceneManager) return false;

        var bossSoul = GetBarrierBossSoul(wall);
        return bossSoul is not null && bossSoul != _activeBossSoul;
    }

    private static void EndFight()
    {
        _activeBossSoul = null;
        foreach (var wall in UnityUtils.FindComponentsByTypeForced<MagicWall>())
            if (CheckIsBarrierSuppressed(wall)) wall.ReleaseEvent();
    }

    [HarmonyPatch(typeof(MagicWall), nameof(MagicWall.OpenEvent))]
    private static class MagicWallOpenEvent
    {
        [HarmonyPrefix]
        private static bool Prefix(MagicWall __instance)
        {
            if (!CheckIsBarrierSuppressed(__instance)) return true;
            Melon<LwnApMod>.Logger.Msg($"Suppressed boss barrier outside fight: {UnityUtils.GetObjectPath(__instance.gameObject)}");
            return false;
        }
    }

    [HarmonyPatch(typeof(SceneManager), nameof(SceneManager.LoadScript))]
    private static class BossFightStarted
    {
        [HarmonyPrefix]
        private static void Prefix(LoadScript LS)
        {
            if (!ArchipelagoClient.IsAuthenticated
                || !(ArchipelagoClient.ServerData.Settings?.SkippableBossesEnabled ?? false)
                || !Singletons.SceneManager) return;

            var path = UnityUtils.GetObjectPath(LS.gameObject);
            var trigger = ArchipelagoData.BossTriggers.Triggers.FirstOrDefault(t =>
                (int)t.StageId == Singletons.SceneManager.stageId && t.Trigger == path);
            if (trigger is null || trigger.SoulName == _activeBossSoul) return;

            _activeBossSoul = trigger.SoulName;
            Melon<LwnApMod>.Logger.Msg($"Restoring boss barriers for fight: {_activeBossSoul}");
            foreach (var wall in UnityUtils.FindComponentsByTypeForced<MagicWall>())
            {
                if (GetBarrierBossSoul(wall) != _activeBossSoul) continue;
                wall.g_bReleaseEvent = false;
                wall.ResetEvent();
                wall.OpenEvent();
            }
        }
    }

    [HarmonyPatch(typeof(NPCManage), nameof(NPCManage.Hit))]
    private static class BossFightEnded
    {
        [HarmonyPostfix]
        private static void Postfix(NPCManage __instance)
        {
            if (_activeBossSoul is null || !__instance.GetIsDeath()) return;
            var soul = __instance.name switch
            {
                "Boss_Act01" => "Specter Armor Soul",
                "Boss_Act01_Plus" => "Enraged Armor Soul",
                "Boss_Level02" => "Tania Soul",
                "Boss_Level04" => "Vanessa Soul",
                _ => null
            };
            if (soul == _activeBossSoul) EndFight();
        }
    }

    [HarmonyPatch(typeof(PlayerController), nameof(PlayerController.OnPlayerDead))]
    [HarmonyPatch(typeof(SceneManager), nameof(SceneManager.ResetAllEnemy))]
    private static class BossFightReset
    {
        [HarmonyPrefix]
        private static void Prefix()
        {
            if (_activeBossSoul is not null) EndFight();
        }
    }

    [HarmonyPatch(typeof(Game), nameof(Game.EnterLoaderScene))]
    private static class SceneChange
    {
        [HarmonyPrefix]
        private static void Prefix() => _activeBossSoul = null;
    }

    [HarmonyPatch(typeof(SceneManager), nameof(SceneManager.OnSceneInitComplete))]
    private static class SceneInitComplete
    {
        [HarmonyPostfix]
        private static void Postfix()
        {
            EndFight();
        }
    }
}
