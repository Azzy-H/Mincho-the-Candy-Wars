using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace MinchoCandyWars.Buildings.Defense;

public sealed class CompProperties_AmberonShieldPylon : CompProperties_ProjectileInterceptor
{
    public CompProperties_AmberonShieldPylon()
    {
        compClass = typeof(CompAmberonShieldPylon);
        radius = 4.9f;
        hitPoints = 360;
        interceptGroundProjectiles = true;
    }
}

public sealed class CompAmberonShieldPylon : CompProjectileInterceptor
{
    private const int ChargePerSecond = 20;
    private const int RecoveryTime = 8 * GenDate.TicksPerHour;
    private const int FlashTime = 24;
    private const int NeverHit = -10000;
    private const string ShieldTexture = "Things/Building/Security/MCW_AmberonPylonShield";

    private int lastHitTick = NeverHit;
    private int recoverAtTick;
    private int chargeRemainder;
    private int powerCheckFromTick;
    private CompPowerTrader? power;
    private static Material? shieldMaterial;

    // Vanilla owns impact geometry, effects and hit points. Only this component recharges them.
    protected override int HitPointsPerInterval => 0;
    private bool Powered => power?.PowerOn == true;

    public override void PostSpawnSetup(bool respawningAfterLoad)
    {
        base.PostSpawnSetup(respawningAfterLoad);
        power = parent.GetComp<CompPowerTrader>();
        if (respawningAfterLoad)
        {
            powerCheckFromTick = Find.TickManager.TicksGame + 10;
            currentHitPoints = Mathf.Min(currentHitPoints, HitPointsMax);
            if (recoverAtTick > 0)
                recoverAtTick = lastHitTick + RecoveryTime;
        }
        else if (!Powered) ClearCharge();
    }

    public override void ReceiveCompSignal(string signal)
    {
        base.ReceiveCompSignal(signal);
        if (signal == CompPowerTrader.PowerTurnedOffSignal && Find.TickManager.TicksGame >= powerCheckFromTick)
            ClearCharge();
    }

    private void ClearCharge()
    {
        currentHitPoints = 0;
        chargeRemainder = 0;
    }

    internal bool CanIntercept(Thing? launcher)
    {
        return Powered && recoverAtTick == 0 && parent.Faction != null &&
            launcher?.Faction != null && launcher.Faction.HostileTo(parent.Faction);
    }

    internal void NotifyIntercept()
    {
        lastHitTick = Find.TickManager.TicksGame;
        if (currentHitPoints == 0)
        {
            recoverAtTick = lastHitTick + RecoveryTime;
            chargeRemainder = 0;
        }
    }

    public override void CompTick()
    {
        base.CompTick();
        if (!Powered)
        {
            if (Find.TickManager.TicksGame >= powerCheckFromTick) ClearCharge();
            return;
        }
        int now = Find.TickManager.TicksGame;
        if (recoverAtTick > 0)
        {
            if (now >= recoverAtTick)
            {
                recoverAtTick = 0;
                currentHitPoints = HitPointsMax / 2;
            }
            return;
        }

        if (currentHitPoints >= HitPointsMax) return;
        chargeRemainder += ChargePerSecond;
        if (chargeRemainder >= GenTicks.TicksPerRealSecond)
        {
            currentHitPoints++;
            chargeRemainder -= GenTicks.TicksPerRealSecond;
            if (currentHitPoints == HitPointsMax) chargeRemainder = 0;
        }
    }

    public override string CompInspectStringExtra()
    {
        int now = Find.TickManager.TicksGame;
        string status = "MCW_AmberonShieldEnergy".Translate(Powered ? currentHitPoints : 0, HitPointsMax);
        if (!Powered) status += "\n" + "MCW_AmberonShieldOffline".Translate();
        if (recoverAtTick > now)
        {
            // Round upwards so an active cooldown never displays zero hours.
            float hours = Mathf.Ceil((recoverAtTick - now) * 100f / GenDate.TicksPerHour) / 100f;
            return status + "\n" + "MCW_AmberonShieldRecovery".Translate(hours.ToString("0.00"));
        }
        if (!Powered) return status;
        if (currentHitPoints >= HitPointsMax) return status + "\n" + "MCW_AmberonShieldReady".Translate();
        return status + "\n" + "MCW_AmberonShieldCharging".Translate(ChargePerSecond);
    }

    public override void PostDraw()
    {
        if (!Powered || !Active || recoverAtTick != 0) return;
        shieldMaterial ??= MaterialPool.MatFrom(ShieldTexture, ShaderDatabase.Transparent);
        // The gold ring's centreline is at 124 px on the 256 px texture.
        float diameter = Props.radius * 2f * (128f / 124f);
        Vector3 center = parent.DrawPos;
        center.y = AltitudeLayer.MoteOverhead.AltitudeFor();
        var matrix = Matrix4x4.TRS(center, Quaternion.identity, new Vector3(diameter, 1f, diameter));
        float flash = Mathf.Clamp01(1f - (float)(Find.TickManager.TicksGame - lastHitTick) / FlashTime);
        var material = FadedMaterialPool.FadedVersionOf(shieldMaterial, Mathf.Lerp(0.58f, 1f, flash));
        Graphics.DrawMesh(MeshPool.plane10, matrix, material, 0);
    }

    // The base component adds inactive shield dots when selected. An offline dome is invisible.
    public override void PostDrawExtraSelectionOverlays() { }

    public override void PostExposeData()
    {
        base.PostExposeData();
        Scribe_Values.Look(ref lastHitTick, "amberonLastHitTick", NeverHit);
        Scribe_Values.Look(ref recoverAtTick, "amberonRecoverAtTick");
        Scribe_Values.Look(ref chargeRemainder, "amberonChargeRemainder");
    }
}

// CheckIntercept is non-virtual. Keep the game's per-map interceptor list, ground/air filtering,
// inward crossing test, and single projectile impact path for this shield and all other shields.
[HarmonyPatch(typeof(CompProjectileInterceptor), nameof(CompProjectileInterceptor.CheckIntercept))]
internal static class AmberonPylonInterception
{
    private static bool Prefix(CompProjectileInterceptor __instance, Projectile projectile)
        => __instance is not CompAmberonShieldPylon shield || shield.CanIntercept(projectile.Launcher);

    private static void Postfix(CompProjectileInterceptor __instance, bool __result)
    {
        if (__result && __instance is CompAmberonShieldPylon shield) shield.NotifyIntercept();
    }
}
