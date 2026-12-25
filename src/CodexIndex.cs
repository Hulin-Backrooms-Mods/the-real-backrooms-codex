using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text;

namespace HulinCodex
{
    internal sealed class Entry
    {
        public string Category, Id, Title, Detail, Search, Context;
        public string RawDetail, ItemGroup, ItemKind;
        public List<CodexLink> Inbound, Outbound, QuestItems;
    }

    internal sealed partial class CodexIndex
    {
        internal const string PersonalQuests = "角色專屬物品任務";
        internal static readonly string[] Categories = {
            "全部", "角色", PersonalQuests, "敵人", "樓層", "事件", "遭遇", "物品", "合成", "技能", "特質",
            "屬性", "天賦", "任務", "商店", "結局", "怪物詞條", "武器詞條", "武器改裝", "其他"
        };

        private static readonly Dictionary<string, string> Kinds = new Dictionary<string, string>
        {
            {"CharacterDef","角色"}, {"EnemyDef","敵人"}, {"LevelDef","樓層"},
            {"EventDef","事件"}, {"EncounterDef","遭遇"}, {"ItemDef","物品"},
            {"RecipeDef","合成"}, {"SkillDef","技能"}, {"TraitDef","特質"},
            {"AttrDef","屬性"}, {"PerkDef","天賦"}, {"QuestDef","任務"},
            {"ShopDef","商店"}, {"EndingDef","結局"}, {"WeaponModDef","武器改裝"},
            {"HolyPlaceDef","樓層"}, {"HolyQuestDef","任務"}, {"HolyDocDef","其他"},
            {"LoadoutDef","其他"}, {"SupplyDef","其他"}, {"EnemyMod","怪物詞條"}, {"WeaponAffixDef","武器詞條"}
        };

        private static readonly Dictionary<string, string> Labels = new Dictionary<string, string>
        {
            {"id","識別碼"}, {"name","名稱"}, {"title","標題"}, {"description","描述"},
            {"text","文字"}, {"intro","樓層介紹"}, {"hp","生命值"}, {"sanity","理智"},
            {"attributes","屬性（力量／敏捷／體質／感知／智力／魅力）"},
            {"attr","屬性"}, {"attrBonus","屬性加成"}, {"damage","傷害"},
            {"armorClass","護甲等級"}, {"hit","命中"}, {"initiative","先攻"},
            {"inputs","材料"}, {"output","成品"}, {"outputCount","成品數量"},
            {"tools","工具"}, {"options","選項"}, {"success","成功結果"},
            {"failure","失敗結果"}, {"requirement","條件"}, {"traits","特質"},
            {"startItems","初始物品"}, {"difficulty","難度"}, {"exits","出口"},
            {"events","事件"}, {"enemies","敵人"}, {"drops","掉落"}, {"price","售價"},
            {"slot","物品類型"}, {"skills","技能"}, {"stepsToExit","離開所需步數"}
        };

        private const BindingFlags Static = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
        private readonly Dictionary<string, Entry> entries = new Dictionary<string, Entry>(StringComparer.Ordinal);
        private readonly Dictionary<string, string> names = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly Dictionary<Type, FieldInfo[]> fieldCache = new Dictionary<Type, FieldInfo[]>();
        private Func<string, string> translate = s => s;
        private readonly List<string> missing = new List<string>();
        public int MissingSources { get { return missing.Count; } }

