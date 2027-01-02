# 已知的限制

## 還沒有的功能

- 骨頭或 collider 互相碰到時的事件。
- 網路同步。YASP 不會透過網路傳任何東西，但腳本可以分享抓著什麼、擺了什麼姿勢。見[腳本](scripting.md#多人同步分享抓取和姿勢)。
- 在 `Update` 或 `FixedUpdate` 裡跑。把 **Timing** 設成 **Manual**，就可以由腳本自己呼叫模擬。見[腳本](scripting.md#手動模擬)。

## 已知的限制

鏈和 collider：

- 又快又細的東西，可能在兩步之間穿過骨頭。把它加粗。
- 同時被好幾個 collider 推的骨頭，可能會稍微留在其中一個裡面。
- 限制比 collider 優先。限制可能把骨頭留在 collider 裡面，被手拉著的時候也是。
- 有 **Angle Limit** 而且可以伸縮的骨頭，重力或風拉它的方向和它被限制住的方向幾乎相反時，長度可能會一直小幅變動，底下的骨頭也會跟著動。
- **Detect Teleports** 分不出瞬移和真的很快。見[瞬移](order-and-teleports.md#瞬移)。
- 每秒低於 10 幀時，骨頭會動得比較慢，除非調高 **Max Steps Per Frame**。見[專案設定](project-settings.md)。
- [相連的角色](order-and-teleports.md#相連的角色)相隔好幾公里時，遠的那些角色的骨頭可能會抖動。
- Animator 所在的物件停用再啟用時，Unity 會把骨頭停住的姿勢當成它的預設值。打開 **Bones Are Animated** 時，在有 Write Defaults、但沒有這些骨頭曲線的狀態裡，骨頭會繞著那個姿勢晃；沒有 Write Defaults 時，會持續到第一個有曲線的狀態。請打開 **Reset On Disable**，或只停用再啟用 YASP Chain。
- 執行中把骨頭接到同一個角色的別處，YASP 不會發現。**Root** 或 **Constrained Object** 指定的物件也一樣，除非元件就在那個物件上。搬完骨頭後，在同一幀重新設定一次 **Ignored**，鏈就會重新讀取全部的骨頭：`chain.Ignored = chain.Ignored;`。constraint 則是把 `ConstrainedObject` 設成 null 再設回來。

全域 collider：

- 由鏈或別的角色移動的會慢一幀。手以 5 m/s 移動時，在每秒 60 幀下大約落後 8 cm。見[全域 collider](colliders.md#全域-collider)。
- 鏈的第一幀，它骨頭上的全域 collider 還碰不到任何東西。

抓取：

- 被抓住的鏈有很強的 Hinge 或 Polar 限制時，可能停在一個不是離手最近的姿勢。
- 手在兩個重疊的 collider 之間的縫裡時，骨頭會到兩者外面大約最近的地方。
- 沒有 EventSystem 時，YASP Mouse Grabber 分不出 UI Toolkit 的面板和場景，點在面板上也會拉到骨頭。

Constraint：

- 動畫只能改前 16 個來源。
- 來源經過 Aim 或 Look At constraint 的物件正上方或正下方時，物件可能突然轉一圈。見 [Aim](constraints.md#aim)。
- 三個以上的 constraint 繞成一圈互相跟隨，而且有一段時間權重全部大於 0 時，例如一個淡出、另一個同時淡入，物件在這段時間的第一幀或最後一幀可能會跳一下。見[Constraint 和鏈](order-and-teleports.md#constraint-和鏈)。

沒有人看到的角色：

- Pause When Invisible 把 Scene view 的鏡頭、和只畫影子的鏡頭，都算成看得到角色。見 [Pause When Invisible](order-and-teleports.md#pause-when-invisible)。
- Animator 的 Culling Mode 不是 Always Animate 時，角色再被看到的第一幀，動畫片段會動到的骨頭沒有晃動。見[略過看不見的角色](order-and-teleports.md#略過看不見的角色)。
