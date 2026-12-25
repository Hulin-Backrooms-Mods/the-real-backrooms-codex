using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text;

namespace HulinCodex
{
    internal sealed class CombatStat
    {
        public string Label, Value;
    }

    internal sealed partial class CodexIndex
    {
        internal static readonly string[] ItemGroups = { "全部", "武器", "防具", "飾品", "消耗品", "彈藥", "雜物" };
        private const int SampleDepth = 120;
        private IDictionary enemyAffinities;
        private HashSet<string> bossSkip = new HashSet<string>(StringComparer.Ordinal);
        private Type affixType, sampleItemType;
        private MethodInfo affixEffect, affixEligible, weaponParts;
        private readonly Dictionary<Entry, List<CodexLink>> movesCache = new Dictionary<Entry, List<CodexLink>>();
        private readonly Dictionary<Entry, List<CodexLink>> lootCache = new Dictionary<Entry, List<CodexLink>>();

        private void CollectCombatDefinitions(Assembly game, List<Tuple<object, string, string>> records)
        {
            var content = game.GetType("Backrooms.GameContent");
            var server = game.GetType("Backrooms.GameServer");
            affixType = game.GetType("Backrooms.WeaponAffixes");
            sampleItemType = game.GetType("Backrooms.ItemInstance");
            var items = game.GetType("Backrooms.Items");
            if (content != null && content.GetField("EnemyMods", Static) != null)
                Collect(game, "GameContent", "EnemyMods", records);
            if (affixType != null)
            {
                Collect(game, "WeaponAffixes", "All", records);
                affixEffect = affixType.GetMethod("Effect", Static);
                affixEligible = affixType.GetMethod("CanHave", Static);
            }
            if (items != null) weaponParts = items.GetMethod("EffectParts", Static);
            try
            {
                var affinityField = content == null ? null : content.GetField("Affinities", Static);
                if (affinityField != null) enemyAffinities = affinityField.GetValue(null) as IDictionary;
                var skipField = server == null ? null : server.GetField("BossSkip", Static);
                if (skipField != null) bossSkip.UnionWith((string[])skipField.GetValue(null) ?? new string[0]);
            }
            catch (Exception ex) { missing.Add("戰鬥資料 · " + ex.GetBaseException().Message); }
        }

        private void AddAffixRuleEntries()
        {
            if (entries.Values.Any(row => row.Category == "怪物詞條"))
                AddRule("怪物詞條", "怪物詞條生成規則",
                    "一般戰鬥威脅低於 2 時不抽詞條。達到 2 後，普通抽取的機率為 min(85%, 10% + 7% × 威脅)。\n"
                    + "威脅達 10 時，抽到第一條後另有 30% 機率抽第二條。個別詞條有最低威脅門檻，部分詞條排除首領。\n"
                    + "少數敵人和特殊戰鬥會用自己的規則。多條生命倍率在一般戰鬥中相乘，數值加成則相加。");
            if (affixType == null || !entries.Values.Any(row => row.Category == "武器詞條")) return;
            var details = new StringBuilder();
            details.AppendLine("詞條效力使用武器在生成或附魔時記錄的深度（最低 1）。換樓層或繼續使用武器，不會讓原詞條自動變強。");
            details.AppendLine("一般掉落先以（生成深度＋機率修正）÷（生成深度＋機率修正＋20）抽取詞條。有效深度小於等於 0 時為 0%，部分來源使用一半機率。");
            Append(details, "詞條數上限", AffixConstant("MaxAffixes", false));
            Append(details, "首領掉落進入詞條抽選後，抽稀有詞條的機率", AffixConstant("BossRareChance", true));
            Append(details, "附魔稀有抽選", AffixConstant("EnchantRareChance", true));
            Append(details, "附魔追加第 2 條", AffixConstant("EnchantSecond", true));
            Append(details, "已有第 2 條時，附魔追加第 3 條", AffixConstant("EnchantThird", true));
            AddRule("武器詞條", "武器詞條生成規則", details.ToString().TrimEnd());
        }

        private void AddRule(string category, string title, string detail)
        {
            entries.Add(category + "\n@rules", new Entry
            {
                Category = category, Id = "@rules", Title = title, Context = "", Detail = detail,
                Search = Join(category, title, detail)
            });
        }

        private string AffixConstant(string field, bool percent)
        {
            var member = affixType.GetField(field, Static);
            if (member == null || !member.IsLiteral) return "";
            object value = member.GetRawConstantValue();
            return percent ? Convert.ToDouble(value, CultureInfo.InvariantCulture).ToString("0.##%", CultureInfo.InvariantCulture)
                : Convert.ToString(value, CultureInfo.InvariantCulture);
        }

