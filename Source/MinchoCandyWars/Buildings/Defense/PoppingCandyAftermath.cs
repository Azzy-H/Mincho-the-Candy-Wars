using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace MinchoCandyWars.Buildings.Defense;

[DefOf]
internal static class PoppingCandyDefOf
{
    public static ThingDef MCW_PoppingCandyAftermath = null!;
    public static ThingDef MCW_TrapPoppingCandyIED = null!;
    public static SoundDef MCW_PoppingCandyPop = null!;

    static PoppingCandyDefOf() => DefOfHelper.EnsureInitializedInCtor(typeof(PoppingCandyDefOf));
}

public sealed class PoppingCandyAftermath : Thing
{
    internal const float Radius = 2.9f;
    private const float BlastRadius = 1.2f;
    private const int PopCount = 18;
    private const int Lifetime = 150;
    private const int FlashTicks = 14;
    private readonly record struct Flash(bool Spark, Vector3 Origin, Vector3 Destination, int Born,
        float Size, float Rotation, float Hop);

    private readonly List<Flash> flashes = new(10);
    private static Material? sparkMaterial;
    private int startedAt = -1;
    private int popsFired;
    private int Age => Find.TickManager.TicksGame - startedAt;

    public static void Start(IntVec3 center, Map map)
    {
        var burst = (PoppingCandyAftermath)GenSpawn.Spawn(PoppingCandyDefOf.MCW_PoppingCandyAftermath, center, map);
        burst.startedAt = Find.TickManager.TicksGame;
        burst.ExplodeAt(center);
    }

    protected override void Tick()
    {
        // Older saves may have a cosmetic aftermath whose original damage was already dealt.
        if (startedAt < 0 || Age >= Lifetime)
        {
            Destroy();
            return;
        }
        if (popsFired >= PopCount || Age < popsFired * Lifetime / PopCount) return;
        var openCells = GenRadial.RadialCellsAround(Position, Radius, true).Where(c =>
            c.InBounds(Map) && c.Standable(Map) && GenSight.LineOfSight(Position, c, Map, skipFirstCell: true));
        ExplodeAt(openCells.TryRandomElement(out var cell) ? cell : Position);
    }

    private void ExplodeAt(IntVec3 cell)
    {
        popsFired++;
        // Pop centers use the scatter radius. Each blast gets its full local radius within sight of the mine.
        var cells = DamageDefOf.Bomb.Worker.ExplosionCellsToHit(cell, Map, BlastRadius)
            .Where(c => GenSight.LineOfSight(Position, c, Map, skipFirstCell: true))
            .ToList();
        GenExplosion.DoExplosion(cell, Map, BlastRadius, DamageDefOf.Bomb, this, damAmount: 8,
            armorPenetration: 0.25f, chanceToStartFire: 0f,
            weapon: PoppingCandyDefOf.MCW_TrapPoppingCandyIED, overrideCells: cells,
            doVisualEffects: false, doSoundEffects: false);
        using var random = Rand.Block(Gen.HashCombineInt(thingIDNumber, Age));
        Pop(cell);
    }

    private void Pop(IntVec3 cell)
    {
        // Confine the crystal spray to the visible cell around each individual pop.
        const float spread = 0.42f;
        Vector3 origin = cell.ToVector3Shifted() + Rand.InsideUnitCircleVec3 * (spread * 0.2f);
        int expired = 0;
        while (expired < flashes.Count && Age - flashes[expired].Born >= FlashTicks) expired++;
        flashes.RemoveRange(0, expired);
        AddFlash(false, origin, origin, Rand.Range(0.8f, 1.04f), Rand.Range(0f, 360f), 0f);

        int grains = Rand.RangeInclusive(2, 4);
        for (int i = 0; i < grains; i++)
        {
            var point = origin + Rand.InsideAnnulusVector3(0.55f, 1f) * spread;
            AddFlash(true, origin, point, Rand.Range(0.28f, 0.45f), Rand.Range(-40f, 40f),
                spread * Rand.Range(0.12f, 0.3f));
        }
        PoppingCandyDefOf.MCW_PoppingCandyPop.PlayOneShot(new TargetInfo(cell, Map));
    }

    private void AddFlash(bool spark, Vector3 origin, Vector3 destination, float size, float rotation, float hop) =>
        flashes.Add(new Flash(spark, origin, destination, Age, size, rotation, hop));

    protected override void DrawAt(Vector3 drawLoc, bool flip = false)
    {
        sparkMaterial ??= MaterialPool.MatFrom("Effects/PoppingCandy/MCW_CandySpark", ShaderDatabase.Transparent);
        foreach (var flash in flashes)
        {
            float t = (Age - flash.Born) / (float)FlashTicks;
            if (t >= 1f) continue;
            var point = Vector3.Lerp(flash.Origin, flash.Destination, t);
            point.z += 4f * t * (1f - t) * flash.Hop;
            point.y = AltitudeLayer.MoteOverhead.AltitudeFor() + (flash.Spark ? 0.01f : 0f);
            float scale = flash.Size * (flash.Spark ? 1.12f - 0.4f * t : 0.65f + 0.85f * t);
            float angle = flash.Spark ? flash.Rotation * (0.65f + t) : flash.Rotation;
            var matrix = Matrix4x4.TRS(point, Quaternion.AngleAxis(angle, Vector3.up), new Vector3(scale, 1f, scale));
            float alpha = Mathf.Clamp01((1f - t) * 1.6f);
            var material = flash.Spark ? sparkMaterial : def.graphic.MatSingle;
            Graphics.DrawMesh(MeshPool.plane10, matrix, FadedMaterialPool.FadedVersionOf(material, alpha), 0);
        }
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref startedAt, "poppingCandyStartedAt", -1);
        Scribe_Values.Look(ref popsFired, "poppingCandyPopsFired");
    }
}

[HarmonyPatch(typeof(Pawn), nameof(Pawn.PostApplyDamage))]
internal static class PoppingCandyHit
{
    private static void Postfix(Pawn __instance, DamageInfo dinfo)
    {
        if (dinfo.Weapon == PoppingCandyDefOf.MCW_TrapPoppingCandyIED && dinfo.Def == DamageDefOf.Bomb)
            Hediff_CandyDefenseControl.ApplyMineCoating(__instance);
    }
}
