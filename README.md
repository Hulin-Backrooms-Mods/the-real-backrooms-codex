# The Real Backrooms Codex

**真正的後室百科** · v1.4.1

在遊戲內搜尋角色、物品、樓層、事件、任務與配方的唯讀百科。

[下載最新版](https://github.com/Hulin-Backrooms-Mods/the-real-backrooms-codex/releases/latest)

## 功能

- F8 開關百科，支援名稱、ID、描述與數值搜尋。
- 樓層可查看入口、出口、規則及相關事件。
- 事件分開顯示條件、選項、判定與物品或狀態變化。
- 查看敵人弱點、抗性、數值與詞條，並瀏覽角色專屬物品任務。

## 遊戲截圖

### 角色

![角色](images/characters.png)

### 樓層

![樓層](images/floors.png)

### 樓層入口

![樓層入口](images/floor-entries.png)

### 樓層規則

![樓層規則](images/floor-rules.png)

### 樓層事件

![樓層事件](images/floor-events.png)

### 事件

![事件](images/events.png)

### 敵人

![敵人](images/enemies.png)

### 全物品

![全物品](images/items.png)

### 合成配方

![合成配方](images/recipes.png)

### 角色專屬飾品任務

![角色專屬飾品任務](images/exclusive-quests.png)

### 全結局

![全結局](images/endings.png)


## 安裝

1. 安裝與遊戲相容的 BepInEx 5 Mono，啟動一次後關閉遊戲。
2. 從 [Releases](https://github.com/Hulin-Backrooms-Mods/the-real-backrooms-codex/releases) 下載 TheRealBackroomsCodex-1.4.1.zip。
3. 解壓縮至遊戲根目錄，合併 BepInEx/plugins。移除同模組的舊版 DLL 後再啟動。

## 注意事項

此模組以單人訪客模式為目標。多人連線尚未驗證。公開版已編譯，尚未在一般玩家環境實測。
遊戲更新可能改變內部欄位。回報問題時請附遊戲及模組版本和 BepInEx/LogOutput.log 的相關錯誤，並先移除私人資訊。
公開版使用遊戲本機資料，未包含玩家試算表的補充名稱對照。

## 原始碼

src 包含 C# 原始碼。編譯需使用合法安裝的遊戲及 BepInEx 參考組件。遊戲本體及素材的權利歸原權利人所有。

非官方模組。

## 版本驗證

在 Steam Build 27684292 實測 F8 已重新索引 18,384 筆資料，包含 349 個樓層與 Level 118.8。百科直接讀取目前遊戲資料。