        private string ItemGroupOf(object item)
        {
            switch (Text(item, "slot"))
            {
                case "Weapon": return "武器";
                case "Trinket": return "飾品";
                case "Consumable": return "消耗品";
                case "Ammo": return "彈藥";
                case "Head": case "Body": case "Feet": case "Hands": case "Cloak": case "Waist": return "防具";
                default: return "雜物";
            }
        }

        private string ItemKindOf(object item)
        {
            string slot = Text(item, "slot");
            if (slot == "Weapon") return Text(item, "weaponType") == "Ranged" ? "遠程" : "近戰";
            if (slot == "Tool") return "道具";
            if (slot.Length == 0) return "雜物";
            return DisplayEnum(slot);
        }

        private List<CodexLink> ItemOverview(object item)
        {
            var cards = new List<CodexLink>();
            var stats = new List<CombatStat>();
            string group = ItemGroupOf(item);
            AddStat(stats, "分類", group);
            AddStat(stats, group == "防具" ? "裝備部位" : "類型", ItemKindOf(item));
            StatField(stats, item, "price", "標價");
            StatField(stats, item, "durability", "耐久上限", onlyNonzero: true);
            StatField(stats, item, "stackSize", "堆疊上限", onlyNonzero: true);
            cards.Add(new CodexLink { Title = "物品資料", Inline = true, Stats = stats,
                Detail = true.Equals(Value(item, "personal")) ? "角色專屬物品" : "" });
            AddInline(cards, "描述", LocalText(item, "description"));
            string effects = "";
            if (weaponParts != null)
                try
                {
                    var lines = weaponParts.Invoke(null, new[] { item }) as IEnumerable<string>;
                    if (lines != null) effects = string.Join("\n", lines.Select(Local).ToArray());
                }
                catch (TargetInvocationException) { }
            AddInline(cards, "物品效果", effects.Length > 0 ? effects
                : FieldLines(item, "heal", "healDice", "calm", "food", "water", "armor", "maxHp", "maxSanity", "capacity", "cures"));
            if (group == "武器")
            {
                var info = new StringBuilder();
                Append(info, "傷害類型", DisplayEnum(Text(item, "damageType")));
                Append(info, "使用屬性", DisplayEnum(Text(item, "attackAttr")));
                Append(info, "持用方式", DisplayEnum(Text(item, "handedness")));
                string ammo = Text(item, "ammo");
                Append(info, "使用彈藥", Reference(ammo));
                Append(info, "彈匣容量", Nonzero(item, "magazine"));
                Append(info, "武器技能", string.Join("、", Strings(item, "skills").Select(Reference).ToArray()));
                if (affixEligible != null)
                    try { info.AppendLine(true.Equals(affixEligible.Invoke(null, new[] { item })) ? "此武器可生成一般武器詞條。" : "此武器不符合一般詞條生成資格。"); }
                    catch (TargetInvocationException) { }
                AddInline(cards, "武器規格", info.ToString().TrimEnd());
            }
            AddInline(cards, "適用條件", FieldLines(item, "worksFor", "sharedWith", "morphTo", "becomes", "locked", "conjured"));
            return cards;
        }

