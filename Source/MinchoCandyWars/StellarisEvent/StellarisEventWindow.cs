#nullable disable
using System.Collections.Generic;
using System.Linq;
using MinchoCandyWars.Buildings;
using UnityEngine;
using Verse;

namespace MinchoCandyWars.StellarisEvent
{
    /// <summary>
    /// Stellaris 风格事件对话窗口
    /// 左侧展示角色立绘，右侧展示标题、描述和选项。
    /// </summary>
    public class StellarisEventWindow : Window
    {
        // ──────────────────── 布局常量 ────────────────────
        private const float WindowWidth = 980f;
        private const float WindowHeight = 640f;
        private const float PortraitWidth = 400f;
        private const float PortraitHeight = 640f;
        private const float DialoguePortraitWidth = 536f;
        private const float PortraitBleed = 14f;
        private const float TopSectionHeight = 280f;
        private const float TitleHeight = 50f;
        private const float OptionHeight = 35f;
        private const float OptionSpacing = 8f;
        private const float SectionPadding = 15f;

        // ──────────────────── 数据 ────────────────────
        private StellarisEventDef eventDef;
        private readonly StellarisEventDef rootEvent;
        private readonly Building contactConsole;
        private static bool IsConsolePowered(Building console) =>
            console is Building_MintIceCreamCommsConsole mint && mint.CanUseCommsNow
            || console is RimWorld.Building_CommsConsole vanilla && vanilla.CanUseCommsNow;
        private bool LostContact => rootEvent == MCW_EventDefOf.MCW_Event_AllianceGreeting && !IsConsolePowered(contactConsole);
        private int pageVersion;
        private readonly Dictionary<StellarisEventOption, System.Action> pageActions = new();
        private List<OptionDrawInfo> optionDrawInfos = new List<OptionDrawInfo>();
        private Vector2 descScrollPos = Vector2.zero;
        private Vector2 optionScrollPos = Vector2.zero;
        private string resolvedTitleText;
        private string resolvedDescText;

        // ──────────────────── 样式 ────────────────────
        // 右侧面板半透明覆盖层：对应 rightDiv `rgba(0.3, 0.3, 0.3, 0.15)`
        private static readonly Color OverlayColor = new Color(0.3f, 0.3f, 0.3f, 0f);
        // 选项按钮半透明：对应 option `rgba(0.3, 0.3, 0.3, 0.15)`
        private static readonly Color OptionColor = new Color(0.3f, 0.3f, 0.3f, 0.15f);
        private static readonly Color OptionColorHover = new Color(0.5f, 0.5f, 0.5f, 0.35f);
        private static readonly Color OptionColorDisabled = new Color(0.2f, 0.2f, 0.2f, 0.25f);
        // 分割线
        private static readonly Color DividerColor = new Color(0f, 0f, 0f, 0.4f);
        // 默认背景色（无自定义背景图时使用）
        private static readonly Color FallbackBgColor = new Color(0.08f, 0.08f, 0.12f);

        // ──────────────────── 内部类 ────────────────────
        private class OptionDrawInfo
        {
            public StellarisEventOption option;
            public bool available;
            public Rect rect;
            public string labelText;
            public string tooltipText;
        }

        // ──────────────────── 构造 ────────────────────

        public StellarisEventWindow(StellarisEventDef def)
        {
            rootEvent = eventDef = def;
            if (def == MCW_EventDefOf.MCW_Event_AllianceGreeting)
            {
                // 兼容原版通讯台与薄荷冰淇淋通讯台，且支持读档恢复窗口时自动查找可用通讯台。
                var selected = Find.Selector.SingleSelectedThing as Building;
                contactConsole = IsConsolePowered(selected)
                    ? selected
                    : Find.CurrentMap?.listerBuildings.AllBuildingsColonistOfClass<Building_MintIceCreamCommsConsole>()
                        .Cast<Building>()
                        .Concat(Find.CurrentMap.listerBuildings.AllBuildingsColonistOfClass<RimWorld.Building_CommsConsole>().Cast<Building>())
                        .FirstOrDefault(IsConsolePowered);
            }
            doCloseX = !def.forceChoose;
            closeOnCancel = !def.forceChoose;
            closeOnClickedOutside = false;
            absorbInputAroundWindow = true;
            forcePause = true;
            draggable = true;
            resizeable = false;
            preventCameraMotion = false;
            doWindowBackground = false; // 由 DrawBackground 处理背景绘制
            drawShadow = false;

            resolvedTitleText = eventDef.InjectParams((eventDef.title ?? eventDef.label).Translate().ToString());
            resolvedDescText = eventDef.ResolveLocalizedDescText(eventDef.desc);
            BuildOptionList();
        }

