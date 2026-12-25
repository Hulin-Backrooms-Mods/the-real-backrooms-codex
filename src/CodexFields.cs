using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;

namespace HulinCodex
{
    internal sealed partial class CodexIndex
    {
        private static readonly Dictionary<string, string> MoreLabels = ParseLabels(@"
subtitle=副標題|contentWarning=內容提醒|sublevel=子樓層|disguiseTitle=偽裝名稱|disguiseSubtitle=偽裝副標題|obscure=隱藏名稱|nameClues=名稱線索
rooms=探索場景文字|backdrop=背景資源 ID|music=音樂資源 ID|playlist=播放清單 ID|tint=畫面色調|monitorStyle=監視器樣式
noCommonEvents=停用通用事件|closed=封閉樓層|noLinger=限制逗留|noLight=限制光源|forgetOnLeave=離開後忘記樓層|noHarm=禁止傷害|sanityFloor=理智下限
calmMind=可安定心神的條件|leaveCures=離開時清除的狀態|leaveCurse=離開時施加的詛咒|leaveCurseTo=詛咒指向的樓層|monitors=監視器設定|monitorFillers=監視器文字
heatLimit=熱度門檻|heatEvent=熱度觸發事件|heatName=熱度名稱|heatPerStep=每步熱度變化|gunHeat=開槍增加的熱度|heatTexts=熱度提示|lightDraws=光源吸引|contagion=傳染狀態
lostChance=迷路機率|garbleText=打亂文字|arriveItem=抵達時給予物品|arriveEvent=抵達事件 ID|retryChance=重試機率|timeLoop=時間循環設定|fallenRise=倒下後復起設定|fallenRiseText=復起文字
heatOnce=熱度事件限一次|heatHideIdle=平時隱藏熱度|fleetingExits=稍縱即逝的出口|dreamItems=夢境物品規則|stashItems=暫存物品|dreamKeep=夢境可保留物品
rareExitChance=稀有出口機率|vanishText=消失文字|regrowText=恢復文字|mirageTraits=幻象相關特質|darkPaths=黑暗路徑|blackout=停電機率|blackoutPaths=停電路徑|lockedText=鎖定文字
drawItems=可抽取物品|phoneTitle=電話標題|phoneStatus=電話狀態|heatGrows=熱度會上升|numbNeeds=需求感覺鈍化|mirageRate=幻象出現率|mirages=幻象文字
hungerDrain=飢餓消耗調整|thirstDrain=口渴消耗調整|sanityDrift=理智持續變化|stepHazard=探索危險|states=樓層狀態|noEscape=禁止逃跑|forgetNames=遺忘名稱
puddleChance=水窪事件機率|exitsAlways=出口持續可用|heatBursts=熱度爆發事件|heatBurstChance=熱度爆發機率|rotationChance=輪替機率|stateChance=狀態切換機率|deepenOnce=深入限一次
meter=計量表|roads=道路|scatterMin=分散所需人數|scatterEvents=分散時事件|scatterSteps=分散步驟|scatterMeetTexts=會合文字|scatterRallyText=集合文字|distortRecords=扭曲紀錄|scatterApart=分散行動|scatterArrivals=分散抵達文字
questions=啟用提問機制|heavyCollapse=崩塌強度|timePocket=時間異常機率|timePocketTexts=時間異常文字|leaveTimeSkip=離開時跳過時間|extraHazards=額外危險
gazeChance=凝視觸發機率|gazeStates=凝視相關狀態|gazeWard=阻擋凝視的條件|surviveState=存活狀態|surviveText=存活文字|surviveXp=存活經驗|surviveSanity=存活理智變化
stripItems=會移除的物品|stripText=物品移除文字|rotFinds=找到腐壞物品|rotItem=腐壞物品|almondMeter=杏仁水計量表|chatEcho=聊天回音|chatNoise=聊天噪音|pathTrap=路徑陷阱
sandCurse=沙地詛咒|sandSafe=沙地安全條件|views=可查看景象|viewTexts=查看文字|mindHeal=心智恢復倍率|depthTexts=深度提示|preEcho=預先回音|leaveTrait=離開時特質
dayCycle=日夜週期|dayText=白天文字|nightText=夜間文字|nightTint=夜間色調|horses=馬匹|leaveItem=離開時相關物品|leaveItemTo=離開物品的目的地設定|leaveItemText=離開物品相關文字
slipChance=滑倒機率|slipSafe=防滑條件|slipTexts=滑倒文字|bumpTexts=碰撞文字|placeCodes=場所代碼|placeLights=場所燈光|roomNoise=房間噪音|beat=節拍
syncAt=同步觸發進度|syncTexts=同步文字|syncPush=同步推進設定|syncPushText=同步推進文字|syncLeaveTrait=離開時同步特質|chimeEvery=鐘聲間隔|roomNumbers=房號|newGuestChance=新訪客機率
chatPassword=聊天口令|chatPasswordNeeds=聊天口令前置|lureKnown=誘導所需情報|lureTrait=誘導特質|skyStates=天空狀態|skyText=天空文字|marks=標記機制|markPhrases=標記用語
surfaceText=地表文字|lullTrait=安撫特質|islands=島嶼機制|currency=通貨|exchangeRate=兌換率|impulseTrait=衝動特質|vanishItems=會消失的物品|toys=玩具機制|coughTrait=咳嗽特質
crystals=水晶機制|colorSigns=彩色標誌|floodChance=淹水機率|floodState=淹水狀態|isolateAt=隔離觸發進度|hiveLines=蜂巢文字|rotWords=腐壞文字|restHeat=休息熱度變化
sleepTrait=睡眠特質|itemVanishText=物品消失文字|vanishLabel=消失狀態標籤|sirenWords=警報文字|climbKarma=攀爬業力條件|skyHues=天空顏色
scrambleSigns=打亂標誌|intercomChance=廣播機率|intercomTexts=廣播內容|phaseAt=階段觸發進度|phaseTexts=階段文字|phaseEndText=階段結束文字|clockStart=時鐘初始值|clockStep=每步時間變化
bigTexts=大型文字|bigTextChance=大型文字機率|censor=遮蔽機率|brandMerge=印記合併|scatterNoChat=分散時限制聊天|radio=廣播內容|tranceTrait=恍惚特質
dust=塵埃量|dustAt=塵埃門檻|dustTrait=塵埃特質|spoilShared=共用物品腐壞|spoilItem=會腐壞的物品|floorAbsorb=樓層吸收機制|flashbacks=回憶機制|whisperChance=耳語機率|flameItems=火焰相關物品
formShift=形態變化機率|formShiftText=形態變化文字|pink=粉色計量|pinkStages=粉色階段|madness=瘋狂計量|madStages=瘋狂階段|itemBlur=物品模糊機率
serial=序號機制|tempRooms=臨時房間|alarmChance=警報機率|duskAt=黃昏觸發進度|nightState=夜間狀態|fragile=易碎機制|barometer=氣壓計|comfort=舒適度
mirrors=鏡面機制|mirrorWake=鏡面喚醒|sleepWakeText=醒來文字|lanes=車道機制|laneStates=車道狀態|marching=行進機制|doseStates=劑量狀態|outage=斷電機制|wallChance=牆面事件機率
grime=汙垢機制|grimeTrait=汙垢特質|hitchhikers=搭便車機制|waterBill=用水帳單|tables=桌面機制|sleepTickTexts=睡眠過程文字|sleepHeat=睡眠熱度|muffleChat=聊天消音|songLines=歌曲相關文字
bulgeAfter=膨脹觸發進度|bulgeChance=膨脹機率|bulgeTexts=膨脹文字|bulgeLeaveText=膨脹離開文字|decayChance=衰敗機率|decayTexts=衰敗文字|confabulate=虛構記憶機制
chatTaboo=聊天禁語|tabooText=禁語反應|tabooState=禁語狀態|cursedFood=受詛咒食物|forgetChance=遺忘機率|heatHurt=熱度傷害|heatHurtTexts=熱度傷害文字
wipeTravel=團滅轉移目的地|wipeTravelText=團滅轉移文字|midnightAt=午夜觸發進度|midnightText=午夜文字|memorySwap=記憶交換機率|memoryLines=記憶文字
sepiaAfter=褐色濾鏡觸發進度|needsEvery=需求結算間隔|titleErode=標題侵蝕機率|forgetWho=遺忘身分機率|tallyGoal=計數目標|tallyGoalText=計數目標文字|tallyGoalState=計數達標狀態
doseLethal=致死劑量|deathTexts=死亡文字|lostTexts=迷路文字|wipeText=團滅文字|eventWeight=事件權重|combatWeight=戰鬥權重|shopWeight=商店權重|restWeight=休息權重
restEvents=休息事件|transitions=轉移事件|shifts=變化事件|encounters=遭遇|shops=商店|paths=路徑文字|eventPaths=事件路徑|combatPaths=戰鬥路徑|shopPaths=商店路徑|restPaths=休息路徑|worldMap=世界地圖
combatBonus=戰鬥加成|hungerExtra=額外飢餓消耗|thirstExtra=額外口渴消耗|heat=熱度|lasts=持續時間|sticky=黏著狀態|noExit=封鎖出口|whenSanityBelow=理智低於門檻才適用|atProgress=指定探索進度
shortcutChance=捷徑機率|shortcutText=捷徑文字|lostText=迷路文字|closedShops=關閉商店|onlyOwnEvents=僅使用此樓層事件|swapItems=交換物品|swapText=交換物品文字|nameBlur=樓層名稱模糊程度|revealName=揭露樓層名稱
glarePaths=眩光路徑|blindPaths=看不清的路徑|exitsHere=此狀態存在出口|frozenTime=時間停止|lightMeter=光量計量表|then=下一狀態|hazard=危險
adjust=可調整屬性點|loadoutPoints=配裝點數|unlockCost=解鎖花費|group=角色群組|creator=創作者|inspiredBy=角色靈感|limited=限時角色|unlockHint=解鎖提示|ownerOnly=限擁有者
heal=生命恢復|healDice=治療骰|calm=理智恢復|food=飢餓值變化|water=口渴值變化|progress=探索進度變化|combatDamage=戰鬥使用傷害|damageTwoHanded=雙手持用傷害|handedness=持用方式
weaponType=武器類型|attackAttr=攻擊判定屬性|durability=耐久度|ammo=使用彈藥|ammoOf=適用武器|magazine=彈匣容量|bash=槍托打擊|stackSize=堆疊上限|morphTo=轉變成物品|keepWhenBroken=損壞後保留
restRepair=休息修復|killRepair=擊殺修復|bloodRepair=以血修復|accuracy=命中修正|sound=音效 ID|personal=角色專屬|sharedWith=可交付的角色|worksFor=可發揮效果的角色
armor=護甲|sanityGuard=理智保護|sanityWard=理智防護|thirsty=增加口渴|hintBonus=線索加成|cures=可解除的狀態|damageType=傷害類型|capacity=容量|fleeBonus=逃跑加成
warm=保暖|prevents=預防的狀態|contagionGuard=傳染防護比例|foodBonus=飢餓相關加成|maxHp=生命上限|maxSanity=理智上限|restCalm=休息時理智恢復|terrorGuard=恐懼防護
locked=鎖定|conjured=召喚物品|noAttack=無法攻擊|armorFromCon=護甲取決於體質|armorConThird=護甲取用三分之一體質|addTrait=增加特質|light=光源|energy=能源|keepsFresh=保鮮
freeSlots=額外空間|freeKind=適用可免占空間的種類|carryFree=攜帶不佔空間|hazardBonus=危險判定加成|secureGrip=穩固握持|omamori=御守標記|qteBonus=即時操作加成|shades=遮光
partyCalm=全隊理智恢復|combatUse=戰鬥效果|darkProgress=黑暗探索進度|scares=可嚇退的目標|enrage=激怒效果|becomes=轉變目標|throwText=投擲文字|throwHit=投擲命中文字|cgOwner=自訂裝備持有者
title=標題|sign=預告文字|path=觸發路徑|individual=個別處理|weight=抽選權重|character=指定角色|with=同行角色|karma=業力|requiresKnown=所需情報|requiresItem=所需物品|lacksItem=不得持有|levels=適用樓層
branches=分支|forceSplit=強制分隊|rallyText=會合文字|seasonal=限定時段|seasonalChance=限定時段機率|looked=已檢視紀錄|hush=沉默機制|hushHint=沉默提示|hushText=沉默文字
countdown=倒數|countdownOption=倒數觸發選項|countdownStyle=倒數樣式|lure=誘導|noSky=無天空條件|noSurface=無地表條件
partyOnly=限隊伍|pair=需要搭檔|hint=提示|mode=判定對象|dc=難度門檻 DC|chance=隨機機率|successAlt=其他成功結果|failureAlt=其他失敗結果|critical=大成功|fumble=大失敗|rare=稀有結果|rareChance=稀有結果機率
goodKarma=正業力結果|badKarma=負業力結果|reflex=反應判定|heroOwn=角色本人持有|reflexText=反應文字|byDriver=由駕駛執行|byFront=由前排執行|byRear=由後排執行|chooseActor=選擇執行者|soloText=單人文字|stay=逗留|swim=游泳|look=觀察|shoot=射擊|touch=接觸效果|flatDc=固定難度|hearing=聽覺條件
target=作用對象|hpPct=生命百分比變化|sanityPct=理智百分比變化|coins=金幣|shards=記憶碎片|items=獲得物品|randomItem=隨機物品|combat=觸發戰鬥|gotoLevel=前往樓層
actorTrait=給執行者的特質|removeTrait=移除特質|setState=切換樓層狀態|learn=取得情報|next=後續階段|again=追加事件|flatHurt=固定傷害|reviveFallen=復活倒下角色|aftermath=戰鬥後續|xp=經驗值|loseItems=失去指定物品|loseRandom=隨機失去物品|selfText=執行者文字|byKarma=業力分支|atLeast=最低門檻|outcome=結果
driver=駕駛身分|dropDriver=解除駕駛身分|road=道路 ID|seek=尋找路線|race=競速|wearEach=各物品耗損|removeAll=移除全部指定物品|zone=區域|room=房間|crack=裂隙|mark=標記|crystal=水晶|landmark=地標
trait=特質條件|item=物品|altItem=替代物品|consumeItem=消耗物品|value=門檻|atMost=小於或等於|known=要求情報|count=數量|loaded=裝填條件|hungry=飢餓條件
giver=任務發布人|giverLevel=發布樓層|stars=任務星級|goal=目標|steps=步驟數|stepGoals=步驟目標|returnText=回報文字|free=免費|shop=商店 ID|offer=接任務文字|turnIn=交付事件|noAbandon=不可放棄|abandonMidway=可中途放棄|abandonKarma=放棄時業力變化
toLevel=目的樓層|clue=出口線索|arriveText=抵達文字|useItem=出口使用的物品|miles=距離|unit=距離單位
fixedStock=固定庫存|randomStock=隨機庫存|randomCount=隨機貨品數量|treatText=招待文字|treatFood=招待時飢餓變化|treatWater=招待時口渴變化|treatSanity=招待時理智變化|cheap=打折物品|pricey=加價物品|cheapPercent=打折比例|priceyPercent=加價比例
boss=首領|chief=主要敵人|nextPhase=下一形態|phaseText=變身文字|defeatText=擊敗文字|sanityDamage=理智傷害|terrorDC=恐懼判定 DC|terror=恐懼效果|coinsMin=掉落金幣下限|coinsMax=掉落金幣上限|dropChance=掉落機率
attackTexts=攻擊文字|killText=擊倒角色文字|breakText=打破物品文字|killTexts=擊倒角色文字|breakTexts=打破物品文字|moves=招式|tacticHint=策略提示|tacticLearn=可學情報|tactic=可用策略|tacticAttr=策略判定屬性|tacticDC=策略判定難度|tacticStuns=策略附帶暈眩|tacticResult=策略成功結果|tacticItem=策略物品|tacticItemBonus=策略物品加成|tacticText=策略文字
lightAttracted=會被光源吸引|lightHurts=受光源傷害|weak=弱點|resist=抗性|physicalResist=物理抗性|meleeResist=近戰抗性|infectChance=感染機率
effect=效果|effectChance=效果機率|needsTarget=需選目標|needsAlly=需選隊友|targetEither=目標不限敵友|picks=可用選擇|hitBonus=命中加成|damageBonus=傷害加成|shots=射擊次數|blindOnHit=命中致盲|extraWear=額外耗損|openGuard=破綻效果|stunOnHit=命中暈眩|needsTrait=所需特質|notTrait=排斥特質|notWith=排斥組合|sameAs=共用技能|oncePerCombat=每場戰鬥一次|oncePerLevel=每層一次|usesPerCombat=每場使用數
condition=狀態|restCures=休息可解除|selectable=可選取|healBonus=治療加成|shopDiscount=商店折扣|extraCoins=額外金幣|revealPaths=揭露路徑|slowNeeds=減緩需求|slowHunger=減緩飢餓|revealLevels=揭露樓層
scavenger=搜尋資源|oddLuck=異常運氣|phaseChance=相位變化機率|curiousFinds=好奇心探索|fetches=撿取物品|sunbather=日光效果|bigAppetite=食量大|fieldSurgeon=野外醫療|harmless=無害|comforter=安撫|phoenix=復起|carryBonus=攜帶加成|wearSave=減免耗損|maintainer=保養|worsensTo=惡化成|worsenAfter=惡化前經過量|againTo=再次觸發時轉變成|fadeAfter=消退前經過量|againResets=再次觸發時重設|hpDrain=生命消耗|sanityDrain=理智消耗
");
        private static readonly Dictionary<string, string> ScalarLabels = ParseLabels(
            "Strength=力量|Agility=敏捷|Constitution=體質|Perception=感知|Intelligence=智力|Charisma=魅力|" +
            "None=無|Leader=領隊|Everyone=全員|Party=全隊|Actor=執行者|Hero=指定角色|Consumable=消耗品|Tool=工具|Ammo=彈藥|Weapon=武器|Head=頭部|Body=身體|Feet=腳部|Trinket=飾品|Backpack=背包|Hands=手部|Cloak=披風|Waist=腰部|Melee=近戰|Ranged=遠程|OneHanded=單手|TwoHanded=雙手|Versatile=可單手或雙手|" +
            "Blunt=鈍擊|Slash=斬擊|Pierce=穿刺|Fire=火焰|Cold=寒冷|Shock=電擊|Acid=酸蝕|Space=空間|Mind=精神|Light=光|Sonic=聲波");

        private static Dictionary<string, string> ParseLabels(string text)
        {
            var result = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string pair in text.Split('|', '\n', '\r'))
            {
                int equals = pair.IndexOf('=');
                if (equals > 0) result[pair.Substring(0, equals).Trim()] = pair.Substring(equals + 1).Trim();
            }
            return result;
        }