        private List<CodexLink> EnemyOverview(object enemy)
        {
            var cards = new List<CodexLink>();
            var weak = AffinityTypes(enemy, "weak", "Item1");
            var resistant = AffinityTypes(enemy, "resist", "Item2").Except(weak).ToArray();
            var conditions = new StringBuilder();
            if (true.Equals(Value(enemy, "physicalResist"))) conditions.AppendLine("物理抗性  ·  鈍擊、斬擊、穿刺傷害再減半，最低 1。");
            else if (true.Equals(Value(enemy, "meleeResist"))) conditions.AppendLine("近戰抗性  ·  近戰物理傷害再減半，最低 1。");
            if (true.Equals(Value(enemy, "gunOnly"))) conditions.AppendLine("傷害限制  ·  通常需用槍，火焰、空間、精神傷害與特定技能也可能有效。");
            if (true.Equals(Value(enemy, "lightHurts"))) conditions.AppendLine("受光源傷害。");
            if (true.Equals(Value(enemy, "lightAttracted"))) conditions.AppendLine("會被光源吸引。");
            if (true.Equals(Value(enemy, "soulless"))) conditions.AppendLine("無魂。");
            var impacts = new List<CodexImpact>();
            AddImpact(impacts, ImpactTone.Gain, "弱點", weak.Length > 0 ? string.Join("、", weak) + " ×1.5" : "未列傷害類型弱點");
            AddImpact(impacts, ImpactTone.Loss, "抗性", resistant.Length > 0 ? string.Join("、", resistant) + " ×0.5" : "未列傷害類型抗性");
            cards.Add(new CodexLink
            {
                Title = "弱點與抗性", Inline = true,
                Summary = "倍率以基礎傷害相性為準。特殊機制、詞條或無視抗性的攻擊可能改變實際結果。",
                Detail = conditions.ToString().TrimEnd(), Impacts = impacts, CompactImpacts = true
            });
            var stats = new List<CombatStat>();
            StatField(stats, enemy, "hp", "生命值");
            StatField(stats, enemy, "armorClass", "護甲等級 AC");
            AddStat(stats, "基礎傷害", EnemyDamage(enemy));
            StatField(stats, enemy, "hit", "命中修正", signed: true);
            StatField(stats, enemy, "initiative", "先攻");
            StatField(stats, enemy, "sanityDamage", "理智傷害");
            StatField(stats, enemy, "terrorDC", "恐懼判定 DC", onlyNonzero: true);
            StatField(stats, enemy, "terror", "恐懼效果", onlyNonzero: true);
            cards.Add(new CodexLink { Title = "基礎戰鬥數值", Inline = true, Stats = stats,
                Detail = true.Equals(Value(enemy, "boss")) ? "首領" : true.Equals(Value(enemy, "chief")) ? "主要敵人" : "" });
            AddInline(cards, "敵人描述", LocalText(enemy, "description"));
            return cards;
        }

        private string[] AffinityTypes(object enemy, string field, string fallback)
        {
            var values = Value(enemy, field) as IEnumerable;
            if (values == null && enemyAffinities != null && enemyAffinities.Contains(Id(enemy)))
                values = Value(enemyAffinities[Id(enemy)], fallback) as IEnumerable;
            if (values == null) return new string[0];
            return values.Cast<object>().Select(value => DisplayEnum(Convert.ToString(value, CultureInfo.InvariantCulture))).Distinct().ToArray();
        }

        private string EnemyDamage(object enemy)
        {
            var raw = Value(enemy, "damage");
            if (raw == null) return "";
            int avg = Convert.ToInt32(raw, CultureInfo.InvariantCulture);
            if (avg <= 0) return avg.ToString(CultureInfo.InvariantCulture);
            return avg == 1 ? "1" : (avg + 1) / 2 + "–" + (avg + avg / 2) + "（基準 " + avg + "）";
        }

        internal List<CodexLink> EnemyMoves(Entry entry)
        {
            List<CodexLink> cards;
            if (movesCache.TryGetValue(entry, out cards)) return cards;
            cards = new List<CodexLink>();
            movesCache.Add(entry, cards);
            object enemy;
            if (!sources.TryGetValue(entry, out enemy)) return cards;
            AddInline(cards, "一般攻擊文本", string.Join("\n", Strings(enemy, "attackTexts").Select(Local).ToArray()));
            int number = 0;
            foreach (object move in Many(enemy, "moves"))
            {
                var stats = new List<CombatStat>();
                StatField(stats, move, "hit", "命中修正", signed: true);
                var multiplier = Value(move, "damage");
                if (multiplier != null) AddStat(stats, "傷害倍率", "×" + Convert.ToDouble(multiplier).ToString("0.##", CultureInfo.InvariantCulture));
                StatField(stats, move, "sanity", "理智傷害", onlyNonzero: true);
                StatField(stats, move, "weight", "抽選權重", onlyNonzero: true);
                var notes = new StringBuilder();
                string effect = Text(move, "effect");
                var effectLabels = new Dictionary<string, string> {
                    {"Bleed","流血"},{"Stun","暈眩"},{"Infect","感染"},{"Fear","恐懼"},{"Drain","吸取"},
                    {"Poison","中毒"},{"Chill","寒冷"},{"Condition","附加狀態"}
                };
                string effectLabel;
                if (effect.Length > 0 && effect != "None")
                {
                    Append(notes, "附加效果", effectLabels.TryGetValue(effect, out effectLabel) ? effectLabel : DisplayEnum(effect));
                    AppendChance(notes, move, "effectChance", "效果機率");
                }
                Append(notes, "附加狀態", Reference(Text(move, "condition")));
                string save = Text(move, "save");
                if (save.Length > 0) Append(notes, "可用此屬性抵抗", DisplayEnum(save));
                if (true.Equals(Value(move, "saveNegates"))) notes.AppendLine("抵抗成功可抵消效果。");
                if (true.Equals(Value(move, "charge"))) notes.AppendLine("需要蓄力。");
                if (true.Equals(Value(move, "qte"))) notes.AppendLine("包含即時操作判定。");
                if (true.Equals(Value(move, "sanityOnly"))) notes.AppendLine("只有理智傷害。");
                Append(notes, "蓄力文本", LocalText(move, "chargeText"));
                Append(notes, "抵抗文本", LocalText(move, "saveText"));
                string name = LocalText(move, "name");
                ++number;
                cards.Add(new CodexLink { Kind = "招式", Title = name.Length > 0 ? name : "未命名招式 " + number,
                    Summary = true.Equals(Value(move, "all")) ? "攻擊全隊" : null, Stats = stats,
                    Preview = string.Join("\n", Strings(move, "texts").Select(Local).ToArray()), Detail = notes.ToString().TrimEnd() });
            }
            AddInline(cards, "戰鬥特性", FieldLines(enemy, "nextPhase", "phaseText", "noEscape", "escapeBlock", "escapeNote",
                "infects", "infectChance", "passive", "ambush", "predicts", "neverSleeps", "spits", "bleedBack"));
            return cards;
        }

