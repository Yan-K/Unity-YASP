# 順序和瞬移

## 一幀之內

YASP 每幀跑一次，在 Animator 和所有 `LateUpdate` 之後。所以 IK 和其他在 `LateUpdate` 移動身體的腳本，那時都已經做完了。想在 YASP 執行之前改東西，用 `BeforeSimulate` 事件。見[腳本](scripting.md#在模擬之前移動骨頭)。

這也代表，腳本在 `LateUpdate` 讀取模擬的骨頭，拿到的是模擬之前的姿勢。有兩個辦法：

- 在 `AfterSimulate` 事件裡讀骨頭。見[腳本](scripting.md#在模擬之後讀骨頭)。
- 把[專案設定](project-settings.md)的 **Timing** 改成 **Before Late Update**。這樣就不能有腳本在 `LateUpdate` 移動身體。

## Constraint 和鏈

所有東西照相依關係排序。跟著別人動的物件在對方之後才動，所以不會慢一幀。只有兩個 constraint 或兩條鏈控制同一個物件的同一部分時，Inspector 裡的順序才有影響，這時下面的那個勝出。如果下面的是有 **Smoothing Seconds** 的 constraint，物件會停在兩者之間。如果它打開了 **Object Is Animated**，則會和另一個的結果混合。

**constraint 和鏈控制同一根骨頭時，constraint 先算，物理從它的結果開始算。** 用 Parent constraint 接在臀部上的尾巴，會跟著臀部，也照樣會晃。

想讓骨頭完全固定在 constraint 上，就把它排除在鏈之外。第一根骨頭的話，把 **Root** 設成下一根。在更下面的話，把它加進 **Ignored**。這也會排除它底下的所有骨頭，如果那些骨頭要動，就幫它們另外加一條鏈。

物件之間如果繞成一圈互相跟隨，關著的 constraint 不算，權重是 0 的 constraint 和來源也不算。所以物件可以輪流跟隨，例如把東西從一隻手換到另一隻手，不會慢一幀，切換的那一幀也不會。權重慢慢改變時，見[已知的限制](known-limits.md)。

整圈都打開時，其中一個不可能是對的。它看到的是對方上一幀的位置，對方打開了 **Object Is Animated** 的話，則是對方的動畫姿勢。是哪一個，看它們的順序。只要繞成一圈，Inspector 就會顯示提示，沒有全部打開的、繞到別的角色再回來的也會。兩個只互相跟隨的 constraint，如果權重都是滿的又有偏移，每一幀會累加，越跑越遠。

## 相連的角色

上面這些在角色之間也成立，場景最上層的道具也一樣。constraint 跟著另一個角色身上由 YASP 移動的東西，或鏈把它放在 **Colliders** 裡時，YASP 會把兩個角色放在一起模擬。牽著別人的手，和碰到那隻手的頭髮，在同一幀都是對的。

- 只有互相需要的期間才相連。開始和結束時，晃動都會接續下去。
- 其中一個加上或拿掉東西時，全部會一起重建。
- 裡面最低的 **Teleport Speed** 對全部有效。見[瞬移](#瞬移)。
- 它們相隔好幾公里時，遠的那些角色的骨頭可能會抖動。

只由 Animator 或腳本移動的東西，在模擬之前就已經到位，不會讓角色相連。[全域 collider](colliders.md#全域-collider) 也不會。由 YASP 移動的 [Movement Base](#movement-base)，用的是它在模擬之前的位置，在同一個角色裡也是。

## 移動第一根骨頭

鏈會轉動它的第一根骨頭，但從來不會移動它。所以有鏈的物件隨時可以放到任何地方，不管是用腳本、物理還是在 Scene view 裡，例如場景最上層的一條繩子。放到哪裡，它之後就在哪裡靜止，其他骨頭晃起來就像它上面的東西移動了一樣。

**上面有 Animator 或 Animation 時，第一根骨頭會維持它的靜止姿勢**，因為分不出是動畫移動的還是腳本移動的。這時只有下面的情況會在新的地方靜止：

- 它換了父物件，例如帽子戴到頭上。換的時候在世界中維持原位也算。
- 鏈是新的，而角色上一幀就已經在了。
- 它在鏈停用的期間被移動過。

想在其他時候移動它，用下面其中一個辦法：

- 把鏈加在子物件上，移動它上面的物件。
- 打開 **Bones Are Animated**。這樣所有骨頭都會繞著場景裡的姿勢晃。
- 停用鏈，移動骨頭，再啟用。

**第一根骨頭的旋轉要直接設定，不要用加的。** 骨頭顯示的樣子包含它的晃動，`Transform.Rotate` 和 Rigidbody 是加在那上面。有東西每一幀都這樣做時，YASP 會發現，並把晃動去掉。這需要一點時間，速度一直在變時更久，在那之前骨頭會轉太多或太少。`transform.rotation = ...` 永遠是準的，動鏈上面的物件也是。

場景播放時才加上的 Animator，要等到角色的鏈下一次有東西改變時才會算進去。**Steady Mode** 只看第一根骨頭上面的東西，不看移動骨頭自己的東西。

## 瞬移

角色突然出現在別的地方時，頭髮會被拖在後面。打開 **Detect Teleports** 時，骨頭會直接跟過去，並保持它們的形狀和晃動。

- 比 **Teleport Speed** 快的都算，一開始是 30 m/s。
- 算的是鏈的 root，或它上面任何一個物件，相對於自己父物件的移動速度。轉動永遠不算。
- 只有角色的一部分移動得太快時，只有那部分上的鏈會跟過去。
- 同一個角色裡，取所有打開 Detect Teleports 的鏈中最低的 Teleport Speed。[相連的角色](#相連的角色)算成同一個。

**它分不出瞬移和真的很快。** 掉落大約三秒就會到 30 m/s。衝刺和賽車也可能更快。在那段時間裡，骨頭不會對這個移動有反應。把 **Teleport Speed** 調到角色的最高速度以上，或關掉 **Detect Teleports**。

用腳本移動角色時，對它的鏈呼叫 `Teleport()`。多遠都有效，Detect Teleports 關掉時也有效。見[腳本](scripting.md#瞬移)。

## 關掉再打開

靜止姿勢是鏈第一次啟用時骨頭的姿勢。

鏈在彎著的時候停用，會維持彎著。之後重新啟用它，或啟用有同一組骨頭的另一條鏈時，**骨頭會從那裡晃回同一個靜止姿勢**。打開 **Reset On Disable** 時，鏈一停用，骨頭就直接回到靜止姿勢。不打開它，也可以在鏈啟用後呼叫 `ResetMotion`，讓骨頭直接回去。見[腳本](scripting.md#重新開始resetmotion)。

元件所在的物件停用再啟用時，也一樣。停用期間被其他東西移動過的骨頭，放到哪裡就在哪裡靜止。沒有打開 **Reset On Disable** 時，有兩種骨頭除外，它們維持原本的靜止姿勢：只被 YASP constraint 移動過的，以及在 Animator 或 Animation 底下、鏈停用前就每一幀都被移動的。停用再啟用 Animator 所在的物件時有例外，見[已知的限制](known-limits.md)。

Root、Ignored、Exclude Other Chains、Tip Offset、Branch Mode 和 Colliders 可以在場景播放時改。改了馬上生效，靜止姿勢不變。還在鏈裡的骨頭繼續晃，新加入的從它們現在的位置開始，被排除的回到靜止姿勢。

停用的 constraint 會讓物件留在原地。

## 先跑幾秒

骨頭從靜止姿勢或停下來的地方開始，要一點時間才會靜下來，例如因為 Gravity 或風垂下來。有 **Settle Seconds** 時，鏈會在顯示第一幀之前先做完這件事：在原地跑這麼久，周圍的東西都不動。

- 鏈被打開時才會用到：進入 Play Mode、加上鏈，以及鏈或它的物件重新啟用時。鏈因為改了東西而重建時，不會再跑一次。
- 腳本可以隨時呼叫 `Settle` 做同樣的事，例如在 `Teleport`、`ResetMotion` 或 Timeline 跳轉之後。同一幀之前呼叫好幾次不會累加，取最長的。見[腳本](scripting.md#先跑幾秒settle)。
- 很多角色在同一幀出現、Settle Seconds 又很長時，那一幀會比較慢。

Timeline 範例有一個標記，Timeline 經過它時會重設鏈的動作，也可以讓鏈先跑幾秒。見[範例](index.md#範例)。

## Movement Base

角色坐在車上時，車子一加速或轉彎，頭髮就會晃。把車子指定給 **Movement Base**，車子的移動和轉動就不會讓骨頭晃。角色在車裡的移動還是會。

![左邊的升降台啟動和停下時，尾巴和圍巾都會晃。右邊的尾巴和圍巾跟著升降台平穩移動。][movement-base-demo]

左邊的 **Movement Base** 留空，右邊的尾巴和圍巾都指定同一座升降台。

[movement-base-demo]: ../../../../Images/movement-base.webp

- 瞬移也相對它來算，所以快速的車子不會被當成瞬移。
- 重力和風照舊以世界為準。
- `YaspSimulation.SetMovementBase` 可以一次設定一個角色所有的鏈，上下車時用。見[腳本](scripting.md#搭車setmovementbase)。
- 設定或拿掉的那一幀，骨頭的動作和沒有它時一樣。所以上下車時骨頭不會跳。
- 它不一定要在 Hierarchy 裡角色的上面。不在上面時，整個角色都算搭在它上面。
- 它被刪除時，鏈的動作和沒有它時一樣。
- Constraint 不會用到它。

## Pause When Invisible

打開 **Pause When Invisible** 時，沒有人看得到角色的期間，鏈會停下來，省下計算的時間。

- 角色是 Hierarchy 最上層物件底下的全部。它的 Renderer 全部超過半秒沒被看到時，骨頭停在原地。
- 再被看到時，骨頭從原本的形狀繼續，速度歸零，所以不會甩飛。骨頭會跟到角色現在的位置。
- 每個鏡頭都算：包含 Scene view 的鏡頭，和只畫影子的鏡頭。
- 沒有 Renderer 的角色永遠不會停。之後加上的 Renderer，半秒內就會算進去。
- Constraint 照常計算。

### 略過看不見的角色

角色所有的鏈都停下來的期間，如果它的動畫在沒有人看得到時也會停，這個角色就完全不計算。這由 Animator 的 **Culling Mode** 決定：

- **Cull Update Transforms** 或 **Cull Completely**：略過這個角色。想省最多時間，選 Cull Update Transforms，動畫的時間還是會繼續走。
- **Always Animate**：不略過，否則角色再被看到的第一幀，會看到沒有晃動的動畫姿勢。
- 沒有 Animator，或 Animator 關著時：和 Always Animate 一樣。

角色任何物件上開著的 Animator 都算。只要有一個是 Always Animate，角色就照常計算。舊的 Animation 元件也一樣，看它的 **Culling Type**。之後加上的，半秒內就會算進去。

用這些 Culling Mode 時看得到的差別：

- 角色再被看到的第一幀，Unity 會在 YASP 之後，把動畫片段會動到的骨頭放到動畫的姿勢。所以那一幀看不到它們的晃動。每條鏈都是這樣，從來不停的鏈也是。用 Always Animate 就不會。動畫片段沒有動到的骨頭不受影響。
- 腳本移動被略過的角色的骨頭時，骨頭會留在腳本放的位置，角色再被看到的第一幀也是。用到這些骨頭的腳本、collider 和其他角色，拿到的也是這個姿勢。
- 被略過的角色回來時，collider 有一幀當作沒有移動。所以很快的 collider 在那一幀可能碰不到骨頭。

有下面任何一項時，角色照常計算：

- 有一條鏈還在動、可以被抓，或有 Movement Base。
- 有一個 constraint 開著。
- 全域 collider 在鏈會移動的骨頭上，或在它底下。

互相需要的角色（例如用到對方的 collider 或 constraint），要全部都能略過時才會略過。所以每一個都要有用這些 Culling Mode 的 Animator。

## 低幀率

骨頭用 1/60 秒的步長移動，所以每秒 10 幀以上時，在任何幀率下晃起來都一樣。見[已知的限制](known-limits.md)。