        public List<Entry> Read(Assembly game, Action<string> warn)
        {
            if (game == null) throw new InvalidOperationException("找不到遊戲資料程序集。");
            var language = game.GetType("Backrooms.Lang");
            var tr = language == null ? null : language.GetMethod("T", Static, null, new[] { typeof(string) }, null);
            if (tr != null) translate = (Func<string, string>)Delegate.CreateDelegate(typeof(Func<string, string>), tr);
            var records = new List<Tuple<object, string, string>>();
            Collect(game, "Items", "All", records);
            Collect(game, "GameContent", "Attributes Traits Skills Characters Drafts LoadoutPool Recipes WeaponMods Levels CommonEvents CharacterEvents FallenEvents Quests Endings WorstFateDef", records);
            Collect(game, "MetaShop", "Perks Supplies RetiredSupplies", records);
            Collect(game, "PlaygroundContent", "Tower Enemies", records);
            Collect(game, "PlaygroundAdvContent", "Enemies Traits", records);
            Collect(game, "SecondItems", "Enemies() Skills()", records);
            Collect(game, "ContentPacks", "LoadedEvents()", records);
            CollectCombatDefinitions(game, records);
            foreach (var pair in records)
            {
                var id = Id(pair.Item1);
                var label = Local(Text(pair.Item1, "name", "title", "path"));
                if (id.Length != 0 && label.Length != 0 && !names.ContainsKey(id))
                    names.Add(id, label);
            }
            foreach (var pair in records) Add(pair.Item1, pair.Item2);
            AddAffixRuleEntries();
            AddRelations(game, records);
            foreach (string source in missing) warn(source);
            return entries.Values.OrderBy(e => e.Title, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(e => e.Id, StringComparer.Ordinal).ToList();
        }

        private void Collect(Assembly game, string typeName, string members, List<Tuple<object, string, string>> records)
        {
            Type type = game.GetType("Backrooms." + typeName);
            foreach (var member in members.Split(' '))
            {
                try
                {
                    if (type == null) throw new MissingMemberException(typeName);
                    object value;
                    if (member.EndsWith("()", StringComparison.Ordinal))
                        value = type.GetMethod(member.Substring(0, member.Length - 2), Static, null, Type.EmptyTypes, null).Invoke(null, null);
                    else
                    {
                        var field = type.GetField(member, Static);
                        value = field != null ? field.GetValue(null) : type.GetProperty(member, Static).GetValue(null, null);
                    }
                    Queue(value, "", "", records);
                }
                catch (Exception ex)
                {
                    missing.Add(typeName + "." + member + " · " + ex.GetBaseException().Message);
                }
            }
        }

        private void Queue(object value, string context, string floor, List<Tuple<object, string, string>> records)
        {
            if (value == null || value is string) return;
            var sequence = value as IEnumerable;
            if (sequence != null)
            {
                foreach (var element in sequence) Queue(element, context, floor, records);
                return;
            }
            string kind;
            if (!Kinds.TryGetValue(value.GetType().Name, out kind)) return;
            records.Add(Tuple.Create(value, context, floor));
            if (kind != "樓層" && kind != "任務") return;
            string parent = Local(Text(value, "title", "name"));
            string childFloor = kind == "樓層" ? Id(value) : Text(value, "giverLevel");
            foreach (FieldInfo field in Fields(value.GetType()))
                if (field.FieldType.Name.EndsWith("Def[]", StringComparison.Ordinal) || field.FieldType.Name == "EventDef")
                    Queue(field.GetValue(value), parent, childFloor, records);
        }

        private void Add(object value, string context)
        {
            string category = Kinds[value.GetType().Name];
            string id = Id(value);
            string original = Text(value, "title", "name", "path", "sign", "description", "text");
            string title = Local(original);
            if (category == "合成")
            {
                string output = Text(value, "output");
                if (output.Length != 0) title = Reference(output);
            }
            if (string.IsNullOrWhiteSpace(title)) title = id.Length > 0 ? id : category;
            string excerpt = title.Split('\n', '\r')[0];
            if (excerpt.Length > 90) excerpt = excerpt.Substring(0, 90) + "…";
            string key = category + "\n" + (id.Length != 0 ? id : context + "\n" + original);
            Entry existing;
            if (entries.TryGetValue(key, out existing))
            {
                if (context.Length != 0 && existing.Context.IndexOf(context, StringComparison.Ordinal) < 0)
                {
                    existing.Context = existing.Context.Length == 0 ? context : existing.Context + "、" + context;
                    existing.Search += "\n" + context;
                }
                return;
            }
            var details = new StringBuilder();
            var raw = new StringBuilder();
            Write(value, details, raw, 0, false);
            var entry = new Entry
            {
                Category = category, Id = id, Title = excerpt, Context = context,
                Detail = details.ToString().TrimEnd(),
                Search = string.Join("\n", new[] { category, id, title, context, details.ToString(), raw.ToString() }),
                RawDetail = null
            };
            if (category == "物品")
            {
                entry.ItemGroup = ItemGroupOf(value);
                entry.ItemKind = ItemKindOf(value);
                entry.Search += "\n" + entry.ItemGroup + "\n" + entry.ItemKind;
            }
            entries.Add(key, entry);
            sources.Add(entry, value);
        }

        private void Write(object value, StringBuilder details, StringBuilder raw, int depth, bool technical)
        {
            if (depth >= 14) { details.AppendLine("…"); return; }
            string pad = new string(' ', depth * 3);
            bool recipe = value.GetType().Name == "RecipeDef";
            foreach (FieldInfo field in DisplayFields(value.GetType(), technical))
            {
                object item = field.GetValue(value);
                if (item == null || item is string && string.IsNullOrWhiteSpace((string)item)) continue;
                var collection = item as ICollection;
                if (collection != null && collection.Count == 0) continue;
                if (!technical && IsDefaultNoise(value, field, item)) continue;
                var label = FieldLabel(value.GetType().Name, field.Name);
                details.Append(pad).Append(technical ? label + "  ·  " + field.Name : label).Append("  ");
                var sequence = item is string ? null : item as IEnumerable;
                if (sequence != null)
                {
                    details.AppendLine();
                    foreach (var part in sequence)
                    {
                        if (part == null) continue;
                        details.Append(pad).Append("   • ");
                        WritePart(part, field.Name, details, raw, depth + 2, recipe, technical);
                    }
                }
                else WritePart(item, field.Name, details, raw, depth + 1, recipe, technical);
            }
        }

        private void WritePart(object value, string field, StringBuilder details, StringBuilder raw, int depth, bool recipe, bool technical)
        {
            var type = value.GetType();
            var str = value as string;
            if (str != null)
            {
                raw.AppendLine(str);
                details.AppendLine(field == "id" ? str : recipe && field == "inputs" ? RecipeInput(str) : Reference(str));
            }
            else if (value is bool) details.AppendLine((bool)value ? "是" : "否");
            else if (type.IsPrimitive || type.IsEnum)
                details.AppendLine(DisplayScalar(value, field, technical));
            else if (field != "turnIn" && Kinds.ContainsKey(type.Name) && Id(value).Length != 0)
                details.AppendLine(Local(Text(value, "title", "name")) + "  [" + Id(value) + "]");
            else
            {
                details.AppendLine();
                Write(value, details, raw, depth, technical);
            }
        }

        private string RecipeInput(string input)
        {
            int split = input.IndexOf('*');
            int count = 1;
            int parsed;
            if (split > 0 && int.TryParse(input.Substring(split + 1), out parsed)) count = Math.Max(1, parsed);
            string[] alternatives = (split > 0 ? input.Substring(0, split) : input).Split('|');
            string label = string.Join(" 或 ", alternatives.Select(Reference).ToArray());
            return alternatives.Length > 1 ? "任一項（" + label + "）× " + count : label + " × " + count;
        }

        private readonly Dictionary<Entry, object> sources = new Dictionary<Entry, object>();

        internal string Technical(Entry entry)
        {
            if (entry.RawDetail != null) return entry.RawDetail;
            object value;
            if (!sources.TryGetValue(entry, out value)) return entry.RawDetail = entry.Detail;
            var text = new StringBuilder();
            Write(value, text, new StringBuilder(), 0, true);
            return entry.RawDetail = text.ToString().TrimEnd();
        }

        private string Reference(string text)
        {
            string localized;
            return names.TryGetValue(text, out localized) && localized != text
                ? localized + "  [" + text + "]" : Local(text);
        }

        private string Local(string text)
        {
            string result = text.Length == 0 ? text : translate(text);
            return string.IsNullOrEmpty(result) ? text : result;
        }

        private FieldInfo[] Fields(Type type)
        {
            FieldInfo[] fields;
            if (!fieldCache.TryGetValue(type, out fields))
                fieldCache.Add(type, fields = type.GetFields(BindingFlags.Public | BindingFlags.Instance));
            return fields;
        }

        private string Id(object instance)
        {
            if (instance.GetType().Name == "EnemyMod")
            {
                var key = Text(instance, "kind");
                return key.Length == 0 ? "mod:" + Text(instance, "name") : key;
            }
            return Text(instance, "id", "enemyId", "itemId", "attr", "item");
        }

        private string Text(object instance, params string[] keys)
        {
            var fields = Fields(instance.GetType());
            foreach (string key in keys)
            {
                var field = Array.Find(fields, f => f.Name == key);
                if (field == null) continue;
                var value = Convert.ToString(field.GetValue(instance), CultureInfo.InvariantCulture);
                if (!string.IsNullOrWhiteSpace(value)) return value;
            }
            return "";
        }

        internal static bool Matches(Entry entry, string category, string[] terms)
        {
            return (category == "全部" || entry.Category == category)
                && terms.All(term => entry.Search.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0);
        }
    }
}