        internal List<CodexLink> EnemyLoot(Entry entry)
        {
            List<CodexLink> cards;
            if (lootCache.TryGetValue(entry, out cards)) return cards;
            cards = new List<CodexLink>();
            lootCache.Add(entry, cards);
            object enemy;
            if (!sources.TryGetValue(entry, out enemy)) return cards;
            var loot = new StringBuilder();
            string min = Text(enemy, "coinsMin");
            string max = Text(enemy, "coinsMax");
            if (min.Length > 0 && max.Length > 0) Append(loot, "金幣", min == max ? min : min + "–" + max);
            if (Strings(enemy, "drops").Any())
                Append(loot, "掉落表機率", Text(enemy, "dropChance").Length == 0 ? "" : DisplayScalar(Value(enemy, "dropChance"), "dropChance", false));
            AddInline(cards, "掉落", loot.ToString().TrimEnd());
            foreach (string drop in Strings(enemy, "drops"))
                cards.Add(new CodexLink { Kind = "掉落物", Title = ItemNameWithCount(drop), ItemId = drop.Split('*')[0], Inline = true });
            var tactics = new StringBuilder();
            Append(tactics, "提示", LocalText(enemy, "tacticHint"));
            Append(tactics, "可學情報", Reference(Text(enemy, "tacticLearn")));
            Append(tactics, "策略", LocalText(enemy, "tactic"));
            string dc = Nonzero(enemy, "tacticDC");
            if (dc.Length > 0) Append(tactics, "判定", DisplayEnum(Text(enemy, "tacticAttr")) + " · DC " + dc);
            if (true.Equals(Value(enemy, "tacticStuns"))) tactics.AppendLine("策略成功可造成暈眩。");
            Append(tactics, "成功效果", LocalText(enemy, "tacticResult"));
            Append(tactics, "可用物品", Reference(Text(enemy, "tacticItem")));
            Append(tactics, "物品加成", Nonzero(enemy, "tacticItemBonus"));
            Append(tactics, "文本", LocalText(enemy, "tacticText"));
            AddInline(cards, "戰術", tactics.ToString().TrimEnd());
            AddInline(cards, "擊敗文本", LocalText(enemy, "defeatText"));
            return cards;
        }

        private List<CodexLink> EnemyModOverview(object mod)
        {
            var cards = new List<CodexLink>();
            AddInline(cards, "實戰效果", LocalText(mod, "note"));
            var stats = new List<CombatStat>();
            string floor = Text(mod, "minThreat");
            AddStat(stats, "最低威脅", floor == int.MaxValue.ToString() ? "特殊來源" : floor);
            var hp = Value(mod, "hp");
            if (hp != null && Convert.ToDouble(hp) != 1) AddStat(stats, "生命倍率", "×" + Convert.ToDouble(hp).ToString("0.##", CultureInfo.InvariantCulture));
            StatField(stats, mod, "hit", "命中修正", true, true);
            StatField(stats, mod, "damage", "傷害修正", true, true);
            StatField(stats, mod, "ac", "護甲等級 AC", true, true);
            StatField(stats, mod, "initiative", "先攻", true, true);
            StatField(stats, mod, "regen", "生命再生", true, true);
            StatField(stats, mod, "sanity", "理智傷害", true, true);
            var rules = new List<string>();
            if (bossSkip.Contains(Text(mod, "kind"))) rules.Add("一般抽取時不會分配給首領。");
            if (true.Equals(Value(mod, "drain"))) rules.Add("具有吸取效果。");
            cards.Add(new CodexLink { Title = "詞條數值與適用範圍", Inline = true, Stats = stats, Detail = string.Join("\n", rules.ToArray()) });
            return cards;
        }