        private static readonly string[] Prominent = {
            "id", "name", "title", "subtitle", "description", "intro", "text", "slot", "character", "with", "levels",
            "inputs", "tools", "output", "outputCount", "attributes", "traits", "startItems", "difficulty",
            "stepsToExit", "hp", "sanity", "armorClass", "damage", "damageType", "price", "personal",
            "exits", "roads", "options", "branches", "requirement", "mode", "attr", "dc", "success", "failure"
        };
        private readonly Dictionary<Type, FieldInfo[]> displayFields = new Dictionary<Type, FieldInfo[]>();

        private FieldInfo[] DisplayFields(Type type, bool technical)
        {
            if (technical) return Fields(type);
            FieldInfo[] result;
            if (displayFields.TryGetValue(type, out result)) return result;
            result = Fields(type).OrderBy(field =>
            {
                int index = Array.IndexOf(Prominent, field.Name);
                return index < 0 ? Prominent.Length : index;
            }).ToArray();
            displayFields.Add(type, result);
            return result;
        }

        private static string FieldLabel(string type, string field)
        {
            if (type == "Requirement" && field == "character") return "需要此角色";
            if (type == "Requirement" && field == "light") return "需要光源";
            if (type == "EventOption" && field == "price") return "選項花費";
            string label;
            if (Labels.TryGetValue(field, out label) || MoreLabels.TryGetValue(field, out label)) return label;
            return "遊戲欄位 " + field;
        }

