# 專案設定

在 **Edit > Project Settings > YASP**，整個專案共用。

| 設定 | 預設 | 作用 |
|---|---|---|
| **Timing** | After Late Update | 模擬在一幀裡的什麼時候跑。 |
| **Clock** | Scaled | 骨頭用哪一種時間動。Manual 時不用。 |
| **Max Steps Per Frame** | 6 | 越大，幀率低時骨頭越能維持速度，但慢的幀會更慢。1 以上。 |

Timing：

- **After Late Update**：在 Animator 和所有 `LateUpdate` 之後。
- **Before Late Update**：在 Animator 之後、所有 `LateUpdate` 之前。給在 `LateUpdate` 讀取模擬骨頭、而且沒有在那裡移動身體的專案用。
- **Manual**：只有腳本呼叫 `YaspSimulation.Simulate` 時才跑。見[腳本](scripting.md#手動模擬)。

Clock：

- **Scaled**：跟著 `Time.timeScale` 變慢或停止。
- **Unscaled**：不理會 `Time.timeScale`。不適合用固定幀率錄影。

一步是 1/60 秒，所以 6 步可以撐到每秒 10 幀。步長不能改。

第一次修改時，會建立 `Assets/YASP Settings.asset`，並加進專案的 Preloaded Assets，讓 build 裡也有它。這個檔案可以移動。

只跟你自己有關、和專案無關的設定，在 **Edit > Preferences > YASP**。見[預覽和 Scene view](preview.md)。