        public override Vector2 InitialSize => new Vector2(
            Mathf.Min(UI.screenWidth, WindowWidth), Mathf.Min(UI.screenHeight, WindowHeight));

        // ──────────────────── 选项列表构建 ────────────────────

        private void BuildOptionList()
        {
            optionDrawInfos.Clear();
            foreach (var opt in eventDef.options)
            {
                bool available = opt.IsAvailable();
                if (!available && opt.hideWhenDisabled)
                    continue;

                optionDrawInfos.Add(new OptionDrawInfo
                {
                    option = opt,
                    available = available,
                    labelText = eventDef.InjectParams((opt.label ?? "???").Translate().ToString()),
                    tooltipText = BuildOptionTooltipText(opt, available)
                });
            }
        }

        private string BuildOptionTooltipText(StellarisEventOption option, bool available)
        {
            if (!available && !string.IsNullOrEmpty(option.disabledReason))
                return eventDef.InjectParams(option.disabledReason.Translate().ToString());

            return eventDef.ResolveLocalizedDescText(option.desc ?? option.label);
        }

        // ──────────────────── 主绘制 ────────────────────

        public override void DoWindowContents(Rect inRect)
        {
            DrawBackground(inRect);
            float split = inRect.x + PortraitColumnWidth(inRect);
            DrawRightPanelOverlay(Rect.MinMaxRect(split, inRect.y, inRect.xMax, inRect.yMax));
        }

        private static float PortraitColumnWidth(Rect frame) => Mathf.Min(DialoguePortraitWidth, frame.width * .57f);

        // ──────────────────── 背景绘制 ────────────────────

        private void DrawBackground(Rect rect)
        {
            Texture2D bgTex = eventDef.backgroundTexture;
            if (bgTex != null)
            {
                GUI.DrawTexture(rect, bgTex, ScaleMode.ScaleAndCrop);
            }
            else
            {
                Widgets.DrawBoxSolid(rect, FallbackBgColor);
            }
        }

        // Verse 已结束内容区的裁切。仍在本窗口图层内，立绘可以越过背景边线。
        protected override void LateWindowOnGUI(Rect inRect)
        {
            base.LateWindowOnGUI(inRect);
            Texture2D tex = eventDef.selectedPicture;
            if (tex == null) return;

            Rect uv = QuestStory.CharacterData.DialoguePortraitRegion(eventDef.selectedPicturePath);
            if (uv.width > 0f && eventDef.selectedPictureOffsetX == 0f && eventDef.selectedPictureOffsetY == 0f)
            {
                Rect area = Rect.MinMaxRect(inRect.x - PortraitBleed, inRect.y - PortraitBleed,
                    inRect.x + PortraitColumnWidth(inRect), inRect.yMax + PortraitBleed);
                Vector2 art = new Vector2(tex.width * uv.width, tex.height * uv.height);
                float fit = Mathf.Min(area.width / art.x, area.height / art.y);
                Rect destination = new Rect(Vector2.zero, art * fit) { center = area.center };
                GUI.DrawTextureWithTexCoords(destination, tex, uv);
                return;
            }

            // 其他事件图和在 XML 中指定偏移的立绘沿用原来的取景。
            Rect viewport = new Rect(inRect.x, inRect.y, Mathf.Min(PortraitWidth, PortraitColumnWidth(inRect)),
                Mathf.Min(PortraitHeight, inRect.height));
            Rect imageRect = new Rect(eventDef.selectedPictureOffsetX, eventDef.selectedPictureOffsetY,
                tex.width * PortraitHeight / tex.height, PortraitHeight);
            GUI.BeginGroup(viewport);
            GUI.DrawTexture(imageRect, tex, ScaleMode.StretchToFill);
            GUI.EndGroup();
        }

        // ──────────────────── 右侧面板 ────────────────────

