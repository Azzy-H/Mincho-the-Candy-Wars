#nullable disable
using MinchoCandyWars;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace MinchoCandyWars.QuestStory;

public static class Invitations
{
    static readonly string[] Candy = ["MechaCandy", "AmberonCandy", "NectarCandy", "MechaCandy", "PrismCandy", "LinglonCandy"];
    // 沁心糖能切换糖饰，初始 MechaCandy 与千机糖相同。只有她拥有专属祝福。
    internal static bool MatchesChief(Pawn pawn, int role)
    {
        if (pawn.GetComp<CompMinchoCore>() is not { Active: true } core) return false;
        bool blessed = pawn.health?.hediffSet?.HasHediff(MCW_HediffDefOf.MCW_QinxintangBlessing) == true;
        if (role == 0) return blessed;
        // GeneratedCandy 也会为随机珉巧分配同款糖饰，最高 4 级。Configure 将领袖的两项等级均设为 5。
        return !blessed && core.MinchoCoreGrade == 5 && core.MinchoBodyGrade == 5
            && core.CurrentCandyType?.defName == Candy[role];
    }

    static readonly int[][] Levels = [
        [12,19,8,8,8,8,8,19,12,19,19,19], [12,19,16,8,8,8,6,12,6,10,12,10],
        [6,8,8,4,19,14,12,10,8,19,18,16], [16,8,19,14,6,8,4,19,12,10,8,19],
        [12,20,8,10,8,10,10,12,10,10,6,10], [12,6,6,4,10,8,12,10,19,10,19,18]];
    static readonly int[][] Passions = [
        [2,2,0,0,0,0,0,2,2,2,2,2], [1,2,2,0,0,0,0,1,0,1,1,0],
        [0,0,0,0,2,1,1,0,0,2,2,1], [1,0,2,1,0,0,0,2,1,1,0,2],
        [1,2,0,1,0,1,1,1,0,1,0,0], [1,0,0,0,1,0,1,0,2,1,2,2]];
    static readonly string[] Skills = ["Shooting","Melee","Construction","Mining","Cooking","Plants","Animals","Crafting","Artistic","Medicine","Social","Intellectual"];
    static readonly string[][] Clothes = [
        ["MCW_DevilstrandFireSuit","Mincho_Knitwear","MCW_QinxinCrown"],
        ["MCW_DevilstrandFireSuit","Mincho_KnightlyTiara","Mincho_KnightlyCloak","Mincho_KnightlyDress","MCW_TowerShield"],
        ["MCW_DevilstrandFireSuit","MCW_NurseOutfit","MCW_NurseCap"],
        ["MCW_DevilstrandFireSuit","MCW_MechaArmor","MCW_HoloVisor","MCW_MechaWings"],
        ["MCW_DevilstrandFireSuit","MCW_Qipao"],
        ["MCW_DevilstrandFireSuit","MCW_GorgeousDress","MCW_LinglonTiara"]];
    static readonly string[] Weapons = [
        "Mincho_PlateMintchocoBlade",
        "MeleeWeapon_Mace",
        "Mincho_MintchocoPunch",
        "MCW_RW_VrocanGatling",
        "MCW_MintChocolateLongsword",
        "Mincho_MintchocoPunch"];
    public static void Open()
    {
        var s = Story.Current;
        if (!s.Victory)
        { StoryUtility.Letter("MinchoCandyWars.Invite.Title".Translate(), "MinchoCandyWars.Invite.Locked".Translate()); return; }
        var options = CharacterData.Names.Select((name, i) =>
        {
            var pawn = StoryCampaign.Chief(i);
            bool available = CanInvite(i);
            return new FloatMenuOption(CharacterData.DisplayName(i) + "MinchoCandyWars.Invite.Affinity".Translate(StoryCampaign.Affinity(i)).RawText + (pawn?.Faction == Faction.OfPlayer ? "MinchoCandyWars.Invite.Joined".Translate().RawText : available ? "" : "MinchoCandyWars.Invite.Unavailable".Translate().RawText), available ? () => Confirm(i) : null);
        }).ToList(); Find.WindowStack.Add(new FloatMenu(options));
    }
    public static bool CanInvite(int role)
    {
        var story = Story.Current;
        if (Find.AnyPlayerHomeMap == null || !StoryCampaign.CanInviteCharacter(role) || !StoryCampaign.CanTalk(role)) return false;

        var pawn = StoryCampaign.Chief(role);
        return pawn == null || (!pawn.Dead && !pawn.Downed && pawn.Faction != Faction.OfPlayer &&
            !pawn.IsCaravanMember() && (pawn.Spawned ? pawn.Map.IsPlayerHome : Find.WorldPawns.Contains(pawn)));
    }

