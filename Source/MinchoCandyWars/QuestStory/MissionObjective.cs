#nullable disable
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace MinchoCandyWars.QuestStory;

public class MissionSiteWorker : SitePartWorker { }

// Native Site/Quest lifecycle remains responsible for travel, map ownership and expiry.
// Only success is narrowed to the actual objective, rather than a disappearing site.
public class MissionNode : QuestNode
{
    public int kind;
    protected override bool TestRunInt(Slate slate) => true;
    protected override void RunInt()
    {
        var site = QuestGen.slate.Get<Site>("site");
        var objective = new MissionObjective { Kind = kind, Site = site, Prisoner = QuestGen.slate.Get<Pawn>("prisoner") };
        objective.EnsureScales();
        site.SetFaction(Find.FactionManager.FirstFactionOfDef(DefDatabase<FactionDef>.GetNamed(kind == 5 ? "MCW_Alliance_Faction" : "MCW_RecycleCorp_Faction")));
        QuestGen.quest.AddPart(objective);
    }
}
public class MissionFactionNode : QuestNode
{
    public int kind;
    protected override bool TestRunInt(Slate slate) => true;
    protected override void RunInt() => QuestGen.slate.Set("siteFaction", Find.FactionManager.FirstFactionOfDef(DefDatabase<FactionDef>.GetNamed(kind == 5 ? "MCW_Alliance_Faction" : "MCW_RecycleCorp_Faction")));
}
public class MissionObjective : QuestPart, ITickableQuestPart
{
    public int Kind, EnteredAt = -1, Scale;
    public Site Site;
    public Pawn Prisoner;
    public Thing Sample, Computer;
    public List<Pawn> OutpostResidents = new();
    public bool OutpostResidentsRecorded;
    bool outpostGarrisonChecked;
    public bool Entered, ComputerKilled, ReinforcementsSent;
    public int NextWave = -1, FinalScale;
    public override string DescriptionPart => Kind switch
    {
        2 => "MinchoCandyWars.Mission.Rescue".Translate().RawText,
        3 or 9 => "MinchoCandyWars.Mission.Combat".Translate().RawText,
        5 => "MinchoCandyWars.Mission.OutpostDefense".Translate().RawText,
        4 => "MinchoCandyWars.Mission.Sample".Translate().RawText,
        6 => "MinchoCandyWars.Mission.Headquarters".Translate().RawText,
        _ => ""
    };
    public override IEnumerable<GlobalTargetInfo> QuestLookTargets { get { if (Site != null) yield return Site; } }
    public override void ExposeData()
    {
        base.ExposeData(); Scribe_Values.Look(ref Kind, "kind"); Scribe_Values.Look(ref Entered, "entered");
        Scribe_Values.Look(ref Scale, "scale");
        Scribe_Values.Look(ref EnteredAt, "enteredAt", -1); Scribe_Values.Look(ref ComputerKilled, "computerKilled");
        Scribe_Values.Look(ref WaveSlot, "waveSlot"); Scribe_Values.Look(ref ReinforcementsSent, "reinforcementsSent"); Scribe_Values.Look(ref NextWave, "nextWave", -1); Scribe_Values.Look(ref FinalScale, "finalScale");
        Scribe_References.Look(ref Site, "site"); Scribe_References.Look(ref Prisoner, "prisoner");
        Scribe_References.Look(ref Sample, "sample"); Scribe_References.Look(ref Computer, "computer");
        Scribe_Collections.Look(ref OutpostResidents, "outpostResidents", LookMode.Reference);
        Scribe_Values.Look(ref OutpostResidentsRecorded, "outpostResidentsRecorded");
        Scribe_Values.Look(ref outpostGarrisonChecked, "outpostGarrisonChecked");
        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            OutpostResidents ??= new List<Pawn>();
            EnsureScales();
        }
    }
    internal void EnsureScales()
    {
        if (Scale > 0 && FinalScale > 0) return;
        float wealth = Find.AnyPlayerHomeMap?.wealthWatcher?.WealthTotal ?? 0;
        if (Scale <= 0) Scale = CampaignPolicy.GuardScale(wealth);
        if (FinalScale <= 0) FinalScale = Math.Clamp((int)(wealth / 8000f) + 1, 4, 10);
    }
    public override void Cleanup()
    {
        base.Cleanup(); Sample?.questTags?.Remove("MCWQ101_Sample");
    }
    public void Check()
    {
        if (quest.State != QuestState.Ongoing) return;
        var map = Site?.Map;
        if (Kind == 5 && map != null) CheckOutpostGarrison(map);
        if (Kind == 6 && map != null && !ComputerKilled &&
            (Computer == null || Computer.Destroyed || !Computer.Spawned || Computer.Map != map))
        {
            // 旧存档兜底：若此前因地图尺寸或缺失DLC导致主脑电脑未生成，进图后自动补齐到中央。
            Computer = map.listerThings.ThingsOfDef(MCW_ThingDefOf.MCWQ101_ContactComputer).FirstOrDefault()
                ?? MissionBuildings.SpawnContactComputer(map, Find.FactionManager.FirstFactionOfDef(MCW_DefOf.MCW_RecycleCorp_Faction));
        }
        if (map != null && !Entered) { Entered = true; EnteredAt = Find.TickManager.TicksGame; StoryUtility.Letter("MinchoCandyWars.Mission.Title".Translate().RawText, DescriptionPart); }
        if (map != null && Entered) Reinforce(map);
        bool success = Kind switch
        {
            2 => Prisoner is { Dead: false, Faction.IsPlayer: true, IsPrisoner: false } &&
                Prisoner.MapHeld?.Parent != Site && (Prisoner.Spawned || Prisoner.IsCaravanMember() || IsRecovered(Prisoner)),
            4 => Sample != null && !Sample.Destroyed && IsRecovered(Sample),
            6 => ComputerKilled,
            3 or 5 or 9 => map != null && CampaignPolicy.ThreatDefeated(Entered, CountActiveRecycleThreats(map)),
            _ => false
        };
        if (Kind == 5 && map != null && !HasLivingOutpostResident(map))
        { quest.End(QuestEndOutcome.Fail); return; }
        if (success) { if (Kind == 6) HeadquartersVictory.Apply(map); quest.End(QuestEndOutcome.Success); return; }
        if (Kind == 2 && Prisoner?.Dead == true || Site == null || Site.Destroyed || Kind == 4 && Sample?.Destroyed == true)
            quest.End(QuestEndOutcome.Fail);
    }
    public void Tick() => Check();
    internal void CheckOutpostGarrison(Map map)
    {
        if (outpostGarrisonChecked || !OutpostResidentsRecorded || quest.State != QuestState.Ongoing) return;
        // 旧容器只留下一人。保留已记录的居民和伤亡，战斗结束后不再补员。
        if (OutpostResidents.Count == 1 && OutpostResidents[0] is { Dead: false, Destroyed: false } &&
            map.mapPawns.AllPawnsSpawned.Any(p => !p.Dead && !p.Downed && !p.IsPrisoner && p.Faction?.def == MCW_DefOf.MCW_RecycleCorp_Faction))
        {
            var alliance = Site.Faction;
            if (alliance?.def != MCW_DefOf.MCW_Alliance_Faction || alliance.defeated || alliance.HostileTo(Faction.OfPlayer)) return;
            var missing = SitePartWorker_MCWAllianceOutpost.GenerateMissingResidents(alliance, OutpostResidents).ToList();
            foreach (var pawn in missing) GenStep_MCWAllianceOutpost.SpawnResident(map, this, pawn);
            if (missing.Count > 0) LordMaker.MakeNewLord(alliance, new LordJob_DefendPoint(map.Center), map, missing);
        }
        outpostGarrisonChecked = true;
    }

    bool HasLivingOutpostResident(Map map)
    {
        if (OutpostResidentsRecorded || OutpostResidents.Count > 0)
            return OutpostResidents.Any(pawn => pawn is { Dead: false, Destroyed: false });

        // Older saves did not record which pawns originally lived at this site.
        return map.mapPawns.AllPawnsSpawned.Any(pawn => !pawn.Dead && pawn.Faction?.def == MCW_DefOf.MCW_Alliance_Faction);
    }

    int CountActiveRecycleThreats(Map map)
    {
        int count = 0;
        var pawns = map.mapPawns.AllPawnsSpawned;
        for (int i = 0; i < pawns.Count; i++)
        {
            if (IsActiveRecycleThreat(map, pawns[i])) count++;
        }
        return count;
    }

    bool IsActiveRecycleThreat(Map map, Pawn pawn)
    {
        if (pawn == null || pawn.Dead || pawn.Downed || pawn.IsPrisoner) return false;
        if (pawn.Faction?.def != MCW_DefOf.MCW_RecycleCorp_Faction) return false;

        // 溃逃或正在撤离地图的敌人不再视为有效战斗威胁
        if (pawn.InMentalState && pawn.MentalStateDef == MentalStateDefOf.PanicFlee) return false;
        var curJob = pawn.CurJob;
        if (curJob != null && (curJob.def == JobDefOf.Flee || curJob.def == JobDefOf.FleeAndCower || curJob.exitMapOnArrival))
            return false;
        var dutyDef = pawn.mindState?.duty?.def;
        if (dutyDef == DutyDefOf.ExitMapBest || dutyDef == DutyDefOf.ExitMapRandom ||
            dutyDef == DutyDefOf.ExitMapBestAndDefendSelf || dutyDef == DutyDefOf.ExitMapNearDutyTarget)
            return false;

        // 困在未探索迷雾或边缘死角、根本无法抵达战场的敌兵不阻塞任务结算
        if (pawn.Position.Fogged(map)) return false;
        return CanReachBattlefield(map, pawn);
    }

    bool CanReachBattlefield(Map map, Pawn enemy)
    {
        var traverse = TraverseParms.For(enemy, Danger.Deadly, TraverseMode.PassDoors);
        bool checkedAnyTarget = false;

        var freeColonists = map.mapPawns.FreeColonistsSpawned;
        for (int i = 0; i < freeColonists.Count; i++)
        {
            var colonist = freeColonists[i];
            if (colonist.Dead) continue;
            checkedAnyTarget = true;
            if (map.reachability.CanReach(enemy.Position, colonist.Position, PathEndMode.Touch, traverse))
                return true;
        }

        if (Kind == 5)
        {
            for (int i = 0; i < OutpostResidents.Count; i++)
            {
                var resident = OutpostResidents[i];
                if (resident == null || resident.Dead || resident.Destroyed || !resident.Spawned || resident.Map != map) continue;
                checkedAnyTarget = true;
                if (map.reachability.CanReach(enemy.Position, resident.Position, PathEndMode.Touch, traverse))
                    return true;
            }
        }

        if (!checkedAnyTarget)
            return map.reachability.CanReach(enemy.Position, map.Center, PathEndMode.Touch, traverse);

        return false;
    }

    void Reinforce(Map map)
    {
        if (Kind is not (3 or 6) || (Kind == 3 && ReinforcementsSent)) return;
        int now = Find.TickManager.TicksGame;
        if (now < EnteredAt + (Kind == 6 ? 500 : 2500)) return;
        if (Kind == 6 && (!map.GetComponent<HeadquartersLifecycle>().PlayerEntered || ComputerKilled || now < NextWave)) return;
        var faction = Find.FactionManager.FirstFactionOfDef(MCW_DefOf.MCW_Alliance_Faction);
        if (faction == null || faction.defeated || faction.HostileTo(Faction.OfPlayer)) return;
        EnsureScales();
        if (Kind == 3)
        {
            ReinforcementsSent = true;
            int n = Scale;
            MissionBuildings.Spawn(map, faction, "Mincho_Mercenary", 2 * n, true);
            MissionBuildings.Spawn(map, faction, "Mincho_Knight_Elite", n, true);
            MissionBuildings.Spawn(map, faction, "MCW_SmartMincho", 1, true);
            return;
        }
        // Continue rotating the reviewed human/mechanical formation until the computer is destroyed.
        int slot = WaveSlot % 16;
        string kind = slot switch
        {
            1 or 6 or 9 or 13 => "Mincho_Mercenary",
            2 or 11 => "Mincho_Defender", 4 => "Mincho_Knight_Elite", 7 => "MCW_SmartMincho",
            0 or 5 or 10 or 14 => "MCW_Mech_Battle", _ => "MCW_Mech_Defender"
        };
        var entry = HeadquartersLayout.ReinforcementEntry(map, slot);
        // 终局友军轮换加入高级珉巧魔像（仅替换 1 名常规单位，不增加波次规模与频率）。
        string specialGolem = slot switch
        {
            3 when ModsConfig.BiotechActive => "MCW_Mech_ShieldGolem",
            8 when ModsConfig.BiotechActive => "MCW_Mech_GreatswordGolem",
            12 when ModsConfig.BiotechActive => "MCW_Mech_UltraIceCreamCannonGolem",
            15 => "MinchoWitch_MinchoGolem",
            _ => null
        };
        int golems = specialGolem != null ? 1 : 0;
        var entries = MissionBuildings.FindEdgeEntries(map, entry);
        if (entries.Count > 0)
        {
            int regularCount = Math.Max(0, FinalScale - golems);
            var combat = map.GetComponent<HeadquartersCombat>();
            if (combat != null)
            {
                combat.EnqueueAllianceWave(kind, regularCount, specialGolem, golems, entry, entries);
            }
            else
            {
                MissionBuildings.Spawn(map, faction, kind, regularCount, true, entry, precomputedEntries: entries);
                if (golems > 0) MissionBuildings.Spawn(map, faction, specialGolem, golems, true, entry, precomputedEntries: entries);
            }
        }
        WaveSlot++; NextWave = now + 1250;
    }
    public int WaveSlot;
    bool IsRecovered(Thing item)
    {
        var holder = item.ParentHolder;
        while (holder != null)
        {
            if (holder is Pawn pawn && pawn.Faction == Faction.OfPlayer && pawn.MapHeld?.Parent != Site && (pawn.Spawned || pawn.IsCaravanMember())) return true;
            if (holder is TravellingTransporters transport && transport.Faction == Faction.OfPlayer) return true;
            if (holder is ActiveTransporterInfo { ParentHolder: null })
            {
                // Odyssey clears the cargo's parent during takeoff. The world flight still lists that same container.
                var flightCargo = new List<IThingHolder>();
                foreach (var flight in Find.WorldObjects.TravellingTransporters)
                    if (flight.Faction == Faction.OfPlayer) flight.GetChildHolders(flightCargo);
                if (flightCargo.Contains(holder)) return true;
            }
            holder = holder.ParentHolder;
        }
        return item.MapHeld?.IsPlayerHome == true ||
            Find.WorldObjects.AllWorldObjects.OfType<Gravship>().Any(ship =>
                ship.Faction == Faction.OfPlayer && IsInCargo(item, ship.Things.Concat(ship.Pawns)));
    }
    public static bool IsInCargo(Thing item, IEnumerable<Thing> cargo)
    {
        // Gravship stores cargo and passengers separately; search both collections
        // including inventories. Keep identity matching for the original quest sample.
        foreach (var carried in cargo)
        {
            if (carried == item) return true;
            if (carried is IThingHolder holder &&
                ThingOwnerUtility.GetAllThingsRecursively(holder).Contains(item)) return true;
        }
        return false;
    }
    public static MissionObjective For(Map map) => Find.QuestManager.QuestsListForReading.Where(q => q.State == QuestState.Ongoing)
        .SelectMany(q => q.PartsListForReading.OfType<MissionObjective>()).FirstOrDefault(p => p.Site == map.Parent);
}