        /// <summary>
        /// 绘制右侧面板半透明覆盖层（对应 HTML .rightDiv）
        /// 包含上部的标题+描述以及下部的选项列表
        /// </summary>
        private void DrawRightPanelOverlay(Rect rightRect)
        {
            // 半透明覆盖层背景（对应 .rightDiv 的 rgba(0.3,0.3,0.3,0.15) + border-radius）
            Widgets.DrawBoxSolid(rightRect, OverlayColor);

            // ── 上部：标题 + 描述（对应 .topDiv > .nameAndDesc） ──
            float topHeight = Mathf.Min(TopSectionHeight, rightRect.height * .48f);
            Rect topRect = new Rect(rightRect.x, rightRect.y, rightRect.width, topHeight);
            DrawTopSection(topRect);

            // ── 下部：选项列表（对应 .optionList） ──
            Rect bottomRect = new Rect(
                rightRect.x,
                rightRect.y + topHeight,
                rightRect.width,
                rightRect.height - topHeight
            );
            DrawOptionSection(bottomRect);
        }

        private void DrawTopSection(Rect topRect)
        {
            // ── 标题（对应 .name：left-aligned） ──
            Rect titleRect = new Rect(
                topRect.x + SectionPadding,
                topRect.y + 10f,
                topRect.width - SectionPadding * 2f,
                TitleHeight
            );
            Text.Font = GameFont.Medium;
            Text.Anchor = TextAnchor.MiddleLeft;
            GUI.color = Color.white;
            Widgets.Label(titleRect, resolvedTitleText);
            Text.Anchor = TextAnchor.UpperLeft;
            Text.Font = GameFont.Small;
            GUI.color = Color.white;

            // ── 描述（对应 .desc：带顶部边框，padding，margin auto） ──
            Rect descRect = new Rect(
                topRect.x + SectionPadding,
                titleRect.yMax + 10f,
                topRect.width - SectionPadding * 2f,
                topRect.yMax - titleRect.yMax - 20f
            );

            // 描述顶部分割线（border-top: 1px solid black）
            Rect dividerRect = new Rect(descRect.x, descRect.y, descRect.width, 1f);
            Widgets.DrawBoxSolid(dividerRect, DividerColor);

            descRect.y += 6f;
            descRect.height -= 6f;

            // 描述文本区域（padding: 10px）
            Rect descTextRect = new Rect(descRect.x, descRect.y + 10f,
                descRect.width - 20f, descRect.height - 20f);

            // 计算高度必须使用与实际渲染（GUI.Label）完全相同的宽度：
            // 之前用 descTextRect.width（较宽）计算，渲染却用 width-16（较窄），
            // 宽度差导致按窄宽度换行后实际行数更多、高度超出计算值，
            // ScrollView 视口高度不足 → 长文本底部被裁剪（后半段看似"不换行被截掉"）。
            float renderWidth = descTextRect.width - 16f;
            float descHeight = Text.CalcHeight(resolvedDescText, renderWidth);
            Rect descViewRect = new Rect(0f, 0f, renderWidth, descHeight);

            Widgets.BeginScrollView(descTextRect, ref descScrollPos, descViewRect);
            GUI.color = new Color(0.9f, 0.9f, 0.9f);
            Widgets.Label(descViewRect, resolvedDescText);
            GUI.color = Color.white;
            Widgets.EndScrollView();
        }

        private void DrawOptionSection(Rect optionRect)
        {
            if (optionDrawInfos.Count == 0) return;
            Rect viewport = new Rect(optionRect.x + SectionPadding, optionRect.y + SectionPadding,
                optionRect.width - 2f * SectionPadding, optionRect.height - SectionPadding - 60f);
            float width = viewport.width - 16f; // 为滚动条留位，切换短、长选项时按钮列保持对齐。
            if (width <= 0f || viewport.height <= 0f) return;

            Text.Font = GameFont.Small;
            float total = 0f;
            foreach (var info in optionDrawInfos)
            {
                float height = Mathf.Max(OptionHeight, Text.CalcHeight(info.labelText, width) + 4f);
                info.rect = new Rect(0f, total, width, height);
                total += height + OptionSpacing;
            }
            total -= OptionSpacing;

            Rect view = new Rect(0f, 0f, width, Mathf.Max(total, viewport.height));
            StellarisEventOption selected = null;
            Widgets.BeginScrollView(viewport, ref optionScrollPos, view);
            foreach (var info in optionDrawInfos)
            {
                info.rect.y += view.height - total;
                if (DrawOption(info.rect, info)) selected = info.option;
            }
            Widgets.EndScrollView();
            // 翻页会重建选项列表，先结束当前页的绘制。
            if (selected != null) OnOptionSelected(selected);
        }

