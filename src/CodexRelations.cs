using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;

namespace HulinCodex
{
    internal sealed class CodexLink
    {
        public string Title, Summary, Detail, FloorId, EventId, EncounterId, ItemId, QuestId;
        public string Kind, Preview;
        public List<CodexLink> Children;
        public List<CodexImpact> Impacts;
        public bool Inline, CompactImpacts, StatsAsRows;
        public List<CombatStat> Stats;
    }

    internal sealed partial class CodexIndex
    {
        private sealed class EventSource
        {
            public object Definition, Quest;
            public string Id, Title, Category;
            public string[] Floors, PackOwners;
        }

        private sealed class Trace
        {
            public EventSource Source;
            public string Path, Target, Known, Outcome, Destination;
            public string[] Rewards, RandomRewards, Characters, Prerequisites;
        }

        private sealed class FanRow
        {
            public string First, Second, Quest;
        }

        private object Value(object instance, string key)
        {
            if (instance == null) return null;
            var field = Array.Find(Fields(instance.GetType()), f => f.Name == key);
            return field == null ? null : field.GetValue(instance);
        }

        private IEnumerable<object> Many(object instance, string key)
        {
            var collection = Value(instance, key) as IEnumerable;
            return collection == null || collection is string ? Enumerable.Empty<object>() : collection.Cast<object>().Where(x => x != null);
        }

        private IEnumerable<string> Strings(object instance, string key)
        {
            return Many(instance, key).OfType<string>().Where(x => !string.IsNullOrWhiteSpace(x));
        }

        private string LocalText(object instance, params string[] keys)
        {
            return instance == null ? "" : Local(Text(instance, keys));
        }

        private Entry Find(string category, string id)
        {
            Entry entry;
            return !string.IsNullOrEmpty(id) && entries.TryGetValue(category + "\n" + id, out entry) ? entry : null;
        }

