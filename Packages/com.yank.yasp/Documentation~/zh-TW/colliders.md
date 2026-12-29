# Collider

**YASP Collider** 是骨頭會撞到的形狀。放在鏈的 **Colliders** 清單裡，那條鏈才會碰到它；打開 **Global** 的話，所有的鏈都會碰到。一個 collider 可以放進很多條鏈的清單，別的角色的鏈也可以。

![球在左邊穿過尾巴，在右邊把尾巴頂起來。][colliders-demo]

兩邊用的是同一顆球。改的是鏈上的 **Radius**，左邊是 0，右邊是 0.12 公尺。可以在 [YASP Manager 找出半徑為 0 的鏈](manager.md#問題)，也可以[邊預覽邊調整球的大小](preview.md#調整球形-collider)。

[colliders-demo]: ../../../../Images/colliders.webp

想一次幫角色的身體放好 collider，用 YASP Manager 的 [Body 分頁](#body-分頁)。

| 設定 | 預設 | 範圍 | 作用 |
|---|---|---|---|
| **Root** | None | | collider 跟著這個物件動。None：這個物件。 |
| **Shape** | Sphere | | Sphere、Capsule 或 Plane。 |
| **Radius** | 0.1 | 0 以上 | 越大，球或膠囊越粗，用本地座標。 |
| **Height** | 0.3 | 0 以上 | 越大，膠囊越長，包含兩端的圓頭，用本地座標。 |
| **Position** | 0, 0, 0 | | 形狀的中心，用本地座標。 |
| **Rotation** | 0, 0, 0 | | 轉動膠囊或平面，用本地座標。 |
| **Global** | 關 | | 不用放進清單，場景裡所有的鏈都會碰到它，包含別的角色的鏈。見[全域 collider](#全域-collider)。 |
| **Keep Inside** | 關 | | 讓骨頭的末端留在裡面，而不是外面。平面不能用。 |
| **Bones As Spheres** | 關 | | 只有每根骨頭的末端會撞到，當成一顆球，而不是整根骨頭。 |

形狀：

- **Sphere**：一顆球。
- **Capsule**：沿著 Y 軸，兩端是圓的。
- **Plane**：無限大，面向 Y 軸。骨頭的末端會留在它面向的那一側。

## 全域 collider

想讓手和手臂碰到任何人的頭髮和衣服，包含別的角色，就打開 **Global**。這樣場景裡所有的鏈都會碰到它，之後才加進來的鏈也會。只有這兩種情況，鏈不會碰到它：

- 鏈的 **Global Colliders** 關掉了。它一開始是開的。
- collider 在鏈的第一根骨頭上，或在它底下任何地方。不然它會把鏈從自己身上推開。

如果這個 collider 也放在某條鏈的 **Colliders** 清單裡，對那條鏈只算一次。

選取一條鏈時，Scene view 會畫出它會碰到的全域 collider。

鏈看到的全域 collider 在哪裡：

- 由 Animator、腳本，或同一個角色和[相連的角色](order-and-teleports.md#相連的角色)的 constraint 移動的：這一幀的位置。
- 由鏈移動的，或由其他角色的 constraint 移動的：上一幀結束時的位置。手以 5 m/s 移動、60 fps 時，大約落後 8 cm。需要準確時，把這個 collider 也放進鏈的 **Colliders** 清單，在清單裡它會用這一幀的位置，並讓兩個角色相連。

注意：

- 放在 Hierarchy 同一個最上層物件底下的角色，會一起模擬。有角色加進那裡時，它們全部會一起重建。會一直進出的角色，例如多人遊戲的玩家，每個都放在場景的最上層。這樣加入或離開一個角色時，其他角色都不會重建。
- 鏈的 **Radius** 是 0 時，也會穿過全域的球和膠囊。它的 Inspector 會提示。

## Body 分頁

**Tools > YASP > YASP Manager** 視窗的 **Body** 分頁，一次幫角色的頭、胸、臀部、上臂、前臂、手、大腿和小腿放上 collider。**Tools > YASP > Body Setup** 會打開視窗的這個分頁。

1. 選取角色或它的任何一部分，再打開視窗。或是把角色拖進 **Root Object**，或拖到視窗裡 **Body Mesh** 和 **Bones** 以外的任何地方：拖進來的物件就是 root object，包含它底下的全部。有 root object 時，旁邊的 **×** 會清掉它。
2. 勾選要放 collider 的部位。放之前，Scene view 就會顯示它們的形狀。
3. 按視窗最下面的 **Place**。

每個 collider 放在它那個部位的骨頭上。**Place** 不會把它們加進任何鏈的 **Colliders** 清單。有鏈的時候，分頁最下面會有一行，顯示有幾個還沒有用到，也就是不是 **Global**、也沒有任何鏈的清單裡有它：「7 colliders aren't used yet」。那裡的 **Add to Chains** 把它們加進一條鏈，選 **All Chains** 則加進角色的每一條鏈。

- 手臂和手的 **Global** 是開的，所以會碰到每個角色的頭髮和衣服。頭、胸、臀部和腿，只會碰到清單裡有它們的鏈。每個部位都可以自己改。
- 長度取自骨頭，粗細取自跟著那根骨頭動的 mesh 頂點。頭是一顆球，其他部位都是膠囊。左右兩邊一樣大。
- **Body Mesh** 是拿來量的 mesh。它沒有的部位，改用其他 mesh 量。None：部位最多的那個 mesh，但頭用 blend shape 最多的 mesh 量，通常是臉。完全沒有 mesh 時，大小照角色的身高估。
- Humanoid 的骨頭取自它的 Avatar。**Guess Bones** 一開始是開的，會用名稱找出 Avatar 沒有的骨頭。其他角色，或想換別的骨頭時，在 **Bones** 底下指定。有部位找不到骨頭時，這個清單會自己打開。

部位的骨頭上已經有 collider 時，會顯示：

- **Placed**：大小和位置跟 **Place** 放的一樣。
- **Adjusted**：大小或位置被改過，或不是這個分頁放的。

**Place** 不會在同一個部位放第二個 collider，也不會動 Adjusted 的。**Reset** 把一個 collider 改回 Place 的大小和位置，**Reset All** 把所有 Adjusted 的都改回去。**Select** 選取那個 collider。取消勾選一個部位，就會移除它的 collider：這時按鈕會變成 **Remove** 或 **Place and Remove**。被移除的 collider 還在某些鏈的清單裡時，這個分頁會警告它會在清單裡變成 Missing。

**Show Shapes** 和 **Reset All**、**Place** 一起在視窗最下面，切換 Scene view 裡的形狀要不要顯示。角色要在開著的場景裡。Play Mode 裡的修改，結束時就會消失。

## 注意事項

- 鏈的 **Radius** 是 0 時，骨頭會穿過球和膠囊。只有平面和 **Keep Inside** 擋得住。
- 穿過膠囊的骨頭，會從兩者最接近的地方被推出去。
- 骨頭比打開 **Keep Inside** 的 collider 還粗時，會停在它的中間。
- 物件的縮放不均勻時，用最長的那一軸算大小。
- collider 移動得很快，或好幾個同時推一根骨頭時，見[已知的限制](known-limits.md)。
