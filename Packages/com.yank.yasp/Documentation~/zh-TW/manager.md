# YASP Manager

[English](../manager.md) | [日本語](../ja/manager.md)

選取角色的任何一部分，打開 **Tools > YASP > YASP Manager**。不用在 Hierarchy 裡一根一根找骨頭，就能[一次改好幾條鏈](#一次修改好幾個)，也能[找出有問題的元件](#問題)。

**Root Object** 決定清單的範圍。把物件拖進這個欄位，就能處理它和它底下的元件。也可以拖到視窗裡其他地方，清單的 Inspector 和 Body 的欄位除外。按旁邊的 **×** 清空欄位，就會列出所有開著的場景裡的元件，或打開中的 prefab 裡的元件。

**Chains**、**Colliders** 和 **Constraints** 列出 root object 的鏈、collider 和 constraint。**Wind** 列出所有開著的場景裡的風，因為風會吹在每個角色上。**Body** 幫角色的身體放上 collider，見 [Collider](colliders.md#body-分頁)。視窗下面的預覽只有在有 root object 時才會出現，寫在 [預覽和 Scene view](preview.md)。

Grabber、Mouse Grabber 和 Animator Output 不會列出來。

![左側 Scene view 裡的 Fig 左右移動，右側 YASP Manager 選取了 Tail 這條鏈。][editor-manager]

把 **Test Motion** 設成 **Swing**，**Show in Scene View** 設成 **All**，再按 **Preview**。看看 Fig 換方向時，尾巴尖端怎麼動。也可以[邊預覽邊調整擺動幅度](preview.md#在-yasp-manager-裡)。

[editor-manager]: ../../../../Images/editor-manager.webp

## 清單

- 清單上面的搜尋框：名稱、路徑、種類和形狀裡沒有每一個搜尋字詞的列，會被藏起來。旁邊顯示有幾個，有被藏起來的時候像是「3 of 12 chains」。
- 每一列顯示物件的名稱，後面用灰字顯示它上面的物件，從 root object 往下。Constraint 還會用括號顯示種類，例如 (Parent) 或 (Aim)，collider 會顯示形狀，例如 (Sphere)。
- 每一列最前面的勾選框，切換那個元件的開關，和 Inspector 裡名稱旁邊的勾選框一樣。選取的列的勾選框，會一次切換全部選取的，包含被搜尋藏起來的。選取不會變。
- 現在沒有作用的列會變淡。勾著卻沒有作用時，會寫出原因：**Object Off** 是它的物件或上層物件關著；**Active Off** 是 constraint 的 **Active** 關著；**Newer Version** 是較新版本的 YASP 存的。
- 選取列的方式和其他清單一樣：點擊、Ctrl（macOS 是 Cmd）、Shift、↑、↓ 和 Ctrl+A。被搜尋藏起來的列，仍然保持選取。
- **Find** 選取那一列的物件，並在 Scene view 裡顯示它。
- 視窗最下面的 **Sync Selection** 開著時，點清單也會在 Hierarchy 選取它們的物件；在 Hierarchy 或用 Edit YASP 選取物件，也會選取它們的列。選取的東西不在清單裡時，列的選取不變。一開始是開的，和 **Edit YASP** 的 Tool Settings 裡是同一個選項。
- Scene view 的工具是 **Edit YASP** 時，點一列會讓它處理視窗的 root object。Sync Selection 關著時，點的那列會在那裡顯示它的把手。

## 清單的位置

視窗至少 720 px 寬時，清單在左邊，選取的列的 Inspector 在它右邊。比較窄時，清單在上面，Inspector 在下面。沒有選取時，清單佔滿整個分頁。視窗右上角的 ⋮ 可以設定，所有清單、所有專案共用：

- **List on Left When Wide**，一開始的設定：如上。
- **List on Top**：一直在上面，視窗寬也一樣。
- **List on Left**：一直在左邊，視窗窄也一樣。

## 一次修改好幾個

在 **Chains** 點 Tail，再按住 Shift 點 Scarf。**Collision > Radius** 顯示一條橫線，代表兩條鏈原本的值不同。輸入一次 0.08，尾巴和圍巾上的藍色線框就會一起變大。再分別點兩列，看看兩邊的值。

![在 YASP Manager 同時選取 Tail 和 Scarf，把半徑一起改成 0.08。Fig 尾巴和圍巾上的藍色線框跟著變大。][editor-batch]

[editor-batch]: ../../../../Images/editor-batch.webp

把 **Show in Scene View** 設成 **All**，切換選取的列時就能一直看到兩條鏈的線框。調整很多束頭髮時，可以搜尋它們共同的上層物件名稱，再選取要改的列。搜尋藏起來的列仍會保持選取，動手前可以先清空搜尋框，確認選取範圍。

清單下方或右側的 Inspector 會一起修改選取的元件。每一種 constraint 有自己的 Inspector，標題寫種類和選了幾個，例如「Aim Constraint (2)」。如果每條鏈的 **Colliders** 數量不同，想一起增減 collider，就用 Inspector 上面的按鈕。

- **Chains**：
  - **Presets** 把一個 preset 套用到每一條選取的鏈。每條鏈保留自己的 **Radius**。**Save as New Preset…** 把一條選取的鏈的設定存起來。
  - **Add Collider** 把一個 collider 加進每一條選取的、還沒有它的鏈的 **Colliders**。可以選的是視窗的 root object 和那些鏈的角色身上的 collider。打勾：每一條選取的鏈都已經有它。
  - **Remove Collider** 把一個 collider 從每一條選取的鏈的 **Colliders** 拿掉。**Missing** 拿掉 collider 已經被刪掉的項目，**None** 拿掉空的項目。
- **Colliders**：**Add to Chains** 把選取的 collider 加進一條鏈，選 **All Chains** 則加進列出來的每一條鏈：視窗的 root object 和那些 collider 的角色身上的鏈。打勾：那條鏈已經全部都有。
- **Wind**：視窗最下面的 **Add Wind**，在場景的最上層、Scene view 看著的地方，加一個有 YASP Wind 的物件，並選取它的列。在打開中的 prefab 裡，會放在 prefab 的根物件底下。

一次修改好幾個，Undo 也只要一步。

## 問題

球已經在 **Colliders** 清單裡，Fig 的尾巴卻還是穿過去。這次是因為鏈的 **Radius** 是 0。

1. 在 **Chains** 分頁下方，按問題數量旁邊的 **Show**，只列出有 ⚠ 的元件。點 Tail。
2. 開始 **Preview**，按 **Set Radius**，球就會把尾巴推開。再依照尾巴的粗細微調建議值。
3. 問題解決後，這一列會從篩選結果消失。按搜尋框旁的 **Show All** 就能再看到它。

![用 Show 找到 Tail，按 Set Radius 把鏈的半徑從 0 改成 0.041，球隨即推開 Fig 的尾巴。][editor-fix-radius]

[editor-fix-radius]: ../../../../Images/editor-fix-radius.webp

把滑鼠移到任一列的 ⚠ 上，就能看到哪裡有問題。如果選取 Tail 時分頁下方已顯示 **Radius is 0**，就可以直接按 **Set Radius**。

選取有問題的列時，那一行會用幾個字說它哪裡不對，後面是還有幾個問題，例如「+2」。YASP 能修正的，會有一個按鈕，例如 **Set Radius** 或 **Set Tip Offset**，按了會修改選取的元件。點那段文字或 ⌃，會在那一行上面列出全部問題的完整說明，附上按鈕和問題相關的物件。**×** 會關掉那一行，直到再點一列。

這些問題就是 Inspector 的[設定提示](preview.md#設定提示)，再加上一項：不是 **Global**、也沒有任何鏈把它放進 **Colliders** 的 collider，因為沒有東西會碰到它。場景裡的任何鏈都算，包含別的角色的。Inspector 視窗也會提示。