        private static string Short(string value, int limit)
        {
            var compact = string.Join(" ", value.Split(new[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries));
            return compact.Length <= limit ? compact : compact.Substring(0, limit) + "…";
        }

        private void AddRelations(Assembly game, List<Tuple<object, string, string>> records)
        {
            var floors = records.Where(r => r.Item1.GetType().Name == "LevelDef" && Id(r.Item1).Length != 0)
                .Select(r => r.Item1).GroupBy(Id, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
            IndexFloorEventSources(records, floors);
            var questByEvent = records.Where(r => r.Item1.GetType().Name == "QuestDef")
                .Select(r => r.Item1).Distinct().Where(q => Value(q, "turnIn") != null)
                .GroupBy(q => Value(q, "turnIn")).ToDictionary(g => g.Key, g => g.First());
            var characterIds = new HashSet<string>(records.Where(r => r.Item1.GetType().Name == "CharacterDef")
                .Select(r => Id(r.Item1)), StringComparer.Ordinal);
            var packOwners = ReadPackOwners(game, characterIds);
            var additionalOrigins = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            foreach (var pair in floors)
            {
                foreach (string field in new[] { "arriveEvent", "heatEvent" })
                {
                    string eventId = Text(pair.Value, field);
                    if (eventId.Length == 0) continue;
                    List<string> list;
                    if (!additionalOrigins.TryGetValue(eventId, out list))
                        additionalOrigins.Add(eventId, list = new List<string>());
                    list.Add(pair.Key);
                }
            }

            var traces = new List<Trace>();
            foreach (var group in records.Where(r => r.Item1.GetType().Name == "EventDef").GroupBy(r => r.Item1))
            {
                var definition = group.Key;
                string id = Id(definition);
                object quest;
                questByEvent.TryGetValue(definition, out quest);
                List<string> extra;
                var origins = group.Select(r => r.Item3).Concat(Strings(definition, "levels"));
                if (additionalOrigins.TryGetValue(id, out extra)) origins = origins.Concat(extra);
                var source = new EventSource
                {
                    Definition = definition, Quest = quest, Id = id, Category = "事件",
                    Title = Short(LocalText(definition, "title", "path", "sign", "text", "id"), 86),
                    Floors = origins.Where(f => f.Length != 0).Distinct(StringComparer.Ordinal).ToArray(),
                    PackOwners = packOwners[definition].Distinct(StringComparer.Ordinal).ToArray()
                };
                WalkEvent(source, definition, "", new string[0], new string[0], traces, new HashSet<object>(), 0);
            }
            foreach (var group in records.Where(r => r.Item1.GetType().Name == "EncounterDef").GroupBy(r => r.Item1))
            {
                var source = new EventSource
                {
                    Definition = group.Key, Id = Id(group.Key), Category = "遭遇", PackOwners = new string[0],
                    Title = Short(LocalText(group.Key, "path", "sign", "text", "id"), 86),
                    Floors = group.Select(r => r.Item3).Where(x => x.Length != 0).Distinct().ToArray()
                };
                WalkAftermath(source, Value(group.Key, "aftermath"), "", new string[0], new string[0], traces, new HashSet<object>(), 0);
            }
            AddFloorRoutes(floors, traces);
            AddPersonalQuests(game, records, traces);
        }

        private ILookup<object, string> ReadPackOwners(Assembly game, HashSet<string> characterIds)
        {
            var pairs = new List<Tuple<object, string>>();
            var packType = game.GetType("Backrooms.ContentPacks");
            var field = packType == null ? null : packType.GetField("packs", Static);
            try
            {
                var packs = field == null ? null : field.GetValue(null) as IDictionary;
                if (packs != null)
                    foreach (DictionaryEntry pack in packs)
                    {
                        string owner = pack.Key as string;
                        if (owner == null || !characterIds.Contains(owner)) continue;
                        pairs.AddRange(Many(pack.Value, "events").Select(e => Tuple.Create(e, owner)));
                    }
            }
            catch (Exception e) { missing.Add("ContentPacks.packs · " + e.GetBaseException().Message); }
            return pairs.ToLookup(p => p.Item1, p => p.Item2);
        }

        private void AddFloorRoutes(Dictionary<string, object> floors, List<Trace> traces)
        {
            var routes = new HashSet<string>(StringComparer.Ordinal);
            foreach (var pair in floors)
            {
                foreach (var exit in Many(pair.Value, "exits"))
                {
                    string target = Text(exit, "toLevel");
                    var info = new StringBuilder();
                    Append(info, "出口", LocalText(exit, "text"));
                    Append(info, "線索", LocalText(exit, "clue"));
                    Append(info, "抵達時", LocalText(exit, "arriveText"));
                    Append(info, "出口前置", DescribeKnown(Text(exit, "requiresKnown")));
                    Append(info, "相關物品", Reference(Text(exit, "useItem")));
                    Append(info, "抽選權重", Text(exit, "weight"));
                    if (true.Equals(Value(exit, "rare"))) info.AppendLine("稀有出口");
                    AddRoute(routes, pair.Key, target, null, "一般出口", info.ToString().TrimEnd());
                }
                foreach (var road in Many(pair.Value, "roads"))
                {
                    string info = Join(LocalText(road, "name"), Text(road, "miles") + " " + LocalText(road, "unit"),
                        LocalText(road, "arriveText"));
                    AddRoute(routes, pair.Key, Text(road, "toLevel"), null, "道路", info);
                }
                AddRoute(routes, pair.Key, Text(pair.Value, "wipeTravel"), null, "團滅時轉移",
                    LocalText(pair.Value, "wipeTravelText"));
            }
            foreach (var trace in traces.Where(t => t.Destination.Length != 0))
            {
                foreach (string origin in trace.Source.Floors.DefaultIfEmpty(""))
                    AddRoute(routes, origin, trace.Destination, trace.Source, trace.Target, TraceDetail(trace));
            }
        }

        private void AddRoute(HashSet<string> seen, string from, string to, EventSource source, string method, string detail)
        {
            if (string.IsNullOrEmpty(to)) return;
            var outgoing = Find("樓層", from);
            var incoming = Find("樓層", to);
            if (outgoing == null && incoming == null) return;
            string sourceTitle = source == null ? "" : source.Title;
            string eventId = source == null || source.Category != "事件" ? null : source.Id;
            string key = string.Join("\n", new[] { from, to, eventId, sourceTitle, method, detail });
            if (!seen.Add(key)) return;
            string summary = string.IsNullOrEmpty(sourceTitle) ? method : sourceTitle + "  ·  " + method;
            if (outgoing != null)
            {
                if (outgoing.Outbound == null) outgoing.Outbound = new List<CodexLink>();
                outgoing.Outbound.Add(new CodexLink { Title = FloorName(to), Summary = summary, Detail = detail, FloorId = to, EventId = eventId,
                    Kind = source == null ? "路線" : source.Category });
                outgoing.Search += "\n" + FloorName(to) + "\n" + summary;
            }
            if (incoming != null)
            {
                if (incoming.Inbound == null) incoming.Inbound = new List<CodexLink>();
                incoming.Inbound.Add(new CodexLink { Title = FloorName(from), Summary = summary, Detail = detail, FloorId = from, EventId = eventId,
                    Kind = source == null ? "路線" : source.Category });
                incoming.Search += "\n" + FloorName(from) + "\n" + summary;
            }
        }

        private string FloorName(string id)
        {
            if (string.IsNullOrEmpty(id)) return "觸發樓層未明列";
            var entry = Find("樓層", id);
            return entry == null ? id : entry.Title + "  [" + id + "]";
        }

        private void WalkEvent(EventSource source, object node, string path, string[] who, string[] prerequisites,
            List<Trace> traces, HashSet<object> active, int depth)
        {
            if (node == null || depth > 20 || !active.Add(node)) return;
            var characters = Plus(who, Text(node, "character"));
            var known = Plus(prerequisites, Text(node, "requiresKnown"));
            string gates = EventGates(node);
            string narrative = depth == 0 ? "" : LocalText(node, "text");
            string step = Join(path, narrative, gates);
            foreach (object option in Many(node, "options"))
                WalkOption(source, option, step, characters, known, traces, active, depth + 1);
            foreach (object branch in Many(node, "branches").Concat(Many(node, "stages")))
                WalkEvent(source, branch, step, characters, known, traces, active, depth + 1);
            WalkEvent(source, Value(node, "stage"), step, characters, known, traces, active, depth + 1);
            WalkEvent(source, Value(node, "again"), step, characters, known, traces, active, depth + 1);
            WalkAftermath(source, Value(node, "aftermath"), step, characters, known, traces, active, depth + 1);
            active.Remove(node);
        }

        private void WalkOption(EventSource source, object option, string path, string[] who, string[] prerequisites,
            List<Trace> traces, HashSet<object> active, int depth)
        {
            object requirement = Value(option, "requirement");
            var characters = Plus(who, requirement == null ? "" : Text(requirement, "character"));
            var known = Plus(prerequisites, requirement == null ? "" : Text(requirement, "known"));
            var line = new StringBuilder();
            Append(line, "選擇", LocalText(option, "text", "soloText"));
            Append(line, "提示", LocalText(option, "hint"));
            string mode = Text(option, "mode");
            if (mode.Length != 0 && mode != "None")
            {
                string modeLabel, attrLabel;
                string attr = Text(option, "attr");
                Append(line, "擲骰判定", (ScalarLabels.TryGetValue(mode, out modeLabel) ? modeLabel : mode)
                    + " · " + (ScalarLabels.TryGetValue(attr, out attrLabel) ? attrLabel : attr)
                    + " · DC " + Text(option, "dc") + (true.Equals(Value(option, "flatDc")) ? "（固定）" : ""));
            }
            AppendChance(line, option, "chance", "隨機判定");
            Append(line, "花費", Nonzero(option, "price"));
            if (true.Equals(Value(option, "partyOnly"))) line.AppendLine("限隊伍");
            if (true.Equals(Value(option, "pair"))) line.AppendLine("需搭檔");
            if (true.Equals(Value(option, "reflex"))) line.AppendLine("有反應判定");
            if (requirement != null) Append(line, "前置", DescribeRequirement(requirement));
            string step = Join(path, line.ToString().TrimEnd());
            foreach (var arm in OutcomeArms)
            {
                string branch = arm.Value;
                if (arm.Key == "rare")
                {
                    var rare = new StringBuilder();
                    AppendChance(rare, option, "rareChance", "稀有機率");
                    if (rare.Length > 0) branch += " · " + rare.ToString().Trim();
                }
                var result = Value(option, arm.Key);
                if (result is IEnumerable)
                {
                    int index = 0;
                    foreach (object candidate in Many(option, arm.Key))
                        WalkOutcome(source, candidate, step, branch + " " + (++index), characters, known, traces, active, depth + 1);
                }
                else WalkOutcome(source, result, step, branch, characters, known, traces, active, depth + 1);
            }
        }

        private static readonly Dictionary<string, string> OutcomeArms = ParseLabels(
            "success=成功／直接結果|failure=失敗|successAlt=其他成功結果|failureAlt=其他失敗結果|critical=大成功|fumble=大失敗|rare=稀有結果|goodKarma=正業力分支|badKarma=負業力分支");

        private void WalkOutcome(EventSource source, object result, string path, string branch, string[] who, string[] prerequisites,
            List<Trace> traces, HashSet<object> active, int depth)
        {
            if (result == null || depth > 20 || !active.Add(result)) return;
            string target = Text(result, "gotoLevel");
            var rewards = Strings(result, "items").ToArray();
            var random = Strings(result, "randomItem").ToArray();
            string flag = Text(result, "learn");
            string text = Join(LocalText(result, "text"), LocalText(result, "selfText"));
            if (target.Length != 0 || rewards.Length != 0 || random.Length != 0 || flag.Length != 0)
                traces.Add(new Trace
                {
                    Source = source, Path = path, Target = branch, Known = flag, Outcome = text,
                    Destination = target, Rewards = rewards, RandomRewards = random, Characters = who, Prerequisites = prerequisites
                });
            string step = Join(path, "分支 " + branch, text);
            string combat = Text(result, "combat");
            if (combat.Length != 0) step = Join(step, "戰鬥  " + Reference(combat));
            WalkEvent(source, Value(result, "next"), step, who, prerequisites, traces, active, depth + 1);
            WalkAftermath(source, Value(result, "aftermath"), step, who, prerequisites, traces, active, depth + 1);
            foreach (var band in Many(result, "byKarma"))
                WalkOutcome(source, Value(band, "outcome"), step, "業力至少 " + Text(band, "atLeast"),
                    who, prerequisites, traces, active, depth + 1);
            active.Remove(result);
        }

        private void WalkAftermath(EventSource source, object aftermath, string path, string[] who, string[] prerequisites,
            List<Trace> traces, HashSet<object> active, int depth)
        {
            if (aftermath == null) return;
            foreach (var arm in new[] { Tuple.Create("won", "戰鬥勝利"), Tuple.Create("tactic", "策略解決"), Tuple.Create("fled", "成功撤退") })
                WalkOutcome(source, Value(aftermath, arm.Item1), path, arm.Item2, who, prerequisites, traces, active, depth + 1);
        }

        private string EventGates(object node)
        {
            var gates = new StringBuilder();
            Append(gates, "觸發角色", Reference(Text(node, "character")));
            Append(gates, "同行角色", Reference(Text(node, "with")));
            Append(gates, "前置條件", DescribeKnown(Text(node, "requiresKnown")));
            Append(gates, "必須持有", Reference(Text(node, "requiresItem")));
            Append(gates, "不能持有", Reference(Text(node, "lacksItem")));
            Append(gates, "業力條件", Nonzero(node, "karma"));
            Append(gates, "限定時段", LocalText(node, "seasonal"));
            AppendChance(gates, node, "seasonalChance", "限定時段機率");
            return gates.ToString().TrimEnd();
        }

        private string DescribeRequirement(object requirement)
        {
            var checks = new List<string>();
            foreach (string field in new[] { "character", "trait", "item", "altItem", "known" })
            {
                string value = Text(requirement, field);
                if (value.Length != 0) checks.Add(field == "known" ? DescribeKnown(value) : FieldLabel("Requirement", field) + " " + Reference(value));
            }
            string threshold = Text(requirement, "value");
            if (threshold.Length != 0 && (threshold != "0" || true.Equals(Value(requirement, "atMost"))))
            {
                string attr = Text(requirement, "attr");
                string label;
                checks.Add((ScalarLabels.TryGetValue(attr, out label) ? label : attr)
                    + (true.Equals(Value(requirement, "atMost")) ? " ≤ " : " ≥ ") + threshold);
            }
            foreach (string field in new[] { "count", "karma", "hungry" })
            {
                string number = Nonzero(requirement, field);
                if (number.Length != 0) checks.Add(field == "hungry" ? "飢餓值 ≤ " + number : FieldLabel("Requirement", field) + " " + number);
            }
            foreach (string field in new[] { "consumeItem", "light", "loaded", "hearing" })
                if (true.Equals(Value(requirement, field))) checks.Add(FieldLabel("Requirement", field));
            return string.Join("；", checks.ToArray());
        }

        private void AddPersonalQuests(Assembly game, List<Tuple<object, string, string>> records, List<Trace> traces)
        {
            var characters = records.Where(r => r.Item1.GetType().Name == "CharacterDef").Select(r => r.Item1)
                .Where(x => Id(x).Length != 0).GroupBy(Id).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
            var items = records.Where(r => r.Item1.GetType().Name == "ItemDef").Select(r => r.Item1)
                .Where(x => Id(x).Length != 0).GroupBy(Id).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
            var byItemName = items.Values.GroupBy(x => Normalize(Text(x, "name"))).ToDictionary(g => g.Key, g => g.ToArray());
            var second = new HashSet<string>(StringComparer.Ordinal);
            try
            {
                var type = game.GetType("Backrooms.SecondItems");
                var method = type == null ? null : type.GetMethod("Ids", Static, null, Type.EmptyTypes, null);
                var ids = method == null ? null : method.Invoke(null, null) as IEnumerable<string>;
                if (ids != null) second.UnionWith(ids);
            }
            catch (Exception e) { missing.Add("SecondItems.Ids · " + e.GetBaseException().Message); }
            var personal = new HashSet<string>(items.Where(x => true.Equals(Value(x.Value, "personal"))).Select(x => x.Key), StringComparer.Ordinal);
            personal.UnionWith(second);
            var fan = ReadFanNames();
            var earn = traces.SelectMany(t => t.Rewards.Concat(t.RandomRewards).Select(id => id.Split('*')[0])
                .Distinct().Select(id => Tuple.Create(id, t))).Where(x => personal.Contains(x.Item1) || items.ContainsKey(x.Item1))
                .ToLookup(x => x.Item1, x => x.Item2, StringComparer.Ordinal);
            var flags = traces.Where(t => t.Known.Length != 0).ToLookup(t => t.Known, StringComparer.Ordinal);
            var quests = records.Where(r => r.Item1.GetType().Name == "QuestDef")
                .Select(r => r.Item1).Where(x => Id(x).Length != 0).GroupBy(Id).Select(g => g.First()).ToArray();
            var byQuestTitle = quests.ToLookup(x => Normalize(Text(x, "title")), StringComparer.Ordinal);
            var byGiver = quests.ToLookup(x => Normalize(Text(x, "giver")), StringComparer.Ordinal);
            var possible = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
            foreach (string item in personal)
            {
                object data;
                if (!items.TryGetValue(item, out data)) continue;
                foreach (string owner in Strings(data, "worksFor").Concat(earn[item].SelectMany(t =>
                    t.Characters.Length != 0 ? t.Characters : t.Source.PackOwners)).Distinct())
                {
                    if (!characters.ContainsKey(owner)) continue;
                    HashSet<string> list;
                    if (!possible.TryGetValue(owner, out list)) possible.Add(owner, list = new HashSet<string>(StringComparer.Ordinal));
                    list.Add(item);
                }
            }
            foreach (var pair in characters)
            {
                string id = pair.Key;
                string name = LocalText(pair.Value, "name", "id");
                FanRow guide;
                if (!fan.TryGetValue(Normalize(Text(pair.Value, "name")), out guide))
                    fan.TryGetValue(Normalize(name), out guide);
                var starts = new HashSet<string>(Strings(pair.Value, "startItems"), StringComparer.Ordinal);
                HashSet<string> candidates;
                if (!possible.TryGetValue(id, out candidates)) candidates = new HashSet<string>(StringComparer.Ordinal);
                candidates.UnionWith(starts.Where(personal.Contains));
                var firstMatched = ResolveFanItem(guide == null ? null : guide.First, byItemName, candidates, second, false);
                var secondMatched = ResolveFanItem(guide == null ? null : guide.Second, byItemName, candidates, second, true);
                var links = new List<CodexLink>();
                var guildQuests = (guide == null || string.IsNullOrWhiteSpace(guide.Quest)
                    ? byGiver[Normalize(Text(pair.Value, "name"))].Where(q => Strings(q, "stepGoals").Any())
                    : byQuestTitle[Normalize(guide.Quest)]).ToArray();
                var linkedQuests = new HashSet<string>(StringComparer.Ordinal);
                foreach (string candidate in candidates.OrderBy(x => x == firstMatched ? 0 : x == secondMatched ? 1 : second.Contains(x) ? 3 : 2)
                    .ThenBy(x => Reference(x), StringComparer.CurrentCulture))
                {
                    if (!items.ContainsKey(candidate)) continue;
                    bool isSecond = second.Contains(candidate) || candidate == secondMatched;
                    string slot = isSecond ? "專屬物品 2" : candidate == firstMatched
                        ? "專屬物品 1" : starts.Contains(candidate) ? "初始專屬物品" : "其他專屬物品";
                    if (!isSecond && firstMatched == null && starts.Contains(candidate) && starts.Count(personal.Contains) == 1)
                        slot = "專屬物品 1";
                    if (isSecond && !second.Contains(candidate)) slot += "（玩家表標示）";
                    string itemTitle = Reference(candidate);
                    var sourcesForItem = earn[candidate].Where(t => t.Characters.Length != 0 ? t.Characters.Contains(id)
                        : t.Source.PackOwners.Length == 0 || t.Source.PackOwners.Contains(id)).ToList();
                    var introduction = new StringBuilder();
                    if (starts.Contains(candidate)) introduction.AppendLine("角色初始物品。");
                    else if (candidate != firstMatched && candidate != secondMatched
                        && !Strings(items[candidate], "worksFor").Contains(id))
                        introduction.AppendLine("依獎勵事件的角色條件關聯。");
                    if (guide != null && isSecond && (candidate == secondMatched || Normalize(Text(items[candidate], "name")) == Normalize(guide.Second)))
                        Append(introduction, "玩家表任務", guide.Quest);
                    bool linkedByGuide = guide != null && candidate == secondMatched && guildQuests.Length == 1;
                    if (sourcesForItem.Count == 0 && !starts.Contains(candidate))
                        introduction.AppendLine(linkedByGuide
                            ? "玩家表將此物品對應到下方的遊戲任務。實際發放分支尚待確認。"
                            : "本次載入的資料未找到明列授予物品的事件。");
                    var itemCard = new CodexLink
                    {
                        Kind = "物品", Title = itemTitle, Summary = slot + (sourcesForItem.Count > 0
                            ? "  ·  " + sourcesForItem.Count + " 條取得分支"
                            : starts.Contains(candidate) ? "  ·  初始持有" : linkedByGuide ? "  ·  有對應任務" : "  ·  未對上取得事件"),
                        Preview = Short(LocalText(items[candidate], "description"), 152),
                        Detail = introduction.ToString().TrimEnd(), ItemId = candidate,
                        QuestId = linkedByGuide ? Id(guildQuests[0]) : null,
                        Children = new List<CodexLink>()
                    };
                    links.Add(itemCard);
                    if (linkedByGuide && linkedQuests.Add(Id(guildQuests[0])))
                        itemCard.Children.Add(QuestGuide(guildQuests[0], true));
                    var knownBranches = new HashSet<string>();
                    foreach (var trace in sourcesForItem)
                    {
                        string origin = string.Join("、", trace.Source.Floors.DefaultIfEmpty("").Select(FloorName).ToArray());
                        string detail = TraceDetail(trace);
                        if (!knownBranches.Add(trace.Source.Id + "\n" + origin + "\n" + detail)) continue;
                        var extra = new StringBuilder(detail);
                        foreach (string flag in trace.Prerequisites.Distinct())
                        {
                            var prior = flags[flag].Select(t => t.Source.Title + " [" + t.Source.Id + "] · " +
                                string.Join("、", t.Source.Floors.DefaultIfEmpty("").Select(FloorName).ToArray())).Distinct().ToArray();
                            if (prior.Length > 0) extra.Append("\n情報「").Append(flag).Append("」可由 ").Append(string.Join("；", prior));
                        }
                        string fromQuest = trace.Source.Quest == null ? "" : Id(trace.Source.Quest);
                        bool random = trace.RandomRewards.Any(x => x.Split('*')[0] == candidate);
                        string option = trace.Path.Split('\n').LastOrDefault(x => x.StartsWith("選擇  ", StringComparison.Ordinal));
                        itemCard.Children.Add(new CodexLink { Kind = trace.Source.Category,
                            Title = trace.Source.Title + (random ? " · 隨機獎勵" : ""),
                            Summary = origin + "  ·  " + trace.Target + (option == null ? "" : "  ·  " + Short(option.Substring(4), 55)),
                            Detail = extra.ToString(), FloorId = trace.Source.Floors.FirstOrDefault(),
                            EventId = trace.Source.Category == "事件" ? trace.Source.Id : null, QuestId = fromQuest });
                    }
                }
                foreach (object quest in guildQuests)
                    if (linkedQuests.Add(Id(quest))) links.Add(QuestGuide(quest, guide != null && !string.IsNullOrWhiteSpace(guide.Quest)));
                if (guide != null)
                {
                    if (firstMatched == null && !string.IsNullOrEmpty(guide.First)) links.Add(FanOnly("專屬物品 1", guide.First, ""));
                    if (secondMatched == null && !string.IsNullOrEmpty(guide.Second)) links.Add(FanOnly("專屬物品 2", guide.Second, guide.Quest));
                    if (string.IsNullOrEmpty(guide.Second) && !string.IsNullOrEmpty(guide.Quest))
                        links.Add(FanOnly("專屬物品 2 任務線索", guide.Quest, ""));
                }
                string summary = links.Count > 0
                    ? "選擇物品或事件，展開取得方式、前置條件、判定與文本。"
                    : "目前索引中沒有足夠證據對應這個角色的專屬物品。";
                var row = new Entry
                {
                    Category = PersonalQuests, Id = id, Title = name, Detail = summary, Context = "", QuestItems = links,
                    Search = string.Join("\n", new[] { PersonalQuests, id, name, Text(pair.Value, "name"),
                        string.Join("\n", links.Select(SearchLink).ToArray()) })
                };
                entries.Add(PersonalQuests + "\n" + id, row);
            }
        }

        private static string SearchLink(CodexLink link)
        {
            return Join(link.Title, link.Summary, link.Detail, link.Preview,
                link.Children == null ? "" : string.Join("\n", link.Children.Select(SearchLink).ToArray()));
        }

        private CodexLink QuestGuide(object quest, bool fanMatch)
        {
            string id = Id(quest);
            string floor = Text(quest, "giverLevel");
            var detail = new StringBuilder();
            AppendQuest(detail, quest);
            string summary = fanMatch ? "遊戲任務資料 · 玩家表名稱對應" : "遊戲任務資料 · 由此角色發布";
            if (floor.Length != 0) summary += " · " + FloorName(floor);
            return new CodexLink
            {
                Kind = "任務", Title = LocalText(quest, "title", "id"),
                Summary = summary, Detail = detail.ToString().TrimEnd(), QuestId = id, FloorId = floor
            };
        }

        private static CodexLink FanOnly(string category, string name, string quest)
        {
            return new CodexLink { Kind = "玩家線索", Title = name, Summary = category + "  ·  尚未對上遊戲 ID", Detail = quest };
        }

        private static string ResolveFanItem(string label, Dictionary<string, object[]> byName,
            HashSet<string> candidates, HashSet<string> second, bool expectedSecond)
        {
            if (string.IsNullOrWhiteSpace(label)) return null;
            object[] matches;
            if (!byName.TryGetValue(Normalize(label), out matches)) return null;
            var ids = matches.Select(x => x.GetType().GetField("id").GetValue(x) as string).Where(x => x != null).Distinct().ToArray();
            var explicitMatches = ids.Where(candidates.Contains).ToArray();
            var selected = explicitMatches.Length == 1 ? explicitMatches : ids.Where(x => second.Contains(x) == expectedSecond).ToArray();
            if (selected.Length != 1) return null;
            candidates.Add(selected[0]);
            return selected[0];
        }

        private static Dictionary<string, FanRow> ReadFanNames()
        {
            var rows = new Dictionary<string, FanRow>(StringComparer.Ordinal);
            using (var stream = typeof(CodexIndex).Assembly.GetManifestResourceStream("HulinCodex.FanQuestNames"))
            {
                if (stream == null) return rows;
                using (var reader = new StreamReader(stream, Encoding.UTF8))
                {
                    string line;
                    while ((line = reader.ReadLine()) != null)
                    {
                        var parts = line.Split('\t');
                        if (parts.Length == 4)
                            rows[Normalize(parts[0])] = new FanRow { First = parts[1], Second = parts[2], Quest = parts[3] };
                    }
                }
            }
            return rows;
        }

        private string TraceDetail(Trace trace)
        {
            var builder = new StringBuilder();
            var quest = trace.Source.Quest;
            if (quest != null) AppendQuest(builder, quest);
            Append(builder, "事件文本", LocalText(trace.Source.Definition, "text"));
            if (trace.Path.Length != 0) builder.AppendLine(trace.Path);
            Append(builder, "結果分支", trace.Target);
            Append(builder, "結果文本", trace.Outcome);
            Append(builder, "前往", trace.Destination.Length == 0 ? "" : FloorName(trace.Destination));
            Append(builder, "獲得", string.Join("、", trace.Rewards.Select(Reference).ToArray()));
            Append(builder, "隨機獎勵池", string.Join("、", trace.RandomRewards.Select(Reference).ToArray()));
            Append(builder, "取得情報", trace.Known);
            return builder.ToString().TrimEnd();
        }

        private void AppendQuest(StringBuilder builder, object quest)
        {
            Append(builder, "任務", LocalText(quest, "title", "id"));
            Append(builder, "發布人", Reference(Text(quest, "giver")));
            string floor = Text(quest, "giverLevel");
            if (floor.Length != 0) Append(builder, "發布樓層", FloorName(floor));
            Append(builder, "任務發布", LocalText(quest, "offer"));
            Append(builder, "目標", LocalText(quest, "goal"));
            int stepNumber = 0;
            foreach (string step in Strings(quest, "stepGoals")) Append(builder, "步驟 " + (++stepNumber), Local(step));
            Append(builder, "回報", LocalText(quest, "returnText"));
        }

        private static string Normalize(string text)
        {
            return new string((text ?? "").Normalize(NormalizationForm.FormKC).Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
        }

        private static string[] Plus(string[] previous, string value)
        {
            return string.IsNullOrEmpty(value) || previous.Contains(value) ? previous : previous.Concat(new[] { value }).ToArray();
        }

        private string Nonzero(object instance, string field)
        {
            string value = Text(instance, field);
            return value == "0" ? "" : value;
        }

        private void AppendChance(StringBuilder output, object instance, string field, string label)
        {
            var value = Value(instance, field);
            if (value != null && Convert.ToDouble(value) > 0) Append(output, label, DisplayScalar(value, field, false));
        }

        private static void Append(StringBuilder output, string label, string value)
        {
            if (!string.IsNullOrWhiteSpace(value)) output.Append(label).Append("  ").AppendLine(value);
        }

        private static string Join(params string[] parts)
        {
            return string.Join("\n", parts.Where(p => !string.IsNullOrWhiteSpace(p)).ToArray());
        }
    }
}
