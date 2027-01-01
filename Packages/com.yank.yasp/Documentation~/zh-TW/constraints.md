# Constraint

constraint 讓一個物件跟著其他物件動，這些物件叫做來源。總共有六種：

| 元件 | 跟著什麼 |
|---|---|
| **YASP Position Constraint** | 位置 |
| **YASP Rotation Constraint** | 旋轉 |
| **YASP Scale Constraint** | 縮放 |
| **YASP Parent Constraint** | 位置和旋轉，好像物件是來源的子物件 |
| **YASP Aim Constraint** | 旋轉，讓物件的某一軸指向來源 |
| **YASP Look At Constraint** | 同上，固定用 Z 軸，設定比較少 |

![Fig 的頭轉向移動中的星星，身體留在原位。][constraints-demo]

星星是頭部 **YASP Aim Constraint** 唯一的來源。Fig 的臉朝向頭部的局部 −Z 軸，所以 **Aim Axis** 設為 `(0, 0, -1)`。

[constraints-demo]: ../../../../Images/constraints.webp

constraint 每幀跑一次，在同一根骨頭的物理之前。見[順序和瞬移](order-and-teleports.md#constraint-和鏈)。

## 設定步驟

1. 把元件加到要跟著動的物件上。
2. 把要跟的物件拖到 **Sources** 的空格。
3. 把物件移到它相對於來源應該在的位置。
4. 按最上面的 **Activate**。這會設定靜止姿勢和偏移，讓物件留在現在的位置。

想讓物件剛好貼到來源上，就不用做最後兩步，改按 **Zero Offsets**。

兩個都沒按時，constraint 一開始跑，物件就會跳到來源那裡。這時 Inspector 會顯示提示。

## 所有 constraint 共通

| 設定 | 預設 | 範圍 | 作用 |
|---|---|---|---|
| **Activate** | | | 一個按鈕。用物件現在的位置設定靜止姿勢和偏移，並打開 Active。 |
| **Zero Offsets** | | | 一個按鈕。把偏移設成 0（縮放是 1），讓物件剛好貼到來源上。靜止姿勢用物件現在的位置，並打開 Active。 |
| **Active** | 開 | | 關：不管物件，物件留在原地。停用元件也一樣。 |
| **Weight** | 1 | 0 到 1 | 越大，物件越跟著來源，越不在靜止姿勢。 |
| **Sources** | 空 | | 要跟的物件，每個有 0 以上的權重。越大，這個來源比其他來源越重要。 |
| **Constrained Object** | None | | 會移動的物件。None：這個物件。要跟的物件放在 Sources。 |
| **Object Is Animated** | 關 | | 和動畫的姿勢混合，而不是靜止姿勢。有 Animator 或腳本在動這個物件時打開。關掉時，constraint 會蓋掉它們的動作。 |
| **In Local Space** | 關 | | 用來源和物件的本地姿勢，而不是它們在世界裡的姿勢。 |
| **Hold In World** | 關 | | 不管來源，物件留在它在世界裡的位置。這時 Weight 和 Smoothing Seconds 都沒有作用。 |
| **Rebake On Release** | 關 | | 關掉 Hold In World 時，改偏移，讓物件留在原地。 |
| **Smoothing Seconds** | 0 | 0 以上 | 越大，物件跟得越慢。過了這麼多秒，大約走完三分之二的路。0：馬上到。 |

Constrained Object 和它下面的設定都在 **Options** 裡。Options 收起來時，如果 constraint 移動的是別的物件，Options 的名稱旁邊會寫出那個物件。

- **Activate 還沒按過時是藍色。** 按過之後變成灰色，字改成 **Activate Again**。換了來源或 Constrained Object 之後，原本的偏移不適合新的物件，所以又會變回藍色。
- **Weight 0 不等於關掉。** 這時物件會回到靜止姿勢，就算有 Animator 在動它也一樣。打開 **Object Is Animated** 時，它會留在動畫的姿勢，所以可以用 Weight 讓 constraint 淡入淡出。要放開物件，用 **Active**。
- Weight 的滑桿是 0 到 1。旁邊的數字、腳本和動畫可以設在這以外。大於 1 時物件會超過來源，小於 0 時往反方向走。Weight 是負的時，Aim 和 Look At 會用背面對著來源。
- 只有一個來源時，它的權重只要不是 0 就沒有差別。想只跟一半，用 constraint 的 **Weight**。
- 所有來源都不見了，或權重都是 0 時，物件回到靜止姿勢；打開 Object Is Animated 時則留在動畫的姿勢。清單是空的時，什麼都不會發生。
- 來源的物件停用了，還是會算。
- 來源的順序只會影響旋轉，而且要有兩個來源的方向差 120° 以上才會。拖曳來源左邊的把手可以改順序。
- 同時選了好幾個 constraint 時，清單只顯示它們都有的來源。來源比較多的 constraint，其他來源維持原樣。
- Rebake On Release 只有在 Weight 是 1 時，才能讓物件留在原地。
- 有 Smoothing Seconds 時，物件從上一幀的位置繼續走。同一個物件的動畫沒有影響。打開 Object Is Animated 時，只有往來源走的那段會變慢，動畫和 Weight 的變化會馬上生效。
- 動畫可以改前 16 個來源。
- 父物件有一軸縮放成 0 時，其他軸還是會跟著來源。

打開 **Object Is Animated** 時：

- 任何會移動物件的東西都算動畫。動畫停了，物件留在最後一個動畫的姿勢。還沒有東西動過它時，就是第一幀的姿勢。
- 好幾個 constraint 控制同一個物件時，第一個和動畫混合，其他的各自和上一個的結果混合。全部都要打開。
- 放在鏈的骨頭上時，物理從混合的結果開始算，就算鏈的 **Bones Are Animated** 是關的也一樣。

## Pose

constraint 有哪些設定，看它控制什麼。

| 設定 | 預設 | 作用 |
|---|---|---|
| **Position Axes**、**Rotation Axes**、**Scale Axes** | X、Y 和 Z | 要控制的軸。其他軸維持物件原本的值，包含動畫給的。 |
| **Rest Position**、**Rest Rotation** | 0, 0, 0 | 不受來源影響時的本地姿勢。打開 Object Is Animated 時不用。 |
| **Rest Scale** | 1, 1, 1 | 同上，是縮放。 |
| **Position Offset** | 0, 0, 0 | 加到位置上，沿著父物件的軸。 |
| **Rotation Offset** | 0, 0, 0 | 加到旋轉上，沿著物件自己的軸。 |
| **Scale Offset** | 1, 1, 1 | 乘上縮放。 |

Parent constraint 的每個來源，各有自己的 **Position Offset** 和 **Rotation Offset**。它們代表物件在來源的本地座標裡的位置。來源的縮放不算。

用 Scale Offset 時，Scale constraint 所有來源的權重加起來應該等於來源的數量，例如每個都是 1。比較小時偏移會變強，比較大時會變弱。沒有物件或權重是 0 的來源不算。

想用滑鼠改偏移，在 Scene view 的工具裡選 **Edit YASP**。見[預覽和 Scene view](preview.md#edit-yasp)。

## Aim

Aim constraint：

| 設定 | 預設 | 作用 |
|---|---|---|
| **Aim Axis** | 0, 0, 1 | 指向來源的本地軸。 |
| **Up Mode** | World Y | 哪裡算是上面。 |
| **Up Object** | None | Toward Object 和 Object Rotation 用的物件。 |
| **Up Vector** | 0, 1, 0 | Vector 的上方，用世界座標。Object Rotation 時，用 Up Object 的本地座標。 |
| **Up Axis** | 0, 1, 0 | 指向上方的本地軸。 |

Up Mode：

- **World Y**：世界的 Y 軸。
- **Toward Object**：從物件指向 Up Object 的方向。
- **Object Rotation**：Up Vector 跟著 Up Object 轉。
- **Vector**：Up Vector。
- **None**：物件轉得越少越好。

打開 **In Local Space** 時，World Y 和 Vector 沿著父物件的軸。Toward Object 和 Object Rotation 還是用 Up Object 在世界裡的樣子。

Look At constraint：

| 設定 | 預設 | 作用 |
|---|---|---|
| **Use Up Object** | 關 | 讓 Y 軸朝向 Up Object。 |
| **Up Object** | None | Use Up Object 用的物件。 |
| **Roll** | 0 | 越大，物件繞著 Z 軸轉越多，單位是度。 |

兩種 constraint 都一樣：

- 來源經過物件的正上方或正下方時，上方沒有明確的方向，物件可能突然轉一圈。換一個上方。
- 來源和物件在同一個位置時，物件繼續看著它之前看的方向。
