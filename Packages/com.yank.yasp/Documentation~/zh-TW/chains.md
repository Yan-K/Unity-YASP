# 鏈

**YASP Chain** 會讓一根骨頭和它底下的所有骨頭晃動。一整條尾巴或一撮頭髮，只要在第一根骨頭上放一個就夠了。

![Fig 跳起再落地，尾巴和圍巾跟著擺動，慢慢停下來。][chains-demo]

[chains-demo]: ../../../../Images/chains.webp

骨頭繞著靜止姿勢晃。靜止姿勢就是鏈第一次啟用時骨頭的姿勢。見[順序和瞬移](order-and-teleports.md#關掉再打開)。

Inspector 中間有一條線。線上面是只屬於這條鏈的設定：骨頭、**Collision** 和 **Options**。線下面是 preset 會套用的設定：**Motion**、**Limits**、**Stretch** 和 **Grab**。見 [Presets](#presets)。

## Bones

| 設定 | 預設 | 作用 |
|---|---|---|
| **Root** | None | 鏈的第一根骨頭。None：這個物件。 |
| **Ignored** | 空 | 不要動的骨頭，連同它底下的全部。它們維持原本的姿勢，跟著上面的骨頭走。不要把第一根骨頭放進來，改把 Root 設成下一根。 |
| **Exclude Other Chains** | 開 | 下面另外有鏈的骨頭交給那條鏈。關掉時兩條鏈都會動它們。 |
| **Tip Offset** | 0, 0, 0 | 最末端的骨頭在哪裡結束，用它自己的本地座標。0：沒有長度，所以不會轉。只有一根骨頭的鏈一定要設。 |
| **Branch Mode** | Still | 一根骨頭有好幾個子物件時怎麼動。 |

Branch Mode：

- **Still**：這根骨頭停在靜止姿勢，每個子骨頭各自動。
- **First Child**：跟著第一個子骨頭動。
- **Average**：跟著所有子骨頭的平均動。

沒有骨頭能動時，例如只有一根骨頭的鏈，Inspector 最上面那一列會提示。點一下它，下面的 **Set Tip Offset** 會把 Tip Offset 設到最後一根骨頭大概結束的地方：沿著從父物件過來的方向，再走一樣長。猜得不對時，用 [Edit YASP](preview.md#edit-yasp) 拖曳末端。

## Collision

| 設定 | 預設 | 範圍 | 作用 |
|---|---|---|---|
| **Radius** | 0 | 0 以上 | 越大，骨頭越粗，單位是套用骨頭縮放之前的公尺。0：骨頭會穿過球和膠囊，除非打開 **Keep Inside**。 |
| **Colliders** | 空 | | 骨頭會碰到的東西。全域 collider 不用放進來。 |
| **Global Colliders** | 開 | | 也會碰到場景裡所有打開 **Global** 的 collider，包含別的角色身上的。不會碰到這條鏈自己骨頭上的。 |

見 [Collider](colliders.md) 和[全域 collider](colliders.md#全域-collider)。

Radius 是 0、而鏈可能碰到球或膠囊時，Inspector 最上面那一列會提示。點一下它，下面的 **Set Radius** 會把 Radius 設成骨頭平均長度的五分之一。接著可以[在 Scene view 只調一個關節](preview.md#只調一個關節)，或[一次設定好幾條鏈的半徑](manager.md#一次修改好幾個)。

## Options

| 設定 | 預設 | 作用 |
|---|---|---|
| **Can Be Grabbed** | 關 | YASP Grabber、滑鼠和腳本可以抓住它的骨頭，別的角色的也可以。關掉時會放開。見[抓取和擺姿勢](grabbing.md)。 |
| **Can Be Posed** | 關 | 手放開並留下姿勢時，骨頭維持手留下的形狀。關掉時保留鏈現在的姿勢，但不會再有新的。 |
| **Bones Are Animated** | 關 | 繞著動畫的姿勢晃，而不是靜止姿勢。有 Animator 或腳本在動這些骨頭時打開。關掉時，鏈會蓋掉它們的動作，但第一根骨頭還是可以放到別的地方。見[移動第一根骨頭](order-and-teleports.md#移動第一根骨頭)。 |
| **Settings Are Animated** | 關 | 每一幀重新讀設定。動畫會改設定時才需要。腳本不需要。 |
| **Reset On Disable** | 關 | 鏈停用時，把骨頭放回靜止姿勢。關：骨頭停在原地，重新啟用時再晃回去。 |
| **Settle Seconds** | 0 | 鏈啟用時，先在原地跑這麼久，再顯示出來，可以設 0 到 10 秒。這樣骨頭就不會在鏡頭前才慢慢垂下來。0：關。見[先跑幾秒](order-and-teleports.md#先跑幾秒)。 |
| **Pause When Invisible** | 關 | 角色的 Renderer 全部超過半秒沒被看到時，骨頭停在原地。Animator 的 Culling Mode 是 Cull Update Transforms 時省最多時間。見 [Pause When Invisible](order-and-teleports.md#pause-when-invisible)。 |
| **Detect Teleports** | 開 | 上面有東西移動得比 Teleport Speed 快時，骨頭直接跟過去。見[順序和瞬移](order-and-teleports.md#瞬移)。 |
| **Teleport Speed (m/s)** | 30 | 越大，越多移動算成動作，會讓骨頭晃。越小，越多移動算成瞬移。不能小於 0。 |
| **Movement Base** | None | 角色搭乘的車子、電梯或其他東西。它的移動和轉動不會讓骨頭晃。見 [Movement Base](order-and-teleports.md#movement-base)。 |

## Presets

線右邊的 **Presets** 把線下面的所有設定存成一個檔案，再套用到別的鏈。線上面的都不在裡面，包括 **Radius**，因為別的角色的骨頭粗細不一樣，所以套用 preset 時鏈的 Radius 維持原樣。腳本用 `YaspPreset.ApplyTo` 也一樣，見[腳本](scripting.md#presets)。鏈拿到的是一份複本，之後改檔案不會影響鏈。preset 的 Inspector 和線下面一樣。也可以用 **Assets > Create > YASP > Chain Preset** 建立。

YASP 附了四個，在選單的最上面。都用 Simple，限制是圓錐：

| Preset | 適合 | 動起來的樣子 |
|---|---|---|
| **Hair** | 往下垂的髮束 | 晃幾下。頭傾斜時會往下垂，沒傾斜時維持原本的形狀。 |
| **Tail** | 往外伸的長鏈 | 落後很多，會晃一陣子 |
| **Skirt** | 繞著腰的鏈，裙子的每一片一條 | 幾乎不會來回晃。腰傾斜時會往下垂，沒傾斜時維持原本的形狀。 |
| **Ears** | 立起來的短鏈 | 很快回來，小小晃幾下 |

它們只是起點：套用一個，改鏈的設定，再用 **Save as New Preset…** 存成自己的 preset。專案裡的 preset 在選單裡排在 YASP 附的下面。從 npm 或用 Git 安裝時，YASP 附的檔案不能改。

## Motion

![同一次跳躍，左邊的 Sway 是 0，右邊是 0.52。右邊的尾巴晃得比較久。][sway-demo]

留意落地後的尾巴尖端。左右兩邊只有尾巴的 **Sway** 不同。在 YASP Manager 裡可以[重複同一個動作，邊看邊調 Sway](preview.md#在-yasp-manager-裡)。

[sway-demo]: ../../../../Images/sway.webp

| 設定 | 預設 | 範圍 | 作用 |
|---|---|---|---|
| **Mode** | Simple | | Simple 用 Sway。Advanced 用 Inertia 和 Stiffness。 |
| **Return** | 0.5 | 0 到 1 | 越大，骨頭回到靜止姿勢越快。0：不會回去，Gravity 也沒有作用。 |
| **Sway** | 0 | 0 到 1 | 越大，來回晃得越久。0：直接回去，不會晃。只有 Simple 有。 |
| **Inertia** | 0 | 0 到 1 | 越大，骨頭留住越多原本的動作，晃得越久。只有 Advanced 有。 |
| **Stiffness** | 0 | 0 到 1 | 越大，骨頭越想維持它在世界裡的方向，轉得越慢。1：完全不轉。只有 Advanced 有。 |
| **Steadiness** | 0 | 0 到 1 | 越大，骨頭越不理會外面帶來的動作。1：完全不理。 |
| **Steady Mode** | All | | Steadiness 要去掉哪些動作。 |
| **Gravity** | 0 | -1 到 1 | 越大，骨頭垂得越低。1：直直往下。小於 0：往上。 |
| **Gravity Falloff** | 0 | 0 到 1 | 越大，骨頭和靜止姿勢同一個朝向時，重力越小。1：這時完全沒有重力，只有角色傾斜時形狀才會變。骨頭的縮放不均勻時會留下一點，骨頭還是可能稍微下垂。 |
| **Wind** | 1 | 0 到 1 | 越大，骨頭越受 YASP Wind 影響。0：完全不受影響。場景裡沒有 YASP Wind 時沒有差別。見[風](wind.md)。 |

Steady Mode：

- **All**：root 的父物件所有的動作，包含轉動。
- **Locomotion**：只算 Hierarchy 最上層物件在場景裡的移動，不含轉向。轉身和動畫還是會讓骨頭晃。角色放在別的物件底下、而只有角色自己在動時，這個選項什麼都不會去掉。

Gravity 是從靜止姿勢往正下方走一部分的路，不是加速度。Return 和 Sway 不會改變骨頭最後停在哪裡。

## Limits

| 設定 | 預設 | 範圍 | 作用 |
|---|---|---|---|
| **Mode** | None | | 限制的形狀。 |
| **Angle Limit** | 180 | 0 到 180 | 越大，骨頭能離限制的中心越遠，單位是度。 |
| **Side Angle Limit** | 180 | 0 到 180 | 同上，但是往側面。只有 Polar 有。 |
| **Pitch** | 0 | -180 到 180 | 讓限制繞著骨頭本地的 X 軸轉。 |
| **Yaw** | 0 | -180 到 180 | 讓限制繞著骨頭本地的 Y 軸轉。 |
| **Roll** | 0 | -180 到 180 | 讓限制繞著骨頭本地的 Z 軸轉。 |

Mode：

- **None**：不限制。
- **Cone**：每個方向的角度都一樣。
- **Hinge**：只能在一個平面上轉，像膝蓋。
- **Polar**：在 Hinge 的平面上一個角度，往側面另一個角度。

沒有設 Pitch、Yaw、Roll 時，限制的中心就是靜止姿勢。限制比 collider 優先：限制可能把骨頭留在 collider 裡面。

## Stretch

| 設定 | 預設 | 範圍 | 作用 |
|---|---|---|---|
| **Stretch Limit** | 0 | 0 以上 | 越大，骨頭能拉得越長。1：兩倍長。 |
| **Squash Limit** | 0 | 0 到 1 | 越大，骨頭能縮得越短。0.5：一半長。 |
| **Stretch Response** | 0 | 0 到 1 | 越大，動作越會把骨頭拉長和壓短。0：只有 collider 會。 |

Collider 只會讓骨頭變短，所以 Stretch Limit 要搭配一點 Stretch Response。

## Grab

| 設定 | 預設 | 範圍 | 作用 |
|---|---|---|---|
| **Grab Follow** | 0.5 | 0 到 1 | 越大，被抓住的關節越快到手的位置。1：一直在手上，在骨頭搆得到的範圍內。0：只靠 Return，和 Sway 或 Inertia 帶過去。 |

只有打開 **Can Be Grabbed** 時才能改。見[抓取和擺姿勢](grabbing.md)。

## 曲線

數字旁邊的按鈕會加一條曲線，沿著鏈乘上這個數字。左端是 root，右端是最長分支的最後一根骨頭。骨頭一根一根算，不管多長。因為分支而停住的骨頭也算一根。曲線不能讓數字超出它的範圍。
