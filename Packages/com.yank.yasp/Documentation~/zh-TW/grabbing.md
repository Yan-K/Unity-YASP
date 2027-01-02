# 抓取和擺姿勢

手可以抓住鏈的一根骨頭並拉動它：可以是 **YASP Grabber**、滑鼠或腳本。手放開時，骨頭會晃回去。手放開並留下姿勢時，骨頭會維持手留下的形狀。

![兩條尾巴一起被拉高。放手後左邊晃回去，右邊維持抬起的姿勢，直到清除姿勢。][grabbing-demo]

左邊用 `Release` 放手。右邊用 `ReleaseAndPose` 留下姿勢，直到呼叫 `ClearPose`，尾巴才晃回去。

[grabbing-demo]: ../../../../Images/grabbing.webp

想先在 Edit Mode 試試手感，可以[直接在 Scene view 裡拉動鏈](#在-scene-view-裡)，不用改鏈的設定。

要在 Play Mode 裡抓住鏈，請在鏈的 [Options](chains.md#options) 打開 **Can Be Grabbed**。想讓它保留姿勢，再打開 **Can Be Posed**。這兩個選項預設都關著。允許抓取後，別的角色的手也能抓住這條鏈。

## 骨頭怎麼跟上

- 被抓住的關節會往手的位置去。從 root 到這個關節之間的骨頭，在搆得到的範圍內跟過去；關節底下的全部從它垂下來。
- **Grab Follow** 決定多快。1：每一幀關節都在手上。0：只靠 Return，和 Sway 或 Inertia 帶過去。
- 手太遠時，骨頭最多拉長到 **Stretch Limit** 允許的長度，停在離手最近的地方。它們不會自己放開。
- 過去的途中不會穿過 collider。限制照樣有效，而且比 collider 優先。
- 腳本[定住](scripting.md#定住骨頭setpin)的骨頭不會跟著手動。
- 好幾隻手可以抓同一條鏈的不同關節。一隻手去抓另一隻手正抓著的關節時，原本那隻手會放開。

## 擺姿勢

拖曳中按滑鼠右鍵，或腳本、事件呼叫 `ReleaseAndPose` 時，手會放開並留下姿勢。打開 **Can Be Posed** 時，從 root 到這個關節的骨頭會維持當時的形狀，之後就繞著這個形狀晃：

- 重力不會拉它們，但風還是會吹動它們。
- 限制留在原本的地方，所以反覆擺姿勢也不會讓骨頭轉過頭。
- 腳本呼叫 `ClearPose` 可以拿掉姿勢。骨頭會慢慢晃回靜止姿勢，不是一下子跳回去。
- 鏈停用再啟用，姿勢會保留。打開 **Reset On Disable** 時，停用就會拿掉姿勢。

沒有打開 Can Be Posed 時，放開並留下姿勢就和一般的放開一樣。

## YASP Grabber

放在手上。**Grabbing** 打開的期間，它抓著離它最近的骨頭。

| 設定 | 預設 | 範圍 | 作用 |
|---|---|---|---|
| **Radius** | 0.1 | 0 以上 | 骨頭的表面最遠可以離這個物件多遠，單位是公尺。 |
| **Grabbing** | 關 | | 打開的期間抓著最近的骨頭。關掉時放開。 |

- 只在 Grabbing 打開的那一刻抓。之後才靠近的骨頭不會被抓。
- 只抓一根骨頭，可以是任何打開 Can Be Grabbed 的鏈，別的角色的也可以。會移動這隻手本身的鏈不算。
- 關節和手保持相對的位置，所以手轉動時，它也跟著轉。
- Radius 和 Grabbing 可以做動畫，例如由角色的 Animator 控制。給 Inspector 的事件用，例如按鈕的事件，它還有 `Grab`、`Release` 和 `ReleaseAndPose` 三個方法。
- 元件停用時會放開。

## YASP Mouse Grabber

放在鏡頭上。在 Play Mode 裡，用滑鼠左鍵拖曳骨頭。骨頭在面向鏡頭的平面上移動。拖曳中按右鍵，放開並留下姿勢。

| 設定 | 預設 | 作用 |
|---|---|---|
| **Ignore UI** | 開 | 點在 UI 上不會拉到骨頭。 |

- 滑鼠要在骨頭的 大約 8 個像素之內。
- 專案用 Input System 套件時讀它的滑鼠，否則讀 Input Manager 的。
- UI 是 Unity UI 套件的 EventSystem 會把點擊送過去的東西：Canvas，以及場景裡有 EventSystem 時的 UI Toolkit 面板。沒有這個套件或沒有 EventSystem 時，每一次點擊都算。
- 已經抓住的骨頭，滑鼠移到 UI 上時也會繼續跟著。

## 在 Scene view 裡

想在 Edit Mode 試試尾巴放手後怎麼回彈，鏈上的 **Can Be Grabbed** 可以先不勾。

1. 選取角色，在 Scene view 工具列選 **Grab YASP Chain**（Shift+G）。預設會自動開始預覽。如果關了 **Auto Preview**，在鏈的 Inspector 按 **Preview**。
2. 在 Tool Settings 打開 **All Chains**。拉住 Fig 尾巴的白色尖端附近，上下拖曳再放手，看看尾巴怎麼擺回來。
3. 換成別的工具，**Auto Preview** 開始的預覽就會停止。如果是自己先按了 **Preview**，換工具後預覽會繼續。

![打開 All Chains 後，上下拉動 Fig 的尾巴再放手，尾巴隨即回彈。Inspector 裡的 Can Be Grabbed 一直沒有勾選。][editor-grab]

[editor-grab]: ../../../../Images/editor-grab.webp

**All Chains** 只影響預覽。進入 Play Mode 後，要抓的鏈仍需打開 **Can Be Grabbed**。見[預覽和 Scene view](preview.md#grab-yasp-chain)。

預覽中，鏈不會送出事件，`IsGrabbed` 也一直是 false。

## 手什麼時候會放開

遇到下面這些情況，手會自己放開：

- 另一隻手抓了同一個關節，
- 鏈或那根骨頭被停用或刪除，
- 關掉了 **Can Be Grabbed**，
- 抓著它的 YASP Grabber 或 YASP Mouse Grabber 被停用。

鏈因為改了東西而重建，或 root、角色換了父物件時，手會繼續抓著。姿勢這時也會保留。

瞬移不會移動手。角色身上的 YASP Grabber 會跟著角色過去。腳本的手會留在原地，請用 `MoveTo` 移動它，或放開。

## 腳本和多人連線

腳本可以抓、移動、放開，也可以讀出和套用姿勢。見[腳本](scripting.md#抓取和擺姿勢)。多人遊戲裡，要由腳本[分享抓著什麼、擺了什麼姿勢](scripting.md#多人同步分享抓取和姿勢)。
