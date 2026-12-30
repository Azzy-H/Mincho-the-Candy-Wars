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
        // 普通珉巧也能练满 5/5。旧版同步可能补写过经历，单凭经历不能认定身份。
        return !blessed && core.MinchoCoreGrade == 5 && core.MinchoBodyGrade == 5
            && core.CurrentCandyType?.defName == Candy[role] && HasSupplementaryCore(pawn)
            && CharacterPersonality.Matches(pawn, role)
            && (HasChiefBackstories(pawn, role) || HasChiefPassions(pawn, role));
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
        "Mincho_CandyCane",
        "Mincho_MintchocoPunch",
        "MCW_RW_VrocanGatling",
        "MCW_MintChocolateLongsword",
        "Mincho_MintchocoPunch"];
    static readonly string[] BackstoryIds = ["Qinxintang", "Amberon", "Nectar", "Mecha", "Prism", "Linglon"];
    const string AmberonWeaponMigrated = "MCW_Story_AmberonWeaponMigrated_CandyCane";

    static bool HasSupplementaryCore(Pawn pawn) =>
        pawn.health?.hediffSet?.HasHediff(MCW_HediffDefOf.Mincho_SupplementaryCore) == true;

    static bool HasChiefBackstories(Pawn pawn, int role)
    {
        string prefix = "MCW_Backstory_" + BackstoryIds[role];
        return pawn.story?.Childhood?.defName == prefix + "_Child"
            && pawn.story.Adulthood?.defName == prefix + "_Adult";
    }

    // 专属经历加入前的旧档仍有 Configure 写入的固定激情。技能等级会随训练改变。
    static bool HasChiefPassions(Pawn pawn, int role)
    {
        if (pawn.skills?.skills is not { } skills) return false;
        for (int i = 0; i < Skills.Length; i++)
        {
            var record = skills.FirstOrDefault(s => s.def?.defName == Skills[i]);
            if (record == null || record.passion != (Passion)Passions[role][i]) return false;
        }
        return true;
    }

    static bool HasUniqueChiefHair(Pawn pawn, int role) =>
        role is 1 or 2 or 4 or 5 && pawn.story?.hairDef?.defName == Appearance.HairName(role);

    internal static HashSet<Pawn> RepairMisboundChiefs(Story s)
    {
        var released = new HashSet<Pawn>();
        int? firstId = s.FirstPawnId;
        for (int role = 1; role < BackstoryIds.Length; role++)
        {
            var pawn = s.Chiefs.ElementAtOrDefault(role);
            if (pawn == null) continue;
            bool isFirst = pawn.thingIDNumber == firstId;
            bool hasCore = HasSupplementaryCore(pawn);
            bool hasTraits = CharacterPersonality.Matches(pawn, role);
            bool hasPassions = HasChiefPassions(pawn, role);
            bool hasUniqueHair = HasUniqueChiefHair(pawn, role);

            // 辅助核心可由原版 HAR 手术装给普通珉巧，不能单凭核心一票保留。
            // 真·领袖只要保留固定三特性、固定 12 项激情，或「辅助核心+专属定制发型」就绝不误解绑；
            // 旧版读档可能已补写过经历，不能单凭经历或核心保留误绑的普通殖民者。
            if (isFirst)
            {
                if (hasCore && hasTraits && HasChiefBackstories(pawn, role)) continue;
            }
            else
            {
                if (pawn.health?.hediffSet == null || pawn.story?.traits?.allTraits == null || pawn.skills?.skills == null)
                    continue;
                if (hasTraits || hasPassions || (hasCore && hasUniqueHair)) continue;
            }

            s.ClearChiefSlot(role, manual: false);
            released.Add(pawn);
            Log.Message($"[MCW] 已释放误绑的{CharacterData.DisplayName(role)}招募槽位（{pawn.ThingID}）。原小人保留，终局后可重新招募真正的领袖。");
        }
        return released;
    }

    internal static void EnsureChiefBackstories(Pawn pawn, int role)
    {
        if (pawn?.story == null || (uint)role >= BackstoryIds.Length) return;
        string prefix = "MCW_Backstory_" + BackstoryIds[role];
        var child = DefDatabase<BackstoryDef>.GetNamed(prefix + "_Child");
        var adult = DefDatabase<BackstoryDef>.GetNamed(prefix + "_Adult");
        if (pawn.story.Childhood == child && pawn.story.Adulthood == adult) return;
        pawn.story.Childhood = child;
        pawn.story.Adulthood = adult;
        // 1.7 同时调用 skills?.Notify_SkillDisablesChanged()，不改技能与激情。
        pawn.Notify_DisabledWorkTypesChanged();
    }

    internal static void EnsureLinglonPsylink(Pawn pawn)
    {
        if (pawn == null || pawn.Dead || !ModsConfig.RoyaltyActive) return;
        // 1.7 的初装分支会在 PostAdd 前设置 suppressPostAddLetter，并在 finally 复原。
        for (int level = pawn.GetPsylinkLevel(); level < 6; level++)
            pawn.ChangePsylinkLevel(1, sendLetter: false);
    }

    static void SyncChief(Pawn pawn, int role)
    {
        EnsureChiefBackstories(pawn, role);
        if (role == 5) EnsureLinglonPsylink(pawn);
    }

    internal static void SyncExistingChiefs()
    {
        for (int role = 0; role < BackstoryIds.Length; role++)
        {
            var pawn = StoryCampaign.Chief(role);
            if (pawn == null || pawn.Destroyed) continue;
            SyncChief(pawn, role);
            if (role != 1 || pawn.Dead || StoryFlags.GetBool(AmberonWeaponMigrated)) continue;
            var old = pawn.equipment?.Primary;
            if (old?.def?.defName == "MeleeWeapon_Mace")
            {
                if (Make(Weapons[1], QualityCategory.Legendary) is not ThingWithComps cane) continue;
                pawn.equipment.DestroyEquipment(old);
                pawn.equipment.AddEquipment(cane);
            }
            StoryFlags.SetBool(AmberonWeaponMigrated, true);
        }
    }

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

    static Ideo PlayerPrimaryIdeo => ModsConfig.IdeologyActive && !Find.IdeoManager.classicMode
        ? Faction.OfPlayer?.ideos?.PrimaryIdeo : null;

    // 只在正式加入时调用。读档补齐领袖资料时保留玩家后续的信仰选择。
    internal static void ApplyPlayerPrimaryIdeo(Pawn pawn) => SetJoinIdeo(pawn, PlayerPrimaryIdeo);

    static void SetJoinIdeo(Pawn pawn, Ideo playerIdeo)
    {
        if (playerIdeo == null || pawn?.ideo == null || pawn.Faction != Faction.OfPlayer ||
            pawn.ideo.Ideo == playerIdeo) return;
        pawn.ideo.SetIdeo(playerIdeo);
    }

    static void Join(int role)
    {
        var s = Story.Current; var map = Find.AnyPlayerHomeMap;
        if (!CanInvite(role)) return;
        var pawn = StoryCampaign.Chief(role);
        if (pawn != null)
        {
            SyncChief(pawn, role);
            UpgradeEquipment(pawn);
            EnsureMissingJoinGear(pawn, role);
            // SetFaction 会重新统计派系信徒人数，先记下邀请时的主信仰。
            var playerIdeo = PlayerPrimaryIdeo;
            if (!pawn.Spawned) Find.WorldPawns.RemovePawn(pawn);
            pawn.SetFaction(Faction.OfPlayer);
            SetJoinIdeo(pawn, playerIdeo);
        }
        else
        {
            pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(MCW_DefOf.MCW_SmartMincho, Faction.OfPlayer, forceGenerateNewPawn: true, fixedGender: Gender.Female, fixedBiologicalAge: 30, canGeneratePawnRelations: false));
            StoryCampaign.SetChiefDefaultName(pawn, role);
            Configure(pawn, role);
            s.BindChief(role, pawn);
        }
        GiveJoinSupplies(pawn, role);
        if (!pawn.Spawned) PodDelivery.Send([pawn], map);
        NotifyAccepted(role);
    }
    public static void Configure(Pawn pawn, int role)
    {
        var core = pawn.GetComp<CompMinchoCore>(); core.Active = true; core.MinchoCoreGrade = 5; core.MinchoBodyGrade = 5;
        core.CurrentCandyType = DefDatabase<CandyTypeDef>.GetNamed(Candy[role]); core.MinchoCandyValue = core.CurrentMaxCandyValue;
        CharacterPersonality.Apply(pawn, role);
        SyncChief(pawn, role);
        for (int i = 0; i < Skills.Length; i++)
        {
            var skill = pawn.skills.GetSkill(DefDatabase<SkillDef>.GetNamed(Skills[i]));
            skill.Level = Passions[role][i] > 0 && Rand.Chance(0.8f)
                ? Rand.RangeInclusive(16, 20) : Math.Clamp(Levels[role][i] + Rand.RangeInclusive(-2, 2), 0, 20);
            skill.passion = (Passion)Passions[role][i];
        }
        if (pawn.Faction == Faction.OfPlayer) ApplyPlayerPrimaryIdeo(pawn);
        else AllianceBelief.Apply(pawn);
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
        if (role == 1) StoryFlags.SetBool(AmberonWeaponMigrated, true);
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
