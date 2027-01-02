# 預覽和 Scene view

## 預覽

鏈、collider 和 constraint 最上面的 **Preview** 按鈕，可以不進 Play Mode 就讓整個角色動起來。在 Scene view 裡拖著角色走，邊動邊改設定。場景裡什麼都不會被改，除了你改的設定：那些會留著。按 **Stop Preview** 結束。

![Unity Scene view 裡，綠色球把 Fig 的尾巴推開。右側 Inspector 顯示正在預覽的 YASP Chain。][editor-preview]

在 Edit Mode 移動 collider，就能看到鏈在哪裡碰到它。綠色線框和藍色關節是 YASP 的 Gizmo。Fig 的示範場景另外加了半透明球面，方便看清碰撞位置。

[editor-preview]: ../../../../Images/editor-preview.webp

還可以[用 YASP Manager 重複播放動作](#在-yasp-manager-裡)、[調整球的大小](#調整球形-collider)、[只改一個關節的半徑](#只調一個關節)，或[拉住尾巴再放手](grabbing.md#在-scene-view-裡)。

遇到下面這些情況，預覽會停止，並把骨頭放回去：

- 選取了不屬於這個角色的東西（選著 **Grab YASP Chain**，或預覽是從 YASP Manager 開始的時候除外），
- 關閉 YASP Manager，或在視窗裡換了 root object（預覽是從那裡開始的時候），
- 刪除了角色，
- 進入 Play Mode，
- 關閉場景，或打開、關閉 prefab，
- 改了腳本，Unity 重新載入它們，
- 關閉 Unity。

發生錯誤時也會停止。Console 會說明哪裡出錯。

存檔不會停止預覽。存進檔案的是預覽之前的姿勢。

其他工具要自己移動角色時，可以[暫停預覽](scripting.md#暫停預覽)。Inspector 和 YASP Manager 會顯示 `Preview paused by` 和那個工具的名稱。按 **Preview** 還是可以開始。

預覽中：

- 正在模擬的骨頭，包含鏈的 root，都不能編輯。改了會馬上被改回去。請移動它們上面的物件，或整個角色。
- 同時只能有一個預覽。Animation 視窗或 Timeline 正在預覽時不能開始；這個預覽停止之前，Animation 視窗也不能預覽或錄製。
- **Duplicate**（Ctrl+D）複製出來的是預覽之前的姿勢。複製貼上則不是，其他讀取場景的工具也可能讀到預覽中的姿勢。做這些事之前先停止預覽。
- YASP Animator Output 不會寫入 Animator。
- 風、Settle Seconds、Pause When Invisible 和 Movement Base 的作用和 Play Mode 一樣。Settle Seconds 在預覽開始時生效。
- **Grab YASP Chain** 可以用滑鼠拉骨頭。見下面。

### 在 YASP Manager 裡

選取角色，打開 **Tools > YASP > YASP Manager**。只要指定了 **Root Object**，每個分頁下方都會出現預覽控制項。

想比較兩組設定，可以讓角色反覆做同一個動作。在 **Chains** 選 Tail，把 **Test Motion** 設成 **Swing**，按 **Preview**。在 **Motion** 裡，確認 **Mode** 是 **Simple**，再把 **Sway** 從 0.8 拉到 0.17。比較 Fig 每次換方向時，尾巴的白色尖端會甩多遠。

![Fig 左右移動，調低 Sway 後尾巴擺動的幅度變小。停止預覽時，Fig 回到原本的姿勢，Sway 保留在 0.17。][editor-tuning]

[editor-tuning]: ../../../../Images/editor-tuning.webp

再按一次 **Preview**，Fig 會回到原本的姿勢，**Sway** 仍是 0.17。想從同一個姿勢開始比較，預覽中每次改完數值就按 **Restart**。動作太快看不清楚時，可以把 **Speed** 調低。

- **Preview** 開始和停止預覽。在分頁裡的修改直接寫進元件，所以預覽馬上看得到，而且會留著。
- **Grab** 選 **Grab YASP Chain**；已經選著時，換回之前的工具。打開 **Auto Preview** 時，工具會開始視窗的 root object 的預覽，而不是選取的角色，換成別的工具時再停掉。已經在跑的預覽照原樣使用。
- **Restart** 從靜止的姿勢重新開始預覽，不會停止。
- **Speed**：預覽跑多快，從 0 到 2。1 是和時間一樣快，0 是停住不動。
- **Test Motion** 在預覽中讓 root object 動，鏈就會晃。什麼都不會留在場景裡。
  - **Swing**：左右移動。
  - **Turn**：繞著它的上方軸轉，左右各 60°。
  - **Bounce**：上下移動。
  - **Animator Controller**：播放旁邊指定的 controller，例如走路或跳舞，不含 root motion。只有它的 clip 有動到的骨頭姿勢會傳到角色身上。Blend shape、開關物件和它動到的其他東西都維持原樣。State Machine Behaviour 和 Animation Event 不會執行。
- 把 **Show in Scene View** 設成 **None**，就能像示範中一樣藏起藍色線框，看清角色的輪廓。見 [Scene view](#scene-view)。

![Swing 讓 Fig 左右移動，Turn 讓身體轉向，Bounce 則上下移動。][preview-demo]

圖中從左到右是用 Unity Player 重現的 **Swing**、**Turn** 和 **Bounce**。為了讓三個動作同步循環，示範時調整了節奏。

[preview-demo]: ../../../../Images/preview.webp

從這裡開始的預覽，選取別的東西時會繼續跑。關閉視窗，或清掉 root object、換成頂端物件不同的 root object 時才停止。視窗開著時，Speed 和 Test Motion 會改變視窗的 root object 的預覽，從別的地方開始的也一樣。

Swing、Turn 和 Bounce 移動 root object，Animator Controller 移動它動到的骨頭。預覽中這些都不能移動，和正在模擬的骨頭一樣。

## Scene view

選取的元件會畫出它們的骨頭、限制、collider 和來源。選取的鏈還會畫出它會碰到的全域 collider，選取的 YASP Grabber 會用一個球畫出 Radius。可以用 YASP Manager 最下面（有 root object 時）或 **Edit > Preferences > YASP** 裡的 **Show in Scene View** 改成：

- **Selected** 只畫選取的元件，這是預設值。
- **All** 全部都畫。在鏈和 collider 之間切換選取時，可以同時看到兩邊的線框。
- **None** 藏起線框，方便觀察角色的輪廓。使用 **Edit YASP** 時，仍會畫出選取的形狀。

看不到線框時，確認 Scene view 的 Gizmos 已打開，並選 **Selected** 或 **All**。Tool Settings 裡的選項會隨目前的工具改變。

### Edit YASP

想用滑鼠改設定，在 Scene view 的工具裡選 **Edit YASP**，或在 Scene view 裡按 Shift+E。它的圖示是紫色的鏈和鉛筆。它作用在選取物件所在的角色：角色的鏈、collider 和 constraint 會顯示小點。點一個就出現它的把手：

| 點 | 可以拖曳什麼 |
|---|---|
| 鏈的關節 | 那根骨頭的 Radius、限制和 Tip Offset。點另一個關節換另一根骨頭。 |
| collider | 位置、旋轉、半徑和高度 |
| constraint | 它的偏移。Parent constraint 上，點一個來源換另一個。 |

選取的元件也會出現把手。沒點到小點或把手時什麼都不會變，選取會留著。要換角色，在 Hierarchy 選另一個角色。還沒選取有 YASP 元件的東西時，點擊照 Unity 平常的方式選取，所以可以直接點 Scene view 裡的角色。

Tool Settings overlay 裡有：

- **Chains**、**Colliders** 和 **Constraints**：哪些要顯示小點和把手。一開始都打開。
- **Sync Selection**：點小點時也選取它的物件。一開始打開。YASP Manager 有同一個選項。
- **Drag changes**：拖曳鏈的半徑和限制時改什麼。
  - **Value**：設定的數值。有曲線時整條鏈都會變。這是預設值。
  - **This bone**：透過曲線改這根骨頭的設定。第一次拖曳會打開曲線，並在每根骨頭放一個 key，所以它上面和下面的骨頭，值不會變。其他分支上，從 root 算起同一層的骨頭共用這個 key，會一起變。想分開改，就讓每個分支各用一條鏈。

#### 調整球形 collider

先確認球在鏈的 **Colliders** 清單裡，按 **Preview**，再選 **Edit YASP**（Shift+E）。在 Tool Settings 關掉 **Chains**，把關節的把手藏起來，保留 **Colliders**。

點球心的綠點。**Sync Selection** 開著時，Inspector 會切換到這顆球。拖曳球邊緣的綠色方塊，看看球的 **Radius** 怎麼變，球變大時又是從哪裡開始把 Fig 的尾巴頂起來。

![在 Edit YASP 關掉 Chains，隱藏關節把手。預覽中把球邊緣的方塊往外拖再拉回來，尾巴就跟著抬起、落下。][editor-collider]

[editor-collider]: ../../../../Images/editor-collider.webp

#### 只調一個關節

尾巴中間比較粗，可以只把那一節的碰撞半徑加大。選取 Tail，切到 **Edit YASP**（Shift+E），在 Tool Settings 打開 **Chains**。點尾巴中間的一個關節，拖曳旁邊的藍色方塊。

- **Drag changes** 選 **Value** 時，整條鏈的藍色線框都會變粗。
- 改選 **This bone**，再拖一次同一個把手。這次只有 Fig 尾巴上那個關節的藍圈變大，Inspector 裡的 **Radius** 曲線也在對應的位置隆起。

![第一次拖曳時，整條尾巴的藍圈都變大。切到 This bone 再拖，只有選取的關節變粗，半徑曲線出現一個波峰。][editor-this-bone]

[editor-this-bone]: ../../../../Images/editor-this-bone.webp

### Grab YASP Chain

在 Scene view 工具列選紫色的鏈和箭頭，或按 Shift+G。只要鏈開了 **Can Be Grabbed**，就能在預覽中或 Play Mode 裡拖曳骨頭。拖曳時按右鍵會放手並留下姿勢，這個姿勢不會存檔。也可以[不改鏈的設定，直接在預覽裡試拉](grabbing.md#在-scene-view-裡)。

Tool Settings overlay 裡的 **Auto Preview** 一開始是打開的：選這個工具時會開始選取角色的預覽，換成別的工具時再停掉這個預覽。已經在跑的預覽照原樣使用，換工具後也繼續跑。工具還沒開始過預覽時，選取一個角色就會開始。Play Mode 結束後，如果還選著這個工具，會再開始預覽。

旁邊的 **All Chains** 打開時，預覽中也能拉沒有打開 **Can Be Grabbed** 的鏈，不用先改元件就能試手感。一開始是關著的。放開並留下姿勢仍然要打開 **Can Be Posed**。它不影響 Play Mode（這時是灰色的）和遊戲。

選著這個工具時，選取別的東西不會停止預覽，沒點到骨頭時什麼都不會變。沒有預覽、也不在 Play Mode 時，點擊照 Unity 平常的方式選取，所以可以直接點 Scene view 裡的角色。

在 **Edit > Shortcuts** 的 **YASP** 底下可以改快捷鍵。

## 設定提示

Inspector 最上面那一列會指出問題，例如來源被刪除了。它用琥珀色的幾個字說哪裡不對，後面是還有幾個問題，例如「+2」。滑鼠移到上面會顯示全部問題的完整說明。點一下會在那一列下面列出全部，附上 **Set Radius**、**Set Tip Offset**、**Activate** 之類的按鈕和問題相關的物件，再點一下收起來。YASP Animator Output 沒有 Preview，所以提示在 **Parameters** 標題那一列、名稱右邊，點一下會在那一列下面列出全部。在 [YASP Manager](manager.md#問題) 裡，改由清單每一列的 ⚠，和分頁最下面那一行顯示，那一行是選取的元件的問題。可以在 **Edit > Preferences > YASP** 用 **Show Setup Hints** 關掉提示。關掉以後，YASP Manager 還是會顯示 ⚠ 和有幾列有問題。
