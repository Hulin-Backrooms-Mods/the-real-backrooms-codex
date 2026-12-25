using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace HulinCodex
{
    internal enum ImpactTone { Gain, Loss, Change, Followup }

    internal sealed class CodexImpact
    {
        public ImpactTone Tone;
        public string Text;
    }

    internal sealed partial class CodexIndex
    {
        private readonly Dictionary<string, List<CodexLink>> floorEventGroups = new Dictionary<string, List<CodexLink>>(StringComparer.Ordinal);
        private readonly Dictionary<string, string> floorStates = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly Dictionary<Entry, List<CodexLink>> overviewCards = new Dictionary<Entry, List<CodexLink>>();
        private readonly Dictionary<Entry, List<CodexLink>> ruleCards = new Dictionary<Entry, List<CodexLink>>();
        private readonly Dictionary<string, HashSet<string>> eventLocations = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        private static readonly string[] FloorEventFields = { "arriveEvent", "events", "restEvents", "transitions", "shifts", "scatterEvents", "heatEvent", "encounters" };
        private static readonly string[] FloorEventTitles = { "抵達時觸發", "探索事件", "休息時觸發", "轉移事件", "變化事件", "隊伍分散事件", "熱度觸發", "戰鬥遭遇" };

        internal List<CodexLink> FloorEvents(Entry entry)
        {
            List<CodexLink> groups;
            return floorEventGroups.TryGetValue(entry.Id, out groups) ? groups : null;
        }

        private void IndexFloorEventSources(List<Tuple<object, string, string>> records, Dictionary<string, object> floors)
        {
            var events = records.Where(r => r.Item1.GetType().Name == "EventDef")
                .Select(r => r.Item1).Where(x => Id(x).Length > 0).GroupBy(Id)
                .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
            var scoped = events.Values.SelectMany(e => Strings(e, "levels").Select(f => Tuple.Create(f, e))).ToLookup(pair => pair.Item1, pair => pair.Item2, StringComparer.Ordinal);
            foreach (var pair in floors)
                foreach (object state in Many(pair.Value, "states"))
                {
                    string id = Id(state);
                    string label = LocalText(state, "name", "label");
                    if (id.Length > 0 && label.Length > 0 && !floorStates.ContainsKey(id)) floorStates.Add(id, label);
                }
            foreach (var pair in floors)
            {
                var groups = new List<CodexLink>();
                var seen = new HashSet<string>(StringComparer.Ordinal);
                for (int i = 0; i < FloorEventFields.Length; i++)
                {
                    string field = FloorEventFields[i];
                    var links = new List<CodexLink>();
                    if (field == "arriveEvent" || field == "heatEvent")
                    {
                        string eventId = Text(pair.Value, field);
                        if (eventId.Length == 0) continue;
                        object definition;
                        EventGroupLink(links, events.TryGetValue(eventId, out definition) ? definition : null, eventId, pair.Key, FloorEventTitles[i]);
                        seen.Add(eventId);
                    }
                    else
                        foreach (object data in Many(pair.Value, field))
                        {
                            string id = Id(data);
                            EventGroupLink(links, data, id, pair.Key, FloorEventTitles[i]);
                            if (id.Length > 0) seen.Add(id);
                        }
                    AddGroup(groups, FloorEventTitles[i], links);
                }
                var associated = scoped[pair.Key].Where(e => !seen.Contains(Id(e))).ToArray();
                var additional = new List<CodexLink>();
                foreach (object data in associated) EventGroupLink(additional, data, Id(data), pair.Key, "事件指定此樓層");
                AddGroup(groups, "其他指定此樓層的事件", additional);
                if (groups.Count > 0) floorEventGroups.Add(pair.Key, groups);
            }
        }

        private static void AddGroup(List<CodexLink> target, string label, List<CodexLink> links)
        {
            if (links.Count == 0) return;
            target.Add(new CodexLink { Title = label, Summary = links.Count + " 筆", Children = links });
        }

        private void EventGroupLink(List<CodexLink> links, object data, string id, string floorId, string occurrence)
        {
            bool encounter = data != null && data.GetType().Name == "EncounterDef";
            string title = data == null ? id : Short(LocalText(data, "title", "name", "sign", "path", "text", "id"), 84);
            if (string.IsNullOrEmpty(title)) title = "未命名事件";
            if (id.Length > 0 && !encounter)
            {
                HashSet<string> locations;
                if (!eventLocations.TryGetValue(id, out locations))
                    eventLocations.Add(id, locations = new HashSet<string>(StringComparer.Ordinal));
                locations.Add(FloorName(floorId) + " · " + occurrence);
            }
            links.Add(new CodexLink
            {
                Kind = encounter ? "遭遇" : "事件", Title = title,
                Summary = data == null ? "事件 ID 已列在樓層資料；事件內容尚未載入。"
                    : id.Length > 0 ? id + (encounter ? "" : " · " + Many(data, "options").Count() + " 個選項") : "",
                Detail = data == null ? "" : Join(EventGates(data), LocalText(data, "text")),
                EventId = encounter ? null : id, EncounterId = encounter ? id : null
            });
        }

        private string DescribeKnown(string value)
        {
            if (string.IsNullOrEmpty(value)) return "";
            if (!value.StartsWith("state:", StringComparison.Ordinal)) return Reference(value);
            string id = value.Substring(6);
            string label;
            return "樓層狀態為「" + (floorStates.TryGetValue(id, out label) ? label + " [" + id + "]" : id) + "」";
        }

        internal List<CodexLink> Overview(Entry entry)
        {
            List<CodexLink> cards;
            if (overviewCards.TryGetValue(entry, out cards)) return cards;
            object value;
            if (!sources.TryGetValue(entry, out value))
                cards = string.IsNullOrEmpty(entry.Detail) ? new List<CodexLink>()
                    : new List<CodexLink> { new CodexLink { Title = "生成規則", Preview = entry.Detail, Inline = true } };
            else switch (entry.Category)
            {
                case "樓層": cards = FloorOverview(value); break;
                case "敵人": cards = EnemyOverview(value); break;
                case "物品": cards = ItemOverview(value); break;
                case "怪物詞條": cards = EnemyModOverview(value); break;
                case "武器詞條": cards = WeaponAffixOverview(value); break;
                default: cards = EventOverview(entry, value); break;
            }
            overviewCards.Add(entry, cards);
            return cards;
        }

        private List<CodexLink> FloorOverview(object floor)
        {
            var details = new StringBuilder();
            Append(details, "難度", Text(floor, "difficulty"));
            Append(details, "離開所需探索步數", Text(floor, "stepsToExit"));
            if (true.Equals(Value(floor, "sublevel"))) details.AppendLine("子樓層");
            if (true.Equals(Value(floor, "noCommonEvents"))) details.AppendLine("停用通用事件池");
            if (true.Equals(Value(floor, "closed"))) details.AppendLine("封閉樓層");
            foreach (string field in new[] { "noLight", "noHarm", "noEscape", "noLinger", "exitsAlways" })
                if (true.Equals(Value(floor, field))) details.AppendLine(FieldLabel("LevelDef", field));
            string introduction = Join(LocalText(floor, "subtitle"), LocalText(floor, "intro"));
            var cards = new List<CodexLink>();
            AddInline(cards, "樓層介紹", introduction);
            AddInline(cards, "基本資訊", details.ToString().TrimEnd());
            AddInline(cards, "內容提醒", LocalText(floor, "contentWarning"));
            return cards;
        }

        internal List<CodexLink> FloorRules(Entry entry)
        {
            List<CodexLink> cards;
            if (ruleCards.TryGetValue(entry, out cards)) return cards;
            cards = new List<CodexLink>();
            ruleCards.Add(entry, cards);
            object floor;
            if (!sources.TryGetValue(entry, out floor)) return cards;
            AddInline(cards, "探索與環境",
                FieldLines(floor, "hungerDrain", "thirstDrain", "sanityDrift", "sanityFloor", "lostChance", "needsEvery", "heatName", "heatPerStep", "heatLimit", "gunHeat",
                    "noLight", "noHarm", "noLinger", "noEscape", "exitsAlways", "forgetOnLeave", "fleetingExits", "numbNeeds"));
            AddInline(cards, "離開與抵達",
                FieldLines(floor, "arriveItem", "leaveTrait", "leaveCures", "leaveCurse", "leaveCurseTo", "wipeTravel", "wipeTravelText"));
            AddInline(cards, "事件池權重", FieldLines(floor, "eventWeight", "combatWeight", "shopWeight", "restWeight", "noCommonEvents"));
            var hazards = Many(floor, "extraHazards").ToList();
            var baseHazard = Value(floor, "stepHazard");
            if (baseHazard != null) hazards.Insert(0, baseHazard);
            int number = 0;
            AddGroup(cards, "探索危險", hazards.Select(h => HazardCard(h, ++number)).ToList());
            var states = new List<CodexLink>();
            foreach (object state in Many(floor, "states"))
            {
                var child = Value(state, "hazard");
                states.Add(new CodexLink
                {
                    Kind = "狀態", Title = LocalText(state, "name", "label", "id"), Summary = Id(state),
                    Detail = Join(LocalText(state, "text"), FieldLines(state, "weight", "whenSanityBelow", "atProgress", "lasts", "then", "sticky", "noExit", "exitsHere",
                        "hungerExtra", "thirstExtra", "heat", "lostChance", "shortcutChance", "noLight", "closedShops", "onlyOwnEvents",
                        "swapItems", "removeItems", "frozenTime", "lightMeter", "meter")),
                    Children = child == null ? null : new List<CodexLink> { HazardCard(child, 1) }
                });
            }
            AddGroup(cards, "樓層狀態", states);
            var meter = Value(floor, "meter");
            if (meter != null)
            {
                var builder = new StringBuilder();
                Write(meter, builder, new StringBuilder(), 0, false);
                AddInline(cards, "專屬計量表", builder.ToString().Trim());
            }
            return cards;
        }

        private CodexLink HazardCard(object hazard, int number)
        {
            string attr = Text(hazard, "attr");
            string difficulty = Nonzero(hazard, "dc");
            var impact = new List<CodexImpact>();
            AddDelta(impact, hazard, "hpLoss", "生命值", negative: true);
            AddDelta(impact, hazard, "sanityLoss", "理智", negative: true);
            return new CodexLink
            {
                Kind = "危險", Title = "危險 " + number, Inline = true,
                Summary = difficulty.Length == 0 ? "" : "判定  " + DisplayEnum(attr) + " · DC " + difficulty,
                Preview = LocalText(hazard, "text"), Impacts = impact,
                Detail = FieldLines(hazard, "chance", "trait", "onlyTrait", "safeTrait", "safeItem", "partySafeItem", "onlyStates",
                    "notStates", "minMeter", "shoesSafe", "helmetHalves", "warmSafe", "warmOnly")
            };
        }

        private List<CodexLink> EventOverview(Entry entry, object value)
        {
            var cards = new List<CodexLink>();
            var conditions = new StringBuilder();
            HashSet<string> locations;
            if (eventLocations.TryGetValue(entry.Id, out locations))
                Append(conditions, "已知觸發位置", string.Join("\n", locations.OrderBy(x => x, StringComparer.CurrentCulture).ToArray()));
            else if (!string.IsNullOrWhiteSpace(entry.Context)) Append(conditions, "列於", entry.Context);
            if (Strings(value, "levels").Any())
                Append(conditions, "指定樓層", string.Join("、", Strings(value, "levels").Select(FloorName).ToArray()));
            Append(conditions, "路徑／預告", Join(LocalText(value, "path"), LocalText(value, "sign")));
            string gates = EventGates(value);
            if (gates.Length > 0) conditions.AppendLine(gates);
            string extra = FieldLines(value, "individual", "forceSplit", "noLinger", "noSky", "noSurface",
                "countdown", "countdownOption", "weight");
            if (extra.Length > 0) conditions.AppendLine(extra);
            AddInline(cards, "觸發方式與條件", conditions.Length == 0 ? "事件資料未列固定位置或前置。" : conditions.ToString().TrimEnd());
            AddInline(cards, "事件文本", LocalText(value, "text"));
            var path = new HashSet<object>();
            AddEventOptions(cards, value, path, 0);
            if (entry.Category == "遭遇")
            {
                if (Strings(value, "enemies").Any())
                    AddInline(cards, "戰鬥對手", string.Join("、", Strings(value, "enemies").Select(Reference).ToArray()));
                AddAftermath(cards, Value(value, "aftermath"), path, 0);
            }
            return cards;
        }

        private void AddEventOptions(List<CodexLink> cards, object node, HashSet<object> path, int depth)
        {
            if (node == null || depth > 20 || !path.Add(node)) return;
            int number = 0;
            foreach (object option in Many(node, "options"))
                cards.Add(OptionCard(option, ++number, path, depth + 1));
            foreach (object branch in Many(node, "branches").Concat(Many(node, "stages")))
                AddStage(cards, branch, "事件分支", path, depth + 1);
            AddStage(cards, Value(node, "stage"), "後續階段", path, depth + 1);
            AddStage(cards, Value(node, "again"), "接續事件", path, depth + 1);
            if (node.GetType().Name == "SplitBranch") AddAftermath(cards, Value(node, "aftermath"), path, depth + 1);
            path.Remove(node);
        }

        private CodexLink OptionCard(object option, int number, HashSet<object> path, int depth)
        {
            string text = LocalText(option, "text", "soloText");
            var gate = new StringBuilder();
            var requires = Value(option, "requirement");
            string requirements = requires == null ? "" : DescribeRequirement(requires);
            Append(gate, "前置", requirements);
            string mode = Text(option, "mode");
            bool roll = mode.Length > 0 && mode != "None";
            string check = roll ? DisplayEnum(mode) + " · " + DisplayEnum(Text(option, "attr")) + " DC " + Text(option, "dc") : "無擲骰判定";
            if (true.Equals(Value(option, "flatDc"))) check += "（固定 DC）";
            var flags = FieldLines(option, "partyOnly", "pair", "reflex", "reflexText", "byDriver", "byFront", "byRear", "chooseActor", "hearing", "heroOwn");
            if (flags.Length > 0) gate.AppendLine(flags);
            var chance = Value(option, "chance");
            bool random = chance != null && Convert.ToDouble(chance) > 0 && Convert.ToDouble(chance) < 1;
            if (random)
            {
                AppendChance(gate, option, "chance", "隨機分支機率");
                check = (roll ? check + " · " : "") + "隨機機率 " + DisplayScalar(chance, "chance", false);
            }
            Append(gate, "提示", LocalText(option, "hint"));
            Append(gate, "單人選項文字", LocalText(option, "soloText") == text ? "" : LocalText(option, "soloText"));
            Append(gate, "選項花費", Nonzero(option, "price"));
            var outcomes = new List<CodexLink>();
            foreach (var branch in OutcomeArms)
            {
                string label = branch.Key == "success" ? (roll ? "判定成功" : random ? "隨機成功" : "選擇後") : branch.Value;
                if (branch.Key == "rare")
                {
                    var probability = new StringBuilder();
                    AppendChance(probability, option, "rareChance", "機率");
                    if (probability.Length > 0) label += " · " + probability.ToString().Trim();
                }
                int alternative = 0;
                if (branch.Key.EndsWith("Alt", StringComparison.Ordinal))
                    foreach (object other in Many(option, branch.Key))
                        AddOutcome(outcomes, other, label + " " + (++alternative), path, depth + 1);
                else AddOutcome(outcomes, Value(option, branch.Key), label, path, depth + 1);
            }
            string effects = string.Join(" · ", outcomes.SelectMany(c => c.Impacts ?? new List<CodexImpact>())
                .Where(i => i.Tone != ImpactTone.Followup).Select(i => i.Text).Distinct().Take(4).ToArray());
            return new CodexLink
            {
                Kind = "選項 " + number, Title = text.Length == 0 ? "未列選項文字" : text, Summary = check + " · " + outcomes.Count + " 個結果",
                Preview = Join(requirements.Length == 0 ? "" : "前置  " + requirements,
                    effects.Length == 0 ? "" : "可能影響  " + effects),
                Detail = gate.ToString().TrimEnd(), Children = outcomes
            };
        }

        private void AddStage(List<CodexLink> cards, object node, string label, HashSet<object> path, int depth)
        {
            if (node == null || depth > 20 || path.Contains(node)) return;
            var children = new List<CodexLink>();
            AddEventOptions(children, node, path, depth);
            string eventId = node.GetType().Name == "EventDef" ? Id(node) : "";
            string text = LocalText(node, "text");
            string title = LocalText(node, "title");
            cards.Add(new CodexLink
            {
                Kind = label, Title = title.Length > 0 ? title : label, Preview = text,
                Detail = Join(EventGates(node), FieldLines(node, "hint", "individual", "combat")), EventId = eventId,
                Children = children
            });
        }

        private void AddOutcome(List<CodexLink> cards, object value, string label, HashSet<object> path, int depth)
        {
            if (value == null || depth > 20 || !path.Add(value)) return;
            var children = new List<CodexLink>();
            AddStage(children, Value(value, "next"), "下一階段", path, depth + 1);
            AddAftermath(children, Value(value, "aftermath"), path, depth + 1);
            foreach (object band in Many(value, "byKarma"))
                AddOutcome(children, Value(band, "outcome"), "業力至少 " + Text(band, "atLeast"), path, depth + 1);
            path.Remove(value);
            var impacts = OutcomeImpacts(value);
            string target = Text(value, "target");
            string story = LocalText(value, "text");
            string solo = LocalText(value, "selfText");
            cards.Add(new CodexLink
            {
                Kind = "結果", Title = label, Inline = true,
                Summary = target.Length > 0 && (impacts.Any(i => i.Tone != ImpactTone.Followup)) ? "作用對象  " + DisplayEnum(target) : null,
                Preview = story,
                Detail = Join(solo.Length == 0 || solo == story ? "" : "執行者看到的文字\n" + solo,
                    impacts.Count == 0 && children.Count == 0 ? "這個結果未列固定的物品或數值變化。" : ""),
                FloorId = Text(value, "gotoLevel"), Impacts = impacts, Children = children
            });
        }

        private void AddAftermath(List<CodexLink> cards, object aftermath, HashSet<object> path, int depth)
        {
            if (aftermath == null) return;
            var outcomes = new List<CodexLink>();
            AddOutcome(outcomes, Value(aftermath, "won"), "戰鬥勝利", path, depth + 1);
            AddOutcome(outcomes, Value(aftermath, "tactic"), "策略解決", path, depth + 1);
            AddOutcome(outcomes, Value(aftermath, "fled"), "撤退", path, depth + 1);
            AddGroup(cards, "戰鬥後續", outcomes);
        }

        private List<CodexImpact> OutcomeImpacts(object value)
        {
            var effects = new List<CodexImpact>();
            AddItems(effects, value, "items", "獲得", ImpactTone.Gain);
            AddItems(effects, value, "randomItem", "隨機獎勵池", ImpactTone.Gain);
            AddItems(effects, value, "loseItems", "失去", ImpactTone.Loss);
            AddItems(effects, value, "payItems", "支付", ImpactTone.Loss);
            AddImpact(effects, ImpactTone.Loss, "移除所有指定物品", DescribeValues(value, "removeAll"));
            AddImpact(effects, ImpactTone.Loss, "耐久耗損", DescribeValues(value, "wearEach"));
            AddImpact(effects, ImpactTone.Loss, "隨機失去物品數", Nonzero(value, "loseRandom"));
            if (true.Equals(Value(value, "stripAll"))) AddImpact(effects, ImpactTone.Loss, "全身裝備移除", "是");
            foreach (var delta in OutcomeDeltas) AddDelta(effects, value, delta.Item1, delta.Item2, suffix: delta.Item3);
            foreach (string field in new[] { "addTrait", "actorTrait", "removeTrait", "randomTraits", "setState", "meter" })
                AddImpact(effects, ImpactTone.Change, FieldLabel("Outcome", field), DescribeValues(value, field));
            if (true.Equals(Value(value, "reviveFallen"))) AddImpact(effects, ImpactTone.Change, "倒下角色", "復起");
            if (true.Equals(Value(value, "karmaReset"))) AddImpact(effects, ImpactTone.Change, "業力", "重設");
            if (true.Equals(Value(value, "flatHurt"))) AddImpact(effects, ImpactTone.Change, "傷害型態", "固定傷害");
            string floor = Text(value, "gotoLevel");
            if (floor.Length > 0) AddImpact(effects, ImpactTone.Followup, "前往樓層", FloorName(floor));
            AddImpact(effects, ImpactTone.Followup, "觸發戰鬥", DescribeValues(value, "combat"));
            AddImpact(effects, ImpactTone.Followup, "取得情報", DescribeValues(value, "learn"));
            AddImpact(effects, ImpactTone.Followup, "前往道路", DescribeValues(value, "road"));
            if (Value(value, "next") != null) AddImpact(effects, ImpactTone.Followup, "開啟後續階段", "下方可展開");
            foreach (var field in Fields(value.GetType()))
                if (!ListedOutcomeFields.Contains(field.Name))
                    AddImpact(effects, ImpactTone.Change, FieldLabel("Outcome", field.Name), DescribeValues(value, field.Name));
            return effects;
        }

        private static readonly Tuple<string, string, string>[] OutcomeDeltas =
        {
            Tuple.Create("hp", "生命值", ""), Tuple.Create("sanity", "理智", ""),
            Tuple.Create("hpPct", "生命值", "%"), Tuple.Create("sanityPct", "理智", "%"),
            Tuple.Create("food", "飢餓值", ""), Tuple.Create("water", "口渴值", ""),
            Tuple.Create("coins", "金幣", ""), Tuple.Create("shards", "記憶碎片", ""),
            Tuple.Create("xp", "經驗值", ""), Tuple.Create("karma", "業力", ""),
            Tuple.Create("progress", "探索進度", "")
        };
        private static readonly HashSet<string> ListedOutcomeFields = new HashSet<string>(OutcomeDeltas.Select(delta => delta.Item1).Concat(new[]
        {
            "text", "selfText", "target", "items", "randomItem", "loseItems", "payItems", "removeAll", "wearEach", "loseRandom", "stripAll",
            "addTrait", "actorTrait", "removeTrait", "randomTraits", "setState", "meter", "reviveFallen", "karmaReset",
            "flatHurt", "gotoLevel", "combat", "learn", "road", "next", "aftermath", "byKarma", "music"
        }), StringComparer.Ordinal);

        private void AddDelta(List<CodexImpact> effects, object source, string field, string label, bool negative = false, string suffix = "")
        {
            object raw = Value(source, field);
            if (raw == null) return;
            int change = Convert.ToInt32(raw, CultureInfo.InvariantCulture);
            if (negative) change = -change;
            if (change == 0) return;
            var tone = field == "karma" ? ImpactTone.Change : change < 0 ? ImpactTone.Loss : ImpactTone.Gain;
            AddImpact(effects, tone, label, change.ToString("+0;-0", CultureInfo.InvariantCulture) + suffix);
        }

        private void AddItems(List<CodexImpact> impacts, object value, string field, string label, ImpactTone tone)
        {
            AddImpact(impacts, tone, label, string.Join("、", Strings(value, field).Select(ItemNameWithCount).ToArray()));
        }

        private string ItemNameWithCount(string item)
        {
            int split = item.IndexOf('*');
            return split > 0 ? Reference(item.Substring(0, split)) + " × " + item.Substring(split + 1) : Reference(item);
        }

        private string DescribeValues(object value, string field)
        {
            var item = Value(value, field);
            if (item == null) return "";
            if (item is bool) return (bool)item ? "是" : "";
            if (item is string) return Reference((string)item);
            if (item is System.Collections.IEnumerable)
                return string.Join("、", Many(value, field).Select(x => Reference(Convert.ToString(x, CultureInfo.InvariantCulture))).ToArray());
            if (item is int || item is float || item is double)
                return Convert.ToDouble(item, CultureInfo.InvariantCulture) == 0 ? "" : DisplayScalar(item, field, false);
            return "";
        }

        private string FieldLines(object data, params string[] fields)
        {
            var builder = new StringBuilder();
            foreach (string field in fields) Append(builder, FieldLabel(data.GetType().Name, field), DescribeValues(data, field));
            return builder.ToString().TrimEnd();
        }

        private static string DisplayEnum(string value)
        {
            string label;
            return ScalarLabels.TryGetValue(value, out label) ? label : value;
        }

        private static void AddImpact(List<CodexImpact> list, ImpactTone tone, string label, string value)
        {
            if (!string.IsNullOrWhiteSpace(value)) list.Add(new CodexImpact { Tone = tone, Text = label + "  " + value });
        }

        private static void AddInline(List<CodexLink> list, string label, string text)
        {
            if (!string.IsNullOrWhiteSpace(text))
                list.Add(new CodexLink { Title = label, Preview = text, Inline = true });
        }
    }
}
