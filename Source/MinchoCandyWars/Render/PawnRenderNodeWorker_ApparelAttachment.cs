using RimWorld;
using Verse;

namespace MinchoCandyWars.Render;

/// <summary>
/// 服装挂载的普通 PawnRenderNode 专用 Worker（用于飞翼等非 PawnRenderNode_Apparel 节点）：
/// 保留爬行翻转行为，同时遵守 PawnRenderFlags.Clothes 显示开关，且不强制转换节点类型。
/// </summary>
public class PawnRenderNodeWorker_ApparelAttachment : PawnRenderNodeWorker_FlipWhenCrawling
{
    public override bool CanDrawNow(PawnRenderNode node, PawnDrawParms parms)
    {
        if (!base.CanDrawNow(node, parms)) return false;
        return parms.flags.FlagSet(PawnRenderFlags.Clothes);
    }
}

/// <summary>
/// 退役旧版纯视觉 Hediff 的清理组件：保留 Def 兼容旧档反序列化，同时在读档后自动从角色移除残留条目，确保健康面板零残留。
/// </summary>
public class HediffCompProperties_RetireLegacyVisual : HediffCompProperties
{
    public HediffCompProperties_RetireLegacyVisual()
    {
        compClass = typeof(HediffComp_RetireLegacyVisual);
    }
}

public class HediffComp_RetireLegacyVisual : HediffComp
{
    public override bool CompShouldRemove => true;
}
