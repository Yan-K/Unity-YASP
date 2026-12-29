# YASP

**Yet Another Spring Physics** · by [Yan-K Media Works](https://Yan-K.tv/)

[English](README.md) | [日本語](README.ja.md)

Unity 的骨骼物理和 constraint。讓頭髮、裙子和尾巴晃動，讓物件跟著別的物件動。

![Fig 跳起再落地，尾巴和圍巾跟著擺動，慢慢停下來。][chains-demo]

[chains-demo]: Images/chains.webp

- 骨頭組成的鏈，有彈簧、重力、角度限制和伸縮
- 球、膠囊和平面的 collider，也有全域的，每個角色的鏈都會碰到
- 在 YASP Manager [一次調整多條鏈](Packages/com.yank.yasp/Documentation~/zh-TW/manager.md#一次修改好幾個)，也能用 Body 分頁幫角色的身體放上 collider
- Position、Rotation、Scale、Parent、Aim 和 Look At constraint
- 用手、滑鼠或腳本抓住骨頭、擺姿勢，別的角色的也可以，在 Scene view 裡也可以
- 吹在每一條鏈上的風
- 鏈可以在顯示之前先跑幾秒、沒人看到時暫停、坐車時不會亂晃
- 給 Animator 的數值：鏈轉了多少、拉長多少、壓短多少，以及有沒有被抓住、擺了姿勢
- 腳本可以在多人遊戲裡分享抓取和姿勢
- [在 Edit Mode 調物理](Packages/com.yank.yasp/Documentation~/zh-TW/index.md#在-edit-mode-調物理)，邊預覽邊用 Scene view 的把手調整

## 需求

- Unity 2022.3 以上
- Burst 1.8.12 和 Mathematics 1.2.6 以上。Unity 會和 YASP 一起安裝。

## 安裝

### 從 npm

1. 在 Unity 打開 **Edit > Project Settings > Package Manager**，新增一個 Scoped Registry：
   - Name: `Yan-K`
   - URL: `https://registry.npmjs.org`
   - Scope: `com.yank`
2. 打開 **Window > Package Manager**（較新的版本：**Window > Package Management > Package Manager**），選 **My Registries**，再安裝 YASP。

### 從 release

1. 從 [Releases](https://github.com/Yan-K/Unity-YASP/releases) 下載 `com.yank.yasp-<版本>.unitypackage`。
2. 拖進 Unity 的 Project 視窗，或選 **Assets > Import Package > Custom Package…** 再選這個檔案。
3. 按 **Import**。YASP 會裝在專案的 `Packages/com.yank.yasp`。

更新時，先刪掉 `Packages/com.yank.yasp` 再匯入新版本。

### 用 Git

1. 在電腦上安裝 [Git](https://git-scm.com/)。
2. 在 Unity 打開 **Window > Package Manager**（較新的版本：**Window > Package Management > Package Manager**）。
3. 按 **+**，選 **Add package from git URL…**（Unity 6：**Install package from git URL…**），輸入：

```
https://github.com/Yan-K/Unity-YASP.git?path=/Packages/com.yank.yasp
```

### 從資料夾

1. clone 這個 repo。
2. 在同一個選單選 **Add package from disk…**（Unity 6：**Install package from disk…**），再選 `Packages/com.yank.yasp/package.json`。

## 三分鐘做一條尾巴

你需要一個有尾巴骨頭的角色，每根骨頭是前一根的子物件。

1. 選取尾巴的第一根骨頭，就是連著身體的那根。
2. 按 **Add Component**，選 **YASP > YASP Chain**。它會讓這根骨頭和底下的所有骨頭動。
3. 按 Inspector 裡那條線右邊的 **Presets**，選 **Tail**。
4. 按鏈最上面的 **Preview**，在 Scene view 裡拖曳或轉動角色。尾巴會落在後面，晃過靜止姿勢，再慢慢停下來。它在動的時候可以改數值，改了會留著。按 **Stop Preview** 結束。

![左側 Scene view 裡的 Fig 左右移動，右側 YASP Manager 選取了 Tail 這條鏈。][editor-manager]

在 [YASP Manager](Packages/com.yank.yasp/Documentation~/zh-TW/manager.md) 把 **Test Motion** 設成 **Swing**，按 **Preview**。試著[邊預覽邊調低 Sway](Packages/com.yank.yasp/Documentation~/zh-TW/preview.md#在-yasp-manager-裡)，看看 Fig 每次換方向時，尾巴尖端怎麼晃。

[editor-manager]: Images/editor-manager.webp

接下來可以改這些：

| 你想要 | 改這個 |
|---|---|
| 晃得少一點 | 調低 **Sway** |
| 回來得快一點 | 調高 **Return** |
| 尾巴往下垂 | 稍微調高 **Gravity**，例如 0.1 |
| 最後一根骨頭也會動 | 把 **Tip Offset** 設到尾巴的末端 |
| 尾巴不要穿過腿 | 看下面 |

讓尾巴不要穿過腿：

1. 選取腿的骨頭，加上 **YASP > YASP Collider**。把 **Shape** 設成 **Capsule**，再調 **Radius**、**Height** 和 **Rotation** 讓它貼合腿。
2. 在鏈的 **Collision** 底下，把這個 collider 加進 **Colliders**。
3. 把鏈的 **Radius** 設成尾巴粗細的一半。是 0 的話，尾巴會穿過球和膠囊。

想一次幫整個身體放上 collider，用 **Tools > YASP > YASP Manager** 的 **Body** 分頁。見 [Collider](Packages/com.yank.yasp/Documentation~/zh-TW/colliders.md#body-分頁)。

預覽時改的會留著。Play Mode 裡改的不會，因為 Unity 不會保留。想留下在那裡調好的設定，用 **Presets > Save as New Preset…** 存起來，之後再套用。preset 裡沒有 Radius，要另外記下來。

也有包含以上全部的範例：在 Package Manager 選 YASP，從 **Samples** 匯入 **Tail**。範例 **Interaction** 有兩個會推開對方尾巴的角色、風，還能用滑鼠拉尾巴。

## 文件

[文件](Packages/com.yank.yasp/Documentation~/zh-TW/index.md)說明所有設定、抓取、風、一幀之內的順序、瞬移、已知的限制和腳本。

## 支持 YASP

YASP 是採用 MIT 授權的開源套件，商業專案也能免費使用。歡迎回報問題或提交 Pull Request。

如果你喜歡 YASP，歡迎在 GitHub 上給我一顆星，或在作品的致謝名單中寫上 **YASP by Yan-K Media Works**。這對我來說意義很大。

你也可以透過 [BOOTH](https://yan-k.booth.pm/) 贊助我的創作。

[MIT](LICENSE) © [Yan-K Media Works](https://Yan-K.tv/)
