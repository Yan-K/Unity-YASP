# YASP

[English](../index.md) | [日本語](../ja/index.md)

Unity 的骨骼物理和 constraint，支援 Unity 2022.3 以上。

安裝方法和第一條尾巴的做法，寫在 repo 的 README。想調整手感，可以直接看 [6 個 Edit Mode 操作示範](#在-edit-mode-調物理)。

| 頁面 | 內容 |
|---|---|
| [鏈](chains.md) | 會晃的骨頭：頭髮、裙子、尾巴 |
| [Collider](colliders.md) | 骨頭會碰到的東西，包含別的角色身上的，還有 YASP Manager 的 Body 分頁 |
| [Constraint](constraints.md) | 跟著別的物件動的物件 |
| [抓取和擺姿勢](grabbing.md) | 用手和滑鼠拉骨頭，還有會留下來的形狀 |
| [風](wind.md) | 吹在每一條鏈上的風 |
| [Animator 輸出](animator-output.md) | 跟著鏈變化的參數 |
| [YASP Manager](manager.md) | 角色的鏈、collider、constraint 和風的清單，一次修改好幾個，問題 |
| [預覽和 Scene view](preview.md) | 不進 Play Mode 也能動，也能在 YASP Manager 用測試動作、把手、提示 |
| [專案設定](project-settings.md) | 模擬在什麼時候跑、用哪一種時間 |
| [順序和瞬移](order-and-teleports.md) | 誰先誰後、突然的移動、關掉再打開、先跑幾秒、搭車、暫停 |
| [效能比較](performance.md) | 角色數量增加時，骨骼物理和 Parent constraint 的每幀耗時 |
| [已知的限制](known-limits.md) | 還沒有的功能，和可能出問題的地方 |
| [腳本](scripting.md) | 方法和事件，附範例，也有多人連線用的 |

所有元件都在 **Add Component > YASP** 底下。

![Fig 跳起再落地，尾巴和圍巾跟著擺動，慢慢停下來。][chains-demo]

飛鼠郵差 Fig 是這份手冊的原創角色。角色特寫在 Unity Player 執行 YASP 時錄製，再依每幀的位置和讀值加上骨架、輪廓和標示。

[chains-demo]: ../../../../Images/chains.webp

## 在 Edit Mode 調物理

選取角色，打開 **Tools > YASP > YASP Manager**，就能讓角色反覆做同一個動作，邊看邊調。下面的示範都錄自 Unity Editor。游標旁的黃圈表示按住滑鼠。

| 我想要… | 看 Fig 的操作示範 |
|---|---|
| 用同一個動作比較兩組設定 | [在 Swing 預覽中調低 Sway](preview.md#在-yasp-manager-裡) |
| 一次改好幾條鏈 | [一起設定尾巴和圍巾的半徑](manager.md#一次修改好幾個) |
| 找出尾巴穿過球的原因 | [篩出有問題的鏈，用 Set Radius 補上碰撞半徑](manager.md#問題) |
| 看著角色調整碰撞範圍 | [用 Edit YASP 拖曳球邊緣的把手](preview.md#調整球形-collider)（Shift+E） |
| 只加大一個關節的半徑 | [從 Value 切到 This bone](preview.md#只調一個關節)（Shift+E） |
| 試試骨頭放開後怎麼回彈 | [用 All Chains 拉住尾巴再放手](grabbing.md#在-scene-view-裡)（Shift+G） |

## 範例

在 Package Manager 選 YASP，再到 **Samples** 匯入。

- **Tail**：一條用 Parent constraint 接在移動的身體上的尾巴，會晃、會撞到球，還會改 Animator 的參數。
- **Interaction**：兩個角色互相走過對方。它們的身體是全域 collider，會把對方的尾巴推開。有風在吹，在 Play Mode 裡可以用滑鼠拉尾巴。拖曳時按右鍵，尾巴會留在那個形狀。
- **Timeline**：給 Timeline 用的標記，需要 Timeline 套件。Timeline 經過標記時，鏈會回到它們繞著晃的姿勢，沒有任何動作，適合鏡頭切換的時候。在標記上設 **Settle Seconds**，鏈還會先跑幾秒。把 **YASP Marker Receiver** 加到軌道綁定的物件上，例如角色的 Animator，再把 **YASP Reset Motion** 標記放到那條軌道上。Timeline 最上方的標記，則把 receiver 放在 Playable Director 上。它會重設那個物件和它底下所有的鏈，包含停用的。
