using System.Runtime.CompilerServices;
using HarmonyLib;
using MinchoCandyWars.Anomaly;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.Sound;

namespace MinchoCandyWars.Buildings.Defense;

[DefOf]
internal static class MintSnowDefOf
{
    public static ThingDef MCW_MintIceCreamSnow = null!;
    public static SoundDef Foam_Impact = null!;
    static MintSnowDefOf() => DefOfHelper.EnsureInitializedInCtor(typeof(MintSnowDefOf));
}

public sealed class Projectile_MintSnowball : Bullet_CandyTurret
{
    protected override void Impact(Thing? hitThing, bool blockedByShield = false)
    {
        Map map = Map;
        IntVec3 center = Position;
        base.Impact(hitThing, blockedByShield);
        if (blockedByShield) return;

        const float radius = 2.6f;
        MintSnowDefOf.Foam_Impact.PlayOneShot(new TargetInfo(center, map));
        MintCreamResidue.Puff(center, map, radius);
        foreach (IntVec3 cell in GenRadial.RadialCellsAround(center, radius, useCenter: true))
        {
            if (!cell.InBounds(map) || !cell.Standable(map) || cell.GetTerrain(map).IsWater ||
                !GenSight.LineOfSight(center, cell, map, skipFirstCell: true)) continue;

            var snow = (MintIceCreamSnow?)cell.GetFirstThing(map, MintSnowDefOf.MCW_MintIceCreamSnow)
                ?? (MintIceCreamSnow)GenSpawn.Spawn(MintSnowDefOf.MCW_MintIceCreamSnow, cell, map);
            float depth = Mathf.Lerp(1f, 0.55f, center.DistanceTo(cell) / radius);
            snow.Depth = Mathf.Max(snow.Depth, depth);
        }
    }
}

// SpawnSetup rebuilds this index from the loaded snow. Each game owns its own map IDs.
internal static class MintSnowIndex
{
    private static readonly ConditionalWeakTable<Game, Dictionary<int, int>> countsByGame = new();
    internal static bool HasActiveSnow(int mapId) =>
        countsByGame.TryGetValue(Current.Game, out var counts) && counts.ContainsKey(mapId);

    internal static void Add(int mapId)
    {
        var counts = countsByGame.GetOrCreateValue(Current.Game);
        counts[mapId] = counts.GetValueOrDefault(mapId) + 1;
    }

    internal static void Remove(int mapId)
    {
        if (!countsByGame.TryGetValue(Current.Game, out var counts) || !counts.ContainsKey(mapId)) return;
        if (counts[mapId] == 1) counts.Remove(mapId);
        else counts[mapId]--;
    }
}

public sealed class MintIceCreamSnow : ThingWithComps
{
    internal float Depth;
    internal float WalkSpeed => Mathf.Lerp(0.80f, 0.30f, Mathf.Clamp01(Depth));

    public override string LabelMouseover => "MCW_MintSnowWalkSpeed".Translate(
        LabelCap, Mathf.RoundToInt(WalkSpeed * 100f), MintSnowMovement.MinchoSpeedPercent);

    public override void SpawnSetup(Map map, bool respawningAfterLoad)
    {
        bool wasSpawned = Spawned;
        base.SpawnSetup(map, respawningAfterLoad);
        if (!wasSpawned && Spawned) MintSnowIndex.Add(map.uniqueID);
    }

    public override void DeSpawn(DestroyMode mode = DestroyMode.Vanish)
    {
        Map map = Map;
        base.DeSpawn(mode);
        if (map != null && !Spawned) MintSnowIndex.Remove(map.uniqueID);
    }

    public override void Notify_MyMapRemoved()
    {
        if (Spawned) MintSnowIndex.Remove(Map.uniqueID);
        base.Notify_MyMapRemoved();
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref Depth, "depth");
    }

    public override void TickRare()
    {
        base.TickRare();
        Depth -= 250f / 10000f;
        float snowfall = Map.weatherManager.SnowRate;
        if (Depth > 0f && snowfall > 0.1f && !Position.Roofed(Map))
        {
            float covered = Mathf.Min(Depth, 0.025f * snowfall);
            Depth -= covered;
            Map.snowGrid.AddDepth(Position, covered);
        }
        if (Depth <= 0.00001f) Destroy();
    }

    protected override void DrawAt(Vector3 drawLoc, bool flip = false)
    {
        float scale = def.graphicData.drawSize.x;
        var matrix = Matrix4x4.TRS(drawLoc, Quaternion.identity, new Vector3(scale, 1f, scale));
        // Keep the footprint continuous while the cover gradually becomes transparent.
        var material = FadedMaterialPool.FadedVersionOf(Graphic.MatSingleFor(this), 1f - Mathf.Pow(1f - Mathf.Clamp01(Depth), 3f));
        Graphics.DrawMesh(MeshPool.plane10, matrix, material, 0);
    }
}

// Scale the actual per-tick payment after vanilla movement, urgency and the 450-tick cap.
[HarmonyPatch(typeof(Pawn_PathFollower), "CostToPayThisTick")]
internal static class MintSnowMovement
{
    internal const int MinchoSpeedPercent = 125;

    static void Postfix(Pawn ___pawn, IntVec3 ___nextCell, ref float __result)
    {
        Map map = ___pawn.Map;
        if (map == null || !MintSnowIndex.HasActiveSnow(map.uniqueID)) return;
        if (!___pawn.Flying && ___nextCell.InBounds(map) &&
            ___nextCell.GetFirstThing(map, MintSnowDefOf.MCW_MintIceCreamSnow) is MintIceCreamSnow snow)
            __result *= MintAddiction.IsMincho(___pawn) ? MinchoSpeedPercent / 100f : snow.WalkSpeed;
    }
}
