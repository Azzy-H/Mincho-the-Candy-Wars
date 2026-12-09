using HarmonyLib;
using RimWorld;
using Verse;

namespace MinchoCandyWars.Anomaly;

/// <summary>所有角色都应把无尽桶留作共享食物。</summary>
[HarmonyPatch(typeof(JobGiver_PackFood), nameof(JobGiver_PackFood.IsGoodPackableFoodFor))]
public static class Patch_EndlessBucket_PreventPackFood
{
    public static bool Prefix(Thing food, ref bool __result)
    {
        if (food is not EndlessBucket) return true;
        __result = false;
        return false;
    }
}

/// <summary>
/// 饥饿 AI 也会从殖民地动物的物品栏取餐，生成 TakeFromOtherInventory。
/// 在逐件挑选时跳过动物背包里的桶，继续寻找普通口粮或地上的桶。
/// </summary>
[HarmonyPatch(typeof(FoodUtility), nameof(FoodUtility.WillEat),
    typeof(Pawn), typeof(Thing), typeof(Pawn), typeof(bool), typeof(bool))]
public static class Patch_EndlessBucket_PreventAnimalInventoryTransfer
{
    public static void Postfix(Pawn p, Thing food, Pawn getter, ref bool __result)
    {
        if (!__result || food is not EndlessBucket || getter == null || getter == p)
            return;

        // 阻止殖民者/狱卒主动把无尽薄荷冰淇淋桶拿去送给或喂给囚犯；
        // 若玩家手动把桶放到囚犯房间里，囚犯自行进食（getter == p）不受影响。
        if (p != null && p.IsPrisoner)
        {
            __result = false;
            return;
        }

        if (getter.RaceProps.Animal && food.ParentHolder is Pawn_InventoryTracker inventory
            && inventory == getter.inventory)
        {
            __result = false;
        }
    }
}

/// <summary>
/// 解除任务客居者/难民装备栏对无尽薄荷冰淇淋桶的 (锁定) 限制，
/// 保证玩家在正常游玩（含旧存档已被拿入背包的情况）下可以直接点击丢弃取下。
/// </summary>
[HarmonyPatch(typeof(EquipmentUtility), nameof(EquipmentUtility.QuestLodgerCanUnequip))]
public static class Patch_EndlessBucket_AllowLodgerDrop
{
    public static void Postfix(Thing thing, ref bool __result)
    {
        if (!__result && thing is EndlessBucket)
        {
            __result = true;
        }
    }
}

/// <summary>
/// 对旧存档中已装入外派系难民/客居者背包的无尽薄荷冰淇淋桶自动安全吐出到脚下。
/// </summary>
[HarmonyPatch(typeof(Pawn_InventoryTracker), nameof(Pawn_InventoryTracker.InventoryTrackerTick))]
public static class Patch_EndlessBucket_AutoDropExternalInventory
{
    public static void Postfix(Pawn ___pawn)
    {
        if (___pawn != null && ___pawn.IsHashIntervalTick(60) && EndlessBucket.IsExternalPawn(___pawn))
        {
            EndlessBucket.DropFromExternalInventory(___pawn);
        }
    }
}

/// <summary>
/// 外派系/客居者离开地图前终极兜底：强制掉落背包或手中携带的无尽薄荷冰淇淋桶，杜绝被带走。
/// </summary>
[HarmonyPatch(typeof(Pawn), nameof(Pawn.ExitMap))]
public static class Patch_EndlessBucket_DropOnExitMap
{
    public static void Prefix(Pawn __instance)
    {
        if (EndlessBucket.IsExternalPawn(__instance))
        {
            EndlessBucket.DropAllFromExternalPawn(__instance);
        }
    }
}

/// <summary>
/// 登船（穿梭机/运输舱）等绕过 ExitMap 直接 DeSpawn 离图的场景兜底：在离地前强制掉落无尽薄荷冰淇淋桶。
/// </summary>
[HarmonyPatch(typeof(Pawn), nameof(Pawn.DeSpawn))]
public static class Patch_EndlessBucket_DropOnDeSpawn
{
    public static void Prefix(Pawn __instance, DestroyMode mode)
    {
        if (mode == DestroyMode.Vanish && __instance != null && __instance.Spawned
            && EndlessBucket.IsExternalPawn(__instance))
        {
            EndlessBucket.DropAllFromExternalPawn(__instance);
        }
    }
}
