# Animator 輸出

**YASP Animator Output** 把鏈現在的狀態寫進 Animator 的參數，例如尾巴晃動時、或手抓著頭髮時換一個表情。

![尾巴被抓住時 Fig 露出驚訝的表情。放手後尾巴晃回去，角度還在變。][animator-output-demo]

這裡用 `Grabbed` 切換表情。放手後，`Angle` 還會隨著尾巴尖端的擺動而改變。

[animator-output-demo]: ../../../../Images/animator-output.webp

| 設定 | 預設 | 作用 |
|---|---|---|
| **Chain** | None | 要讀的鏈。 |
| **Animator** | None | 要寫入的 Animator。可以在任何物件上。 |
| **Angle Parameter** | 空 | 寫入鏈的末端離靜止姿勢轉了多少。0：沒轉。0.5：轉了 90 度。1：指向相反的方向。 |
| **Stretch Parameter** | 空 | 寫入鏈被拉長了多少。0：沒有。1：拉到 Stretch Limit 的上限。 |
| **Squash Parameter** | 空 | 寫入鏈被壓短了多少。0：沒有。1：壓到 Squash Limit 的上限。 |
| **Grabbed Parameter** | 空 | 寫入有沒有手抓著這條鏈。Bool 參數。見[抓取和擺姿勢](grabbing.md)。 |
| **Posed Parameter** | 空 | 寫入鏈的骨頭是不是繞著擺好的姿勢晃。Bool 參數。 |

加上這個元件時，它會在同一個物件上找鏈，在同一個物件或上面找 Animator。名稱旁邊的按鈕會列出 Animator 裡類型相符的參數：Angle、Stretch、Squash 是 Float，Grabbed、Posed 是 Bool。名稱留空的值不會寫入。

## 注意事項

- Angle、Stretch 和 Squash 都在 0 到 1 之間。
- 鏈有好幾個末端時，每個值取其中最大的。
- 鏈動的時候 Animator 已經跑過了，所以 Animator 下一幀才會用到這些值。
- 鏈停用時，參數維持最後的值。鏈打開 **Reset On Disable** 時，參數會回到 0 和 false。
- 鏈重新啟用後，這些值從它當時的形狀接續下去。
- Animator 需要有自己的 controller。如果只有 Playables 在驅動它，請用腳本讀這些值。見[腳本](scripting.md#讀鏈的數值)。
- 由動畫曲線控制的 Float 不會寫入，它只跟著動畫走。請改用別的參數。
