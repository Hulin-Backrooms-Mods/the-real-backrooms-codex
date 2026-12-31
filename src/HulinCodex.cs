using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace HulinCodex
{
    [BepInPlugin("local.hulin.codex", HulinDeveloperCodex.ModName, "1.4.2")]
    public sealed class HulinDeveloperCodex : BaseUnityPlugin
    {
        internal const string ModName = "The Real Backrooms Codex";
        private static readonly Color Ink = new Color32(25, 16, 23, 255);
        private static readonly Color Panel = new Color32(35, 23, 31, 255);
        private static readonly Color Selected = new Color32(72, 38, 48, 255);
        private static readonly Color Accent = new Color32(255, 154, 153, 255);
        private static readonly Color Muted = new Color32(214, 189, 198, 255);
        private static readonly Color White = new Color32(248, 237, 239, 255);
        private static readonly Color Gold = new Color32(246, 199, 136, 255);
        private static readonly Color Teal = new Color32(142, 225, 201, 255);
        private static readonly Color Blue = new Color32(161, 198, 248, 255);
        private const int PageSize = 40;
        private List<Entry> records = new List<Entry>();
        private List<Entry> matches = new List<Entry>();
        private Dictionary<string, int> counts = new Dictionary<string, int>();
        private string category = "全部", query = "";
        private string itemGroup = "全部", pendingItemGroup;
        private string message = "";
        private Entry active;
        private CodexIndex index;
        private CharacterPackLookup packs;
        private string queuedPack;
        private string packStatus;
        private string packStatusId;
        private string requestedPackId;
        private readonly HashSet<string> attemptedPacks = new HashSet<string>(StringComparer.Ordinal);
        private readonly Stack<Entry> history = new Stack<Entry>();
        private Entry pendingNavigation;
        private Entry pendingSelection;
        private readonly HashSet<CodexLink> expandedLinks = new HashSet<CodexLink>();
        private CodexLink pendingExpansion;
        private DetailTab? pendingTab;
        private bool pendingBack;
        private DetailTab detailTab;
        private enum DetailTab { Readable, Raw, Inbound, Outbound, FloorEvents, FloorRules, EnemyMoves, EnemyLoot }
        private int page;
        private bool opened, refresh, focus;
        private Vector2 navigationScroll, listScroll, detailScroll;
        private GameObject inputShield;
        private CursorLockMode oldLock;
        private bool oldCursor;
        private GUIStyle heading, subheading, muted, body, button, search;
        private GUIStyle card, cardHeading, selectedTab, inactiveTab, warmAction, tealAction, blueAction, secondaryAction;
        private GUIStyle gainImpact, lossImpact, statusImpact, followupImpact;
        private readonly List<Texture2D> uiTextures = new List<Texture2D>();
        private Font font;

        private void Awake()
        {
            Logger.LogInfo(ModName + " ready. Press F8.");
        }

        private void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard != null && keyboard.f8Key.wasPressedThisFrame)
                SetOpen(!opened);
            if (!opened) return;
            if (refresh)
            {
                refresh = false;
                Rebuild();
            }
            if (queuedPack != null)
            {
                string id = queuedPack;
                queuedPack = null;
                ReadPack(id);
            }
            UpdatePackStatus();
        }

        private void SetOpen(bool value)
        {
            if (opened == value) return;
            opened = value;
            if (!value)
            {
                if (inputShield != null) inputShield.SetActive(false);
                Cursor.lockState = oldLock;
                Cursor.visible = oldCursor;
                return;
            }
            oldLock = Cursor.lockState;
            oldCursor = Cursor.visible;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            if (inputShield == null)
            {
                inputShield = new GameObject("Hulin Codex Input Shield", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
                inputShield.transform.SetParent(transform, false);
                var canvas = inputShield.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = 32767;
                var surface = new GameObject("Pointer Shield", typeof(RectTransform), typeof(Image));
                surface.transform.SetParent(inputShield.transform, false);
                var rect = surface.GetComponent<RectTransform>();
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMin = rect.offsetMax = Vector2.zero;
                surface.GetComponent<Image>().color = Color.clear;
            }
            inputShield.SetActive(true);
            refresh = focus = true;
        }

        private void OnDisable() { SetOpen(false); }

        private void OnDestroy()
        {
            if (inputShield != null) Destroy(inputShield);
            if (font != null) Destroy(font);
            foreach (var texture in uiTextures) Destroy(texture);
        }

        private void Rebuild()
        {
            try
            {
                var assembly = AppDomain.CurrentDomain.GetAssemblies()
                    .FirstOrDefault(a => a.GetName().Name == "Assembly-CSharp");
                if (assembly == null) throw new InvalidOperationException("找不到遊戲資料。");
                if (packs == null) packs = new CharacterPackLookup(assembly);
                var reader = new CodexIndex();
                records = reader.Read(assembly, warning => Logger.LogWarning(warning));
                index = reader;
                counts = records.GroupBy(row => row.Category).ToDictionary(g => g.Key, g => g.Count());
                message = reader.MissingSources == 0 ? "" : reader.MissingSources + " 個資料來源未讀取";
                Logger.LogInfo("Codex indexed " + records.Count + " records, "
                    + records.Sum(row => Count(row.Outbound) + Count(row.Inbound)) + " route entries, "
                    + records.Count(row => row.QuestItems != null && row.QuestItems.Count > 0) + " character quest guides.");
                Filter();
            }
            catch (Exception exception)
            {
                message = "建立索引失敗。可在主選單重新整理。";
                Logger.LogWarning(exception);
            }
        }

        private void UpdatePackStatus()
        {
            string id = active != null && active.QuestItems != null ? active.Id : null;
            if (id == null || packs == null || id == packStatusId) return;
            packStatusId = id;
            try
            {
                if (packs.Loaded(id)) packStatus = "已查閱本機角色事件";
                else if (!packs.HasLocalPack(id)) packStatus = "此角色沒有獨立事件檔，顯示目前已索引的資料。";
                else
                {
                    packStatus = "尚未讀取此角色的本機事件";
                    if (requestedPackId == id && attemptedPacks.Add(id))
                    {
                        queuedPack = id;
                        packStatus = "正在查閱本機角色事件…";
                    }
                }
            }
            catch (Exception ex)
            {
                packStatus = "無法查閱本機角色事件";
                Logger.LogWarning(ex);
            }
        }

        private void ReadPack(string id)
        {
            try
            {
                if (!packs.Read(id))
                {
                    if (packStatusId == id) packStatus = "本機角色資料未成功載入";
                    return;
                }
                Logger.LogInfo("Codex read local character pack: " + id);
                Rebuild();
                if (packStatusId == id) packStatus = "已查閱本機角色事件";
            }
            catch (Exception ex)
            {
                if (packStatusId == id) packStatus = "本機角色資料未成功載入";
                Logger.LogWarning(ex);
            }
        }

        private void Filter()
        {
            var terms = query.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            var previous = active;
            matches = records.Where(record => CodexIndex.Matches(record, category, terms)
                && (category != "物品" || itemGroup == "全部" || record.ItemGroup == itemGroup)).ToList();
            string exact = query.Trim();
            if (exact.Length > 0)
                matches = matches.OrderBy(row => string.Equals(row.Id, exact, StringComparison.OrdinalIgnoreCase) ? 0
                    : string.Equals(row.Title, exact, StringComparison.OrdinalIgnoreCase) ? 1 : 2).ToList();
            else if (category == "武器詞條" || category == "怪物詞條")
                matches = matches.OrderBy(row => row.Id == "@rules" ? 0 : 1).ToList();
            var directMatch = exact.Length == 0 ? null : matches.FirstOrDefault(row =>
                string.Equals(row.Id, exact, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(row.Title, exact, StringComparison.OrdinalIgnoreCase));
            active = directMatch ?? matches.FirstOrDefault(row => previous != null && row.Category == previous.Category
                && row.Id == previous.Id && row.Title == previous.Title) ?? matches.FirstOrDefault();
            if (directMatch != null && directMatch.QuestItems != null && requestedPackId != directMatch.Id)
            {
                requestedPackId = directMatch.Id;
                packStatusId = null;
            }
            ResetDetail();
            int index = active == null ? 0 : matches.IndexOf(active);
            page = index / PageSize;
            listScroll = Vector2.zero;
        }

        private void ResetDetail()
        {
            detailScroll = Vector2.zero;
            detailTab = DetailTab.Readable;
            expandedLinks.Clear();
        }

        private void Navigate(Entry entry, bool remember)
        {
            if (entry == null || entry == active) return;
            if (remember && active != null) history.Push(active);
            category = entry.Category;
            if (category == "物品") itemGroup = "全部";
            query = "";
            active = entry;
            Filter();
        }

        private void Styles()
        {
            if (body != null) return;
            font = Font.CreateDynamicFontFromOSFont(new[] { "Microsoft JhengHei", "Segoe UI" }, 18);
            heading = Label(30, White, true);
            subheading = Label(19, Accent, true);
            muted = Label(13, Muted, false);
            body = Label(15, White, false);
            button = Label(15, White, false);
            button.padding = new RectOffset(10, 6, 0, 0);
            button.wordWrap = false;
            button.clipping = TextClipping.Clip;
            button.alignment = TextAnchor.MiddleLeft;
            search = new GUIStyle(GUI.skin.textField)
            {
                font = font, fontSize = 17, border = new RectOffset(8, 8, 8, 8), padding = new RectOffset(12, 10, 8, 5)
            };
            search.normal.background = Plate(new Color32(36, 23, 31, 255), new Color32(106, 67, 79, 255));
            search.focused.background = Plate(new Color32(39, 25, 34, 255), Accent);
            search.normal.textColor = search.focused.textColor = White;
            card = new GUIStyle
            {
                border = new RectOffset(8, 8, 8, 8), padding = new RectOffset(12, 12, 10, 11)
            };
            card.normal.background = Plate(new Color32(44, 27, 37, 255), new Color32(104, 60, 73, 255));
            cardHeading = Label(15, White, true);
            cardHeading.alignment = TextAnchor.MiddleLeft;
            cardHeading.wordWrap = false;
            cardHeading.clipping = TextClipping.Clip;
            cardHeading.border = new RectOffset(8, 8, 8, 8);
            cardHeading.padding = new RectOffset(9, 8, 0, 0);
            cardHeading.hover.background = Plate(new Color32(72, 40, 52, 255), Accent);
            cardHeading.hover.textColor = White;
            warmAction = ActionStyle(Gold, new Color32(66, 44, 33, 255), new Color32(94, 59, 37, 255));
            tealAction = ActionStyle(Teal, new Color32(24, 57, 51, 255), new Color32(31, 79, 67, 255));
            blueAction = ActionStyle(Blue, new Color32(35, 49, 73, 255), new Color32(53, 73, 105, 255));
            secondaryAction = ActionStyle(White, new Color32(49, 34, 45, 255), new Color32(74, 45, 59, 255));
            inactiveTab = ActionStyle(Muted, new Color32(39, 26, 35, 255), new Color32(64, 37, 47, 255));
            selectedTab = ActionStyle(Accent, Selected, new Color32(92, 47, 56, 255));
            gainImpact = Label(14, Teal, false);
            lossImpact = Label(14, Accent, false);
            statusImpact = Label(14, Gold, false);
            followupImpact = Label(14, Blue, false);
        }

        private GUIStyle ActionStyle(Color color, Color background, Color hover)
        {
            var style = Label(14, color, true);
            style.wordWrap = false;
            style.alignment = TextAnchor.MiddleCenter;
            style.border = new RectOffset(8, 8, 8, 8);
            style.padding = new RectOffset(7, 7, 2, 2);
            style.normal.background = Plate(background, Color.Lerp(background, color, .58f));
            style.hover.background = Plate(hover, color);
            style.active.background = style.hover.background;
            style.focused.background = style.hover.background;
            style.hover.textColor = style.active.textColor = style.focused.textColor = White;
            return style;
        }

        private Texture2D Plate(Color center, Color edge)
        {
            const int size = 20;
            const int radius = 5;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = Mathf.Max(radius - (x + .5f), (x + .5f) - (size - radius), 0);
                    float dy = Mathf.Max(radius - (y + .5f), (y + .5f) - (size - radius), 0);
                    float corner = Mathf.Sqrt(dx * dx + dy * dy);
                    if (corner >= radius) continue;
                    bool border = x == 0 || y == 0 || x == size - 1 || y == size - 1 || corner > radius - 1;
                    pixels[y * size + x] = border ? edge : center;
                }
            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            uiTextures.Add(tex);
            return tex;
        }

        private GUIStyle Label(int size, Color color, bool bold)
        {
            var result = new GUIStyle(GUI.skin.label)
            {
                font = font, fontSize = size, wordWrap = true,
                fontStyle = bold ? FontStyle.Bold : FontStyle.Normal
            };
            result.normal.textColor = color;
            return result;
        }

        private static void Fill(Rect rect, Color color)
        {
            Color previous = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = previous;
        }

        private bool Choice(Rect rect, string text, bool selected)
        {
            Fill(rect, selected ? Selected : Panel);
            if (selected) Fill(new Rect(rect.x, rect.y + 2, 3, rect.height - 4), Accent);
            return GUI.Button(rect, new GUIContent(text, text), button);
        }

        private void OnGUI()
        {
            if (!opened) return;
            Styles();
            int depth = GUI.depth;
            var matrix = GUI.matrix;
            float scale = Mathf.Min(1.35f, Mathf.Min(Screen.width / 1000f, Screen.height / 640f));
            GUI.depth = -1000;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
            float width = Mathf.Min(1240, Screen.width / scale - 40);
            float height = Mathf.Min(820, Screen.height / scale - 40);
            Fill(new Rect(0, 0, Screen.width / scale, Screen.height / scale), new Color(0, 0, 0, .68f));
            GUILayout.BeginArea(new Rect((Screen.width / scale - width) / 2, (Screen.height / scale - height) / 2, width, height));
            Fill(new Rect(0, 0, width, height), Ink);
            Fill(new Rect(0, 0, width, 3), Accent);
            GUI.Label(new Rect(20, 12, width - 230, 43), ModName, heading);
            GUI.Label(new Rect(22, 57, width - 235, 25), "真正的後室百科  ·  唯讀查詢  ·  含劇透", muted);
            if (GUI.Button(new Rect(width - 222, 23, 89, 34), "重新整理", secondaryAction)) refresh = true;
            if (GUI.Button(new Rect(width - 122, 23, 103, 34), "關閉  F8", selectedTab)) SetOpen(false);
            GUI.SetNextControlName("HulinCodexSearch");
            string updated = GUI.TextField(new Rect(20, 88, width - 106, 37), query, 200, search);
            if (string.IsNullOrEmpty(updated) && GUI.GetNameOfFocusedControl() != "HulinCodexSearch")
                GUI.Label(new Rect(30, 95, width - 128, 25), "搜尋名稱、ID、描述或數值，空格可組合關鍵字", muted);
            if (GUI.Button(new Rect(width - 77, 88, 57, 37), "清空", secondaryAction)) { updated = ""; focus = true; }
            if (focus && Event.current.type == EventType.Repaint)
            {
                GUI.FocusControl("HulinCodexSearch");
                focus = false;
            }
            if (query != updated) { query = updated; Filter(); }

            float contentHeight = height - 182;
            DrawNavigation(new Rect(20, 139, 205, contentHeight));
            float listWidth = Mathf.Clamp(width * .26f, 218, 318);
            DrawList(new Rect(235, 139, listWidth, contentHeight));
            DrawDetail(new Rect(245 + listWidth, 139, width - 265 - listWidth, contentHeight));
            string footer = records.Count + " 筆已索引  ·  部分事件需等原遊戲載入後才會出現";
            if (message.Length > 0) footer += "  ·  " + message;
            GUI.Label(new Rect(22, height - 36, width - 44, 28), footer, muted);
            GUILayout.EndArea();
            GUI.matrix = matrix;
            GUI.depth = depth;
            if (pendingSelection != null)
            {
                active = pendingSelection;
                pendingSelection = null;
                if (active.QuestItems != null)
                {
                    requestedPackId = active.Id;
                    packStatusId = null;
                }
                ResetDetail();
            }
            if (pendingItemGroup != null)
            {
                itemGroup = pendingItemGroup;
                pendingItemGroup = null;
                Filter();
            }
            if (pendingBack)
            {
                pendingBack = false;
                Navigate(history.Pop(), false);
            }
            if (pendingNavigation != null)
            {
                var target = pendingNavigation;
                pendingNavigation = null;
                Navigate(target, true);
            }
            if (pendingTab.HasValue)
            {
                detailTab = pendingTab.Value;
                pendingTab = null;
                detailScroll = Vector2.zero;
                expandedLinks.Clear();
            }
            if (pendingExpansion != null)
            {
                if (!expandedLinks.Remove(pendingExpansion)) expandedLinks.Add(pendingExpansion);
                pendingExpansion = null;
            }
        }

        private void DrawNavigation(Rect panel)
        {
            Fill(panel, Panel);
            GUI.Label(new Rect(panel.x + 10, panel.y + 5, panel.width - 16, 28), "分類", subheading);
            var viewport = new Rect(panel.x + 4, panel.y + 36, panel.width - 6, panel.height - 40);
            navigationScroll = GUI.BeginScrollView(viewport, navigationScroll,
                new Rect(0, 0, viewport.width - 16, CodexIndex.Categories.Length * 29));
            for (int i = 0; i < CodexIndex.Categories.Length; i++)
            {
                string name = CodexIndex.Categories[i];
                int count;
                if (name == "全部") count = records.Count;
                else counts.TryGetValue(name, out count);
                if (Choice(new Rect(1, i * 29, viewport.width - 17, 28), name + "  " + count, name == category))
                {
                    category = name;
                    active = null;
                    Filter();
                }
            }
            GUI.EndScrollView();
        }

        private void DrawList(Rect panel)
        {
            Fill(panel, Panel);
            GUI.Label(new Rect(panel.x + 10, panel.y + 5, panel.width - 16, 28), "結果  " + matches.Count, subheading);
            bool items = category == "物品";
            if (items) DrawItemGroups(new Rect(panel.x + 9, panel.y + 36, panel.width - 18, 63));
            float top = items ? 105 : 36;
            var viewport = new Rect(panel.x + 4, panel.y + top, panel.width - 7, panel.height - top - 40);
            int offset = PageSize * page;
            int size = Math.Min(PageSize, matches.Count - offset);
            listScroll = GUI.BeginScrollView(viewport, listScroll, new Rect(0, 0, viewport.width - 16, size * 37));
            for (int i = 0; i < size; i++)
            {
                var entry = matches[offset + i];
                string title = entry.Category == CodexIndex.PersonalQuests ? entry.Title
                    : items ? entry.ItemKind + "  ·  " + entry.Title : entry.Category + "  ·  " + entry.Title;
                if (Choice(new Rect(1, i * 37, viewport.width - 17, 35), title, entry == active))
                    pendingSelection = entry;
            }
            GUI.EndScrollView();
            int pages = Math.Max(1, (matches.Count + PageSize - 1) / PageSize);
            float y = panel.yMax - 36;
            if (page > 0 && Choice(new Rect(panel.x + 7, y, 61, 30), "上一頁", false)) { page--; listScroll = Vector2.zero; }
            GUI.Label(new Rect(panel.x + 78, y + 4, 84, 23), (page + 1) + " / " + pages, muted);
            if (page + 1 < pages && Choice(new Rect(panel.xMax - 68, y, 61, 30), "下一頁", false)) { page++; listScroll = Vector2.zero; }
        }

        private void DrawItemGroups(Rect bounds)
        {
            float width = (bounds.width - 12) / 4;
            for (int i = 0; i < CodexIndex.ItemGroups.Length; i++)
            {
                string group = CodexIndex.ItemGroups[i];
                var rect = new Rect(bounds.x + i % 4 * (width + 4), bounds.y + i / 4 * 32, width, 28);
                if (GUI.Button(rect, group, group == itemGroup ? selectedTab : inactiveTab)) pendingItemGroup = group;
            }
        }

        private void DrawDetail(Rect panel)
        {
            Fill(panel, Panel);
            GUILayout.BeginArea(new Rect(panel.x + 10, panel.y + 9, panel.width - 20, panel.height - 18));
            if (active == null) GUILayout.Label("沒有符合的資料", subheading);
            else
            {
                GUILayout.Label(active.Title, subheading);
                GUILayout.Label(active.Category + (active.Id.Length == 0 ? "" : "  ·  " + active.Id), muted);
                if (active.Context.Length > 0) GUILayout.Label("出處  " + active.Context, muted);
                GUILayout.Space(7);
                DrawDetailTabs();
                detailScroll = GUILayout.BeginScrollView(detailScroll);
                if (active.QuestItems != null)
                {
                    GUILayout.Label(active.Detail, muted, GUILayout.ExpandWidth(true));
                    if (packStatusId == active.Id && !string.IsNullOrEmpty(packStatus))
                    {
                        GUILayout.BeginHorizontal();
                        GUILayout.Label(packStatus, muted, GUILayout.ExpandWidth(true));
                        bool unread = packStatus == "尚未讀取此角色的本機事件";
                        if ((unread || packStatus == "本機角色資料未成功載入")
                            && GUILayout.Button(unread ? "查閱本機事件" : "再試一次", blueAction, GUILayout.Width(118), GUILayout.Height(28)))
                        {
                            queuedPack = active.Id;
                            packStatus = "正在查閱本機角色事件…";
                        }
                        GUILayout.EndHorizontal();
                    }
                    DrawLinks(active.QuestItems, "目前沒有可展開的專屬物品。");
                }
                else if (detailTab == DetailTab.Inbound)
                    DrawLinks(active.Inbound, "目前索引中沒有明列通往這裡的路徑。");
                else if (detailTab == DetailTab.Outbound)
                    DrawLinks(active.Outbound, "目前索引中沒有明列從這裡出發的路徑。");
                else if (detailTab == DetailTab.FloorRules)
                    DrawLinks(index.FloorRules(active), "此樓層未列額外規則。");
                else if (detailTab == DetailTab.FloorEvents)
                {
                    GUILayout.Label("依遊戲資料列出的觸發方式分組。通用事件與即時生成的遭遇可能另有入口。", muted);
                    DrawLinks(index.FloorEvents(active), "目前沒有明列在此樓層的事件。");
                }
                else if (detailTab == DetailTab.EnemyMoves) DrawLinks(index.EnemyMoves(active), "此敵人未列獨立招式。");
                else if (detailTab == DetailTab.EnemyLoot) DrawLinks(index.EnemyLoot(active), "此敵人未列掉落或戰術。");
                else if (detailTab == DetailTab.Readable && index != null && (active.Category == "樓層"
                    || active.Category == "事件" || active.Category == "遭遇" || active.Category == "敵人"
                    || active.Category == "物品" || active.Category == "怪物詞條" || active.Category == "武器詞條"))
                    DrawLinks(index.Overview(active), "此條目未列更多可讀資料。");
                else
                {
                    string detail = detailTab == DetailTab.Raw && index != null ? index.Technical(active) : active.Detail;
                    GUILayout.Label(detail, body, GUILayout.ExpandWidth(true));
                }
                GUILayout.EndScrollView();
            }
            GUILayout.EndArea();
        }

        private void DrawDetailTabs()
        {
            GUILayout.BeginHorizontal();
            if (history.Count != 0 && GUILayout.Button("‹ 返回", secondaryAction, GUILayout.Width(64), GUILayout.Height(31)))
                pendingBack = true;
            if (active.QuestItems == null)
            {
                string overview = active.Category == "事件" || active.Category == "遭遇" ? "事件流程"
                    : active.Category == "敵人" ? "戰鬥概要" : active.Category == "物品" ? "物品資訊" : "概要";
                Tab(overview, DetailTab.Readable);
                if (active.Category == "敵人")
                {
                    Tab("招式", DetailTab.EnemyMoves);
                    Tab("掉落與戰術", DetailTab.EnemyLoot);
                }
                if (active.Category == "樓層")
                {
                    Tab("樓層事件", DetailTab.FloorEvents);
                    Tab("樓層規則", DetailTab.FloorRules);
                    GUILayout.FlexibleSpace();
                    GUILayout.EndHorizontal();
                    GUILayout.Space(4);
                    GUILayout.BeginHorizontal();
                    Tab("從哪來 " + Count(active.Inbound), DetailTab.Inbound);
                    Tab("往哪去 " + Count(active.Outbound), DetailTab.Outbound);
                }
                Tab("原始欄位", DetailTab.Raw);
            }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            GUILayout.Space(7);
        }

        private static int Count(List<CodexLink> links) { return links == null ? 0 : links.Count; }

        private void Tab(string label, DetailTab option)
        {
            if (!GUILayout.Button(label, option == detailTab ? selectedTab : inactiveTab, GUILayout.Height(31),
                GUILayout.Width(Mathf.Clamp(label.Length * 13 + 18, 60, 115)))) return;
            pendingTab = option;
        }

        private void DrawLinks(List<CodexLink> links, string empty)
        {
            if (Count(links) == 0)
            {
                GUILayout.Label(empty, muted, GUILayout.ExpandWidth(true));
                return;
            }
            if (detailTab == DetailTab.Inbound || detailTab == DetailTab.Outbound)
                GUILayout.Label("包含已載入的出口、道路及事件分支；部分動態路線需在遊戲內觸發。", muted);
            foreach (var link in links) DrawCard(link, false);
        }

        private void DrawCard(CodexLink link, bool nested)
        {
            GUILayout.Space(nested ? 5 : 9);
            GUILayout.BeginVertical(card);
            bool expanded = link.Inline || expandedLinks.Contains(link);
            string title = string.IsNullOrEmpty(link.Kind) ? link.Title : link.Kind + "  ·  " + link.Title;
            string prefix = expanded ? "▾  " : "▸  ";
            if (link.Inline) GUILayout.Label(title, subheading);
            else if (GUILayout.Button(new GUIContent(prefix + title, link.Title), cardHeading, GUILayout.Height(31)))
                pendingExpansion = link;
            if (!string.IsNullOrEmpty(link.Summary)) GUILayout.Label(link.Summary, muted);
            if (!string.IsNullOrEmpty(link.Preview)) GUILayout.Label(link.Preview, body);

            bool canOpen = !string.IsNullOrEmpty(link.ItemId) || !string.IsNullOrEmpty(link.FloorId)
                || !string.IsNullOrEmpty(link.QuestId) || !string.IsNullOrEmpty(link.EventId) || !string.IsNullOrEmpty(link.EncounterId);
            if (canOpen)
            {
                GUILayout.Space(4);
                GUILayout.BeginHorizontal();
                LinkButton("開啟物品 ›", "物品", link.ItemId, tealAction);
                LinkButton("開啟任務 ›", "任務", link.QuestId, warmAction);
                LinkButton("開啟樓層 ›", "樓層", link.FloorId, blueAction);
                LinkButton("開啟事件 ›", "事件", link.EventId, secondaryAction);
                LinkButton("開啟遭遇 ›", "遭遇", link.EncounterId, secondaryAction);
                GUILayout.FlexibleSpace();
                GUILayout.EndHorizontal();
            }
            if (expanded)
            {
                if (link.CompactImpacts) DrawImpacts(link.Impacts, true);
                if (!string.IsNullOrEmpty(link.Detail))
                {
                    GUILayout.Space(6);
                    GUILayout.Label(link.Detail, body);
                }
                DrawStats(link.Stats, link.StatsAsRows);
                if (!link.CompactImpacts) DrawImpacts(link.Impacts);
                if (link.Children != null)
                    foreach (var child in link.Children) DrawCard(child, true);
            }
            GUILayout.EndVertical();
        }

        private void DrawStats(List<CombatStat> stats, bool asRows)
        {
            if (stats == null || stats.Count == 0) return;
            GUILayout.Space(7);
            if (asRows)
            {
                foreach (var stat in stats)
                {
                    GUILayout.BeginHorizontal();
                    GUILayout.Label(stat.Label, statusImpact, GUILayout.Width(116));
                    GUILayout.Label(stat.Value, body, GUILayout.ExpandWidth(true));
                    GUILayout.EndHorizontal();
                    GUILayout.Space(3);
                }
                return;
            }
            for (int i = 0; i < stats.Count; i += 3)
            {
                GUILayout.BeginHorizontal();
                for (int column = 0; column < 3; column++)
                {
                    int position = i + column;
                    GUILayout.BeginVertical(position < stats.Count ? card : GUIStyle.none, GUILayout.ExpandWidth(true));
                    if (position < stats.Count)
                    {
                        GUILayout.Label(stats[position].Label, muted);
                        GUILayout.Label(stats[position].Value, subheading);
                    }
                    GUILayout.EndVertical();
                }
                GUILayout.EndHorizontal();
                GUILayout.Space(4);
            }
        }

        private void DrawImpacts(List<CodexImpact> impacts, bool compact = false)
        {
            if (impacts == null || impacts.Count == 0) return;
            foreach (ImpactTone tone in new[] { ImpactTone.Gain, ImpactTone.Loss, ImpactTone.Change, ImpactTone.Followup })
            {
                var rows = impacts.Where(row => row.Tone == tone).Select(row => row.Text).ToArray();
                if (rows.Length == 0) continue;
                GUILayout.Space(4);
                string heading = tone == ImpactTone.Gain ? "獲得與恢復" : tone == ImpactTone.Loss ? "失去與扣減"
                    : tone == ImpactTone.Change ? "狀態與效果" : "後續觸發";
                var style = tone == ImpactTone.Gain ? gainImpact : tone == ImpactTone.Loss ? lossImpact
                    : tone == ImpactTone.Change ? statusImpact : followupImpact;
                if (!compact) GUILayout.Label(heading, style);
                foreach (string row in rows) GUILayout.Label((compact ? "" : "  •  ") + row, style);
            }
        }

        private void LinkButton(string label, string targetCategory, string id, GUIStyle style)
        {
            if (string.IsNullOrEmpty(id)) return;
            var row = records.FirstOrDefault(x => x.Category == targetCategory && x.Id == id);
            if (row != null && GUILayout.Button(label, style, GUILayout.Width(92), GUILayout.Height(29))) pendingNavigation = row;
        }
    }
}