    static void Confirm(int role)
    {
        Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation("MinchoCandyWars.Invite.Confirm".Translate(CharacterData.DisplayName(role)), () => Join(role)));
    }
    static void Join(int role)
    {
        var s = Story.Current; var map = Find.AnyPlayerHomeMap;
        if (!CanInvite(role)) return;
        var pawn = StoryCampaign.Chief(role);
        if (pawn != null)
        {
            UpgradeEquipment(pawn);
            EnsureMissingJoinGear(pawn, role);
        }
        if (pawn?.Spawned == true)
        {
            pawn.SetFaction(Faction.OfPlayer);
            GiveJoinSupplies(pawn, role);
            NotifyAccepted(role);
            return;
        }
        if (pawn == null)
        {
            pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(MCW_DefOf.MCW_SmartMincho, Faction.OfPlayer, forceGenerateNewPawn: true, fixedGender: Gender.Female, fixedBiologicalAge: 30, canGeneratePawnRelations: false));
            StoryCampaign.SetChiefDefaultName(pawn, role);
            Configure(pawn, role); s.Chiefs[role] = pawn; s.ChiefCreated[role] = true;
        }
        else { Find.WorldPawns.RemovePawn(pawn); pawn.SetFaction(Faction.OfPlayer); }
        GiveJoinSupplies(pawn, role);
        PodDelivery.Send([pawn], map);
        NotifyAccepted(role);
    }
    public static void Configure(Pawn pawn, int role)
    {
        var core = pawn.GetComp<CompMinchoCore>(); core.Active = true; core.MinchoCoreGrade = 5; core.MinchoBodyGrade = 5;
        core.CurrentCandyType = DefDatabase<CandyTypeDef>.GetNamed(Candy[role]); core.MinchoCandyValue = core.CurrentMaxCandyValue;
        CharacterPersonality.Apply(pawn, role);
        for (int i = 0; i < Skills.Length; i++)
        {
            var skill = pawn.skills.GetSkill(DefDatabase<SkillDef>.GetNamed(Skills[i]));
            skill.Level = Passions[role][i] > 0 && Rand.Chance(0.8f)
                ? Rand.RangeInclusive(16, 20) : Math.Clamp(Levels[role][i] + Rand.RangeInclusive(-2, 2), 0, 20);
            skill.passion = (Passion)Passions[role][i];
        }
        AllianceBelief.Apply(pawn);
        pawn.health.AddHediff(MCW_HediffDefOf.Mincho_SupplementaryCore, pawn.RaceProps.body.corePart);
        if (role != 5)
        {
            var arms = pawn.health.hediffSet.GetNotMissingParts().Where(p => p.def == MCW_DefOf.Shoulder).ToList();
            foreach (var arm in role == 4 ? arms.TakeLast(1) : arms.Take(2)) pawn.health.AddHediff(MCW_HediffDefOf.ArchotechArm, arm);
            if (role is 0 or 4) foreach (var leg in pawn.health.hediffSet.GetNotMissingParts().Where(p => p.def == MCW_DefOf.Leg).Take(2).ToList()) pawn.health.AddHediff(MCW_HediffDefOf.ArchotechLeg, leg);
        }
        if (role == 0) { pawn.health.AddHediff(MCW_HediffDefOf.MCW_QinxintangBlessing); StoryUtility.EnsureLeaderRegeneration(pawn); }
        if (role == 3)
        {
            pawn.health.AddHediff(MCW_HediffDefOf.Mincho_Humanlike_Body_Hediff);
            if (ModsConfig.BiotechActive) pawn.health.AddHediff(HediffDefOf.MechlinkImplant, pawn.health.hediffSet.GetBrain());
        }
        pawn.apparel.DestroyAll(); pawn.equipment.DestroyAllEquipment();
        foreach (string id in Clothes[role])
        {
            if (Make(id, QualityCategory.Legendary) is not Apparel apparel) continue;
            if (id == "MCW_MechaArmor")
                apparel.TryGetComp<CompMechaArmorUpgrade>()?.SetTier(CompMechaArmorUpgrade.MaxTier);
            pawn.apparel.Wear(apparel, false);
            if (id is "MCW_LinglonTiara" or "MCW_QinxinCrown") pawn.outfits.forcedHandler.SetForced(apparel, true);
        }
        if (role == 3 && ModsConfig.BiotechActive) pawn.mechanitor?.Notify_BandwidthChanged();
        if (Weapons[role] != "" && Make(Weapons[role], QualityCategory.Legendary) is ThingWithComps weapon)
            pawn.equipment.AddEquipment(weapon);
        Appearance.Apply(pawn, role);
        pawn.skills.Notify_SkillDisablesChanged();
    }
    static void UpgradeEquipment(Pawn pawn)
    {
        bool upgradedMechaArmor = false;
        if (pawn.apparel != null)
        {
            foreach (var apparel in pawn.apparel.WornApparel)
            {
                apparel.TryGetComp<CompQuality>()?.SetQuality(QualityCategory.Legendary, ArtGenerationContext.Outsider);
                var upgrade = apparel.TryGetComp<CompMechaArmorUpgrade>();
                if (upgrade != null && !upgrade.IsMaxTier)
                {
                    upgrade.SetTier(CompMechaArmorUpgrade.MaxTier);
                    upgradedMechaArmor = true;
                }
            }
        }
        if (upgradedMechaArmor && ModsConfig.BiotechActive)
            pawn.mechanitor?.Notify_BandwidthChanged();
        if (pawn.equipment != null)
        {
            foreach (var eq in pawn.equipment.AllEquipmentListForReading)
                eq.TryGetComp<CompQuality>()?.SetQuality(QualityCategory.Legendary, ArtGenerationContext.Outsider);
        }
    }
    static void EnsureMissingJoinGear(Pawn pawn, int role)
    {
        if (role < 0 || role >= Weapons.Length) return;
        if (Weapons[role] != "" && pawn.equipment != null && pawn.equipment.Primary == null
            && Make(Weapons[role], QualityCategory.Legendary) is ThingWithComps weapon)
        {
            pawn.equipment.AddEquipment(weapon);
        }
        if (pawn.apparel != null && !pawn.apparel.WornApparel.Any(a => a.def?.defName == "MCW_DevilstrandFireSuit"))
        {
            var fireSuitDef = DefDatabase<ThingDef>.GetNamedSilentFail("MCW_DevilstrandFireSuit");
            if (fireSuitDef != null
                && ApparelUtility.HasPartsToWear(pawn, fireSuitDef)
                && pawn.apparel.CanWearWithoutDroppingAnything(fireSuitDef)
                && Make("MCW_DevilstrandFireSuit", QualityCategory.Legendary) is Apparel fireSuit)
            {
                pawn.apparel.Wear(fireSuit, false);
            }
        }
    }
    static void GiveJoinSupplies(Pawn pawn, int role)
    {
        if (role == 2)
        {
            AddInventoryItems(pawn, ThingDefOf.MedicineUltratech, 20);
        }
        else if (role == 5 && ModsConfig.RoyaltyActive)
        {
            AddInventoryItems(pawn, DefDatabase<ThingDef>.GetNamedSilentFail("Mincho_MinchoPsychicAmplifier"), 5);
        }
    }
    static void AddInventoryItems(Pawn pawn, ThingDef def, int count)
    {
        if (pawn?.inventory?.innerContainer == null || def == null || count <= 0) return;
        int remaining = count;
        int maxStack = Math.Max(1, def.stackLimit);
        while (remaining > 0)
        {
            int take = Math.Min(remaining, maxStack);
            var item = ThingMaker.MakeThing(def);
            item.stackCount = take;
            if (!pawn.inventory.innerContainer.TryAdd(item))
            {
                item.Destroy();
                break;
            }
            remaining -= take;
        }
    }
    static Thing Make(string id, QualityCategory quality)
    {
        var def = DefDatabase<ThingDef>.GetNamedSilentFail(id);
        if (def == null)
        {
            Log.WarningOnce($"[MCW] Invitations.Make: ThingDef '{id}' not found.", 7193401 ^ id.GetHashCode());
            return null;
        }
        var stuff = def.MadeFromStuff ? def.stuffCategories.Contains(StuffCategoryDefOf.Fabric) ? MCW_ThingDefOf.Hyperweave : GenStuff.DefaultStuffFor(def) : null;
        var plasteel = ThingDefOf.Plasteel;
        if (def.MadeFromStuff && plasteel.stuffProps.categories.Any(def.stuffCategories.Contains)) stuff = plasteel;
        var mint = MCW_ThingDefOf.Mincho_BlocksMintchoco;
        if (id == "MeleeWeapon_Mace" && mint.stuffProps.categories.Any(def.stuffCategories.Contains)) stuff = mint;
        var item = ThingMaker.MakeThing(def, stuff);
        if (item is Apparel) { item.SetColor(UnityEngine.Color.clear); item.SetColor(UnityEngine.Color.white); }
        item.TryGetComp<CompQuality>()?.SetQuality(quality, ArtGenerationContext.Outsider);
        return item;
    }
    static void NotifyAccepted(int role)
    {
        string name = CharacterData.DisplayName(role);
        string reply = $"MinchoCandyWars.Invite.Reply.{role}".Translate();
        StoryUtility.Letter("MinchoCandyWars.Invite.Accepted".Translate(name), $"{name}: {reply}");
    }
}