        /// <summary>
        /// 绘制半透明圆角选项按钮（对应 .option: text-align center, rgba bg, border-radius 7px）
        /// </summary>
        private bool DrawOption(Rect optRect, OptionDrawInfo info)
        {
            // 按钮背景：悬停时高亮
            Color bgColor = info.available
                ? (Mouse.IsOver(optRect) ? OptionColorHover : OptionColor)
                : OptionColorDisabled;
            Widgets.DrawBoxSolid(optRect, bgColor);

            // 按钮文本：居中
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.MiddleCenter;

            GUI.color = info.available ? Color.white : new Color(0.5f, 0.5f, 0.5f);
            Widgets.Label(optRect, info.labelText);
            GUI.color = Color.white;
            Text.Anchor = TextAnchor.UpperLeft;

            // 悬停提示
            if (!string.IsNullOrEmpty(info.tooltipText))
            {
                TooltipHandler.TipRegion(optRect, info.tooltipText);
            }
            return info.available && Widgets.ButtonInvisible(optRect);
        }

        // ──────────────────── 窗口关闭 ────────────────────

        public override void WindowUpdate()
        {
            base.WindowUpdate();
            if (LostContact) Close(false);
        }

        public override void Close(bool doCloseSound = true)
        {
            var pending = StellarisEventManager.PendingWindowEventDefName;
            if (pending != null && (pending == eventDef?.defName || pending == rootEvent?.defName))
                StellarisEventManager.PendingWindowEventDefName = null;
            base.Close(doCloseSound);
        }

        // ──────────────────── 选项处理 ────────────────────

        // ──────────────────── 对话分页（联络/聊天复用同一立绘窗口） ────────────────────

        /// <summary>从对话页返回原事件页；不触发原事件的 after，也不发信件。</summary>
        public void ReturnToEvent()
        {
            pageVersion++;
            pageActions.Clear();
            eventDef = rootEvent;
            resolvedTitleText = eventDef.InjectParams((eventDef.title ?? eventDef.label).Translate().ToString());
            resolvedDescText = eventDef.ResolveLocalizedDescText(eventDef.desc);
            descScrollPos = optionScrollPos = Vector2.zero;
            BuildOptionList();
        }

        /// <summary>把窗口切换成一页临时对话，选项由回调驱动，不经过事件系统的 reward/after。</summary>
#nullable enable annotations
        public void ShowConversation(string title, string text, string portrait, IEnumerable<(string label, System.Action action)> choices, string? backgroundPath = null)
#nullable disable annotations
        {
            pageVersion++;
            pageActions.Clear();
            eventDef = new StellarisEventDef
            {
                defName = "MCW_ConversationPage",
                title = title,
                desc = text,
                selectedPicturePath = portrait,
                selectedPicture = ContentFinder<Texture2D>.Get(portrait),
                options = new List<StellarisEventOption>()
            };
            if (!string.IsNullOrEmpty(backgroundPath))
                eventDef.backgroundTexture = ContentFinder<Texture2D>.Get(backgroundPath, false);
            foreach (var choice in choices)
            {
                var option = new StellarisEventOption { label = choice.label };
                eventDef.options.Add(option);
                pageActions.Add(option, choice.action);
            }
            resolvedTitleText = title;
            resolvedDescText = text;
            descScrollPos = optionScrollPos = Vector2.zero;
            BuildOptionList();
        }

        private void OnOptionSelected(StellarisEventOption option)
        {
            if (LostContact) { Close(false); return; }
            // 对话页选项：只做页面跳转，不关闭窗口、不执行 after
            if (pageActions.TryGetValue(option, out var navigate)) { navigate(); return; }

            int previousPage = pageVersion;

            // 执行 option 的 action
            option.action?.Execute();

            // 页面已被回调切换（例如选了下一层对话）则不关闭
            if (pageVersion != previousPage) return;

            // 关闭窗口
            Close();

            // 执行 after
            eventDef.after?.Execute();

            // 清理本事件内创建的所有 local flag
            StellarisEventFlagManager.ClearLocalFlags();
        }
    }
}