        private List<CodexLink> WeaponAffixOverview(object affix)
        {
            var cards = new List<CodexLink>();
            var fit = new List<string>();
            if (true.Equals(Value(affix, "melee"))) fit.Add("近戰");
            if (true.Equals(Value(affix, "ranged"))) fit.Add("遠程");
            if (true.Equals(Value(affix, "gunOnly"))) fit.Add("限槍械");
            if (true.Equals(Value(affix, "magOnly"))) fit.Add("需有彈匣");
            var tags = new List<string>();
            if (true.Equals(Value(affix, "flaw"))) tags.Add("帶代價");
            if (true.Equals(Value(affix, "rare"))) tags.Add("稀有");
            if (true.Equals(Value(affix, "legend"))) tags.Add("傳說");
            if (tags.Count == 0) tags.Add("一般詞條");
            string group = Text(affix, "group");
            AddInline(cards, "適用武器與類型", Join(string.Join("、", fit.ToArray()), string.Join("、", tags.ToArray()),
                group.Length == 0 ? "" : "詞條群組  " + group));
            var steps = new List<CombatStat>();
            string effect;
            if (TrySampleAffix(affix, steps, out effect))
            {
                AddInline(cards, "詞條效果 · 深度 1", effect);
                string formula = KnownScaling(Id(affix));
                string scope = "深度是生成或附魔當下記錄在武器上的數值。以下使用遊戲的詞條顯示函式計算深度 1–" + SampleDepth + "。";
                cards.Add(new CodexLink { Title = "數值怎麼提升", Inline = true,
                    Detail = Join(scope, formula, steps.Count == 1 ? "取樣範圍內未見遊戲顯示值變化。" : ""),
                    Stats = steps.Count > 1 ? steps : null, StatsAsRows = true });
            }
            else AddInline(cards, "詞條效果", "目前版本無法取得此詞條的遊戲效果說明。可切到原始欄位檢視定義。");
            return cards;
        }

        private string KnownScaling(string id)
        {
            if (id == "sharp" || id == "powerful") return "傷害骰初始 +1 級，生成深度每滿 40，再 +1 級。";
            if (id == "precise" || id == "calibrated") return "命中初始 +1，生成深度每滿 20，再 +1。";
            if (id == "light" || id == "quickdraw") return "先攻初始 +2，生成深度每滿 30，再 +1。";
            if (id == "firststrike") return "每場第一擊命中初始 +3，生成深度每滿 30，再 +1。";
            return "";
        }

        private bool TrySampleAffix(object affix, List<CombatStat> steps, out string baseLine)
        {
            baseLine = "";
            if (affixEffect == null || sampleItemType == null) return false;
            var depthField = sampleItemType.GetField("affixAt");
            var idField = sampleItemType.GetField("affixes");
            if (depthField == null || idField == null) return false;
            try
            {
                var sample = Activator.CreateInstance(sampleItemType);
                idField.SetValue(sample, Id(affix));
                int from = 1;
                string previous = "";
                var arguments = new[] { affix, sample };
                for (int depth = 1; depth <= SampleDepth; depth++)
                {
                    depthField.SetValue(sample, depth);
                    string effect = affixEffect.Invoke(null, arguments) as string;
                    if (string.IsNullOrWhiteSpace(effect)) return false;
                    if (depth == 1) baseLine = Local(effect);
                    if (depth > 1 && effect != previous)
                    {
                        steps.Add(new CombatStat { Label = DepthLabel(from, depth - 1), Value = Local(previous) });
                        from = depth;
                    }
                    previous = effect;
                }
                steps.Add(new CombatStat { Label = DepthLabel(from, SampleDepth), Value = Local(previous) });
                return true;
            }
            catch (Exception) { return false; }
        }

        private static string DepthLabel(int from, int to) { return "深度 " + from + (from == to ? "" : "–" + to); }

        private static void AddStat(List<CombatStat> stats, string label, string value)
        {
            if (!string.IsNullOrWhiteSpace(value)) stats.Add(new CombatStat { Label = label, Value = value });
        }

        private void StatField(List<CombatStat> stats, object value, string field, string label, bool signed = false, bool onlyNonzero = false)
        {
            string text = Text(value, field);
            if (text.Length == 0 || onlyNonzero && text == "0") return;
            int number;
            if (signed && int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out number) && number > 0)
                text = "+" + text;
            AddStat(stats, label, text);
        }
    }
}