        private bool IsDefaultNoise(object parent, FieldInfo field, object value)
        {
            string kind = parent.GetType().Name;
            if (kind == "EventOption" && Text(parent, "mode") == "None"
                && (field.Name == "mode" || field.Name == "attr" || field.Name == "dc")) return true;
            if (kind == "EventOption" && field.Name == "chance" && Convert.ToDouble(value) == 1) return true;
            if (value is bool) return !(bool)value;
            if (!(value is int || value is float || value is double) || Convert.ToDouble(value) != 0) return false;
            if (kind == "RecipeDef" && field.Name == "outputCount") return false;
            if (kind == "ItemDef" && field.Name == "price") return false;
            if (kind == "LevelDef" && (field.Name == "difficulty" || field.Name == "stepsToExit")) return false;
            if (kind == "EnemyDef" && (field.Name == "hp" || field.Name == "armorClass")) return false;
            if (kind == "Requirement" && field.Name == "value" && Convert.ToBoolean(Value(parent, "atMost") ?? false)) return false;
            return true;
        }

        private static string DisplayScalar(object value, string field, bool technical)
        {
            string raw = Convert.ToString(value, CultureInfo.InvariantCulture);
            string label;
            if (!technical && value.GetType().IsEnum && ScalarLabels.TryGetValue(raw, out label)) return label;
            if (!technical && (value is float || value is double)
                && (field.EndsWith("Chance", StringComparison.Ordinal) || field == "chance" || field == "mirageRate"))
                return Convert.ToDouble(value).ToString("0.##%", CultureInfo.InvariantCulture);
            return raw;
        }
    }
}
