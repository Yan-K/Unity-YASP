# YASP Manager

[English](../manager.md) | [日本語](../ja/manager.md)

**Tools > YASP > YASP Manager** 會打開一個視窗，處理一個物件和它底下全部的 YASP 元件，例如一個角色。打開前先選取角色或它的任何一部分，或是把物件拖進 **Root Object**，或拖到視窗裡清單的 Inspector 和 Body 的欄位以外的任何地方：拖進來的物件就是 root object。有 root object 時，旁邊的 **×** 會清掉它。沒有 root object 時，分頁會列出所有開著的場景裡的元件，或打開中的 prefab 裡的元件。

**Chains**、**Colliders** 和 **Constraints** 列出 root object 的鏈、collider 和 constraint。**Wind** 列出所有開著的場景裡的風，因為風會吹在每個角色上。**Body** 幫角色的身體放上 collider，見 [Collider](colliders.md#body-分頁)。視窗下面的預覽只有在有 root object 時才會出現，寫在 [預覽和 Scene view](preview.md)。

Grabber、Mouse Grabber 和 Animator Output 不會列出來。

![左側 Scene view 裡的 Fig 左右移動，右側 YASP Manager 選取了 Tail 這條鏈。][editor-manager]

在 Unity Editor 把 **Test Motion** 設成 **Swing**，**Show in Scene View** 設成 **All**。看看 Fig 換方向時，尾巴尖端怎麼動。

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

清單下面或右邊是選取的元件的 Inspector。在那裡改，會一次改全部，和在 Inspector 選了好幾個物件時一樣。每一種 constraint 有自己的 Inspector，標題寫種類和選了幾個，例如「Aim Constraint (2)」。長度不同的清單，例如鏈各自有不同 collider 的 **Colliders**，在那裡不能一起改。要用 Inspector 上面的按鈕：

- **Chains**：
  - **Presets** 把一個 preset 套用到每一條選取的鏈。每條鏈保留自己的 **Radius**。**Save as New Preset…** 把一條選取的鏈的設定存起來。
  - **Add Collider** 把一個 collider 加進每一條選取的、還沒有它的鏈的 **Colliders**。可以選的是視窗的 root object 和那些鏈的角色身上的 collider。打勾：每一條選取的鏈都已經有它。
  - **Remove Collider** 把一個 collider 從每一條選取的鏈的 **Colliders** 拿掉。**Missing** 拿掉 collider 已經被刪掉的項目，**None** 拿掉空的項目。
- **Colliders**：**Add to Chains** 把選取的 collider 加進一條鏈，選 **All Chains** 則加進列出來的每一條鏈：視窗的 root object 和那些 collider 的角色身上的鏈。打勾：那條鏈已經全部都有。
- **Wind**：視窗最下面的 **Add Wind**，在場景的最上層、Scene view 看著的地方，加一個有 YASP Wind 的物件，並選取它的列。在打開中的 prefab 裡，會放在 prefab 的根物件底下。

一次修改好幾個，Undo 也只要一步。

## 問題

有問題的列會顯示 ⚠。滑鼠移到上面會顯示哪裡不對。分頁最下面會有一行，顯示有幾列有問題，例如「2 problems」。那裡的 **Show** 只列出那些列，搜尋框旁邊的 **Show All** 再列出全部。

選取有問題的列時，那一行會用幾個字說它哪裡不對，後面是還有幾個問題，例如「+2」。YASP 能修正的，會有一個按鈕，例如 **Set Radius** 或 **Set Tip Offset**，按了會修改選取的元件。點那段文字或 ⌃，會在那一行上面列出全部問題的完整說明，附上按鈕和問題相關的物件。**×** 會關掉那一行，直到再點一列。

這些問題就是 Inspector 的[設定提示](preview.md#設定提示)，再加上一項：不是 **Global**、也沒有任何鏈把它放進 **Colliders** 的 collider，因為沒有東西會碰到它。場景裡的任何鏈都算，包含別的角色的。Inspector 視窗也會提示。
