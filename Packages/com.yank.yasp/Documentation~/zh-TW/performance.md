# 效能比較

[English](../performance.md) | [日本語](../ja/performance.md)

10 個角色共 380 條鏈時，YASP 的整幀中位數是 **0.803 ms**，其中物理約 0.17 ms。

表格都是中位數，單位是毫秒，越低越快。

## 整幀

角色是 Humanoid，有 354 根骨頭、17 個蒙皮的 mesh、38 條鏈和 9 個膠囊 collider。時間包含 Animator、兩個 blend shape、蒙皮、繪圖和物理。VRM 的幾列載入完整的 VRM 角色，所以也包含表情和視線。設定由 Physics Converter 從同一個角色轉換，各套的動作不會完全相同。

| 系統 | 1 個角色 | 10 個角色 | 50 個角色 |
| --- | ---: | ---: | ---: |
| 無物理 | 0.307 | 0.623 | 2.401 |
| **YASP** | 0.384 | 0.803 | 3.204 |
| Dynamic Bone | 0.552 | 2.929 | 15.347 |
| Jiggle Physics | 0.417 | 1.044 | 3.730 |
| MagicaCloth2 | 0.410 | 1.013 | 4.096 |
| Imitated Physics | 0.896 | 6.657 | 41.175 |
| VRM 1.0 Spring Bone | 0.400 | 0.907 | 3.294 |
| VRM 0.x Spring Bone | 0.899 | 6.315 | 33.639 |

## 只算物理

整幀的時間減掉同一個角色沒有物理時的時間。VRM 減的是沒有彈簧的 VRM 角色。

| 系統 | 1 個角色 | 10 個角色 | 50 個角色 |
| --- | ---: | ---: | ---: |
| **YASP** | 0.091 | 0.171 | 0.813 |
| Dynamic Bone | 0.265 | 2.291 | 12.674 |
| Jiggle Physics | 0.116 | 0.408 | 1.358 |
| MagicaCloth2 | 0.093 | 0.368 | 1.755 |
| Imitated Physics | 0.564 | 6.053 | 38.410 |
| VRM 1.0 Spring Bone | 0.093 | 0.153 | 0.807 |
| VRM 0.x Spring Bone | 0.585 | 5.660 | 31.115 |

## Parent constraint

每個目標跟隨一個來源的世界位置和旋轉，權重為 1，沒有偏移，所有軸都開啟。這個場景有 1 組或 10 組骨架，每組 40 個目標，沒有角色和骨骼物理。

| 系統 | 40 個目標 | 400 個目標 |
| --- | ---: | ---: |
| 無 constraint | 0.175 | 0.185 |
| **YASP** | 0.191 | 0.271 |
| Unity Parent Constraint | 0.198 | 0.702 |
| Imitated Constraint | 0.278 | 13.076 |

## 測試方法

- 2026-12-29 在 Windows 11 電腦上測試：AMD Ryzen 7 9800X3D（8 核心、16 執行緒）、128 GB 記憶體、NVIDIA GeForce RTX 4080 SUPER。使用 Unity 6000.0.67f1 的 Windows Player、Mono、Burst、Direct3D 11 和 15 個 Unity Job Worker。
- 每幀前進 1/60 秒，關閉垂直同步與幀率上限。
- 每組另開 Player，暖身 180 幀，執行垃圾回收，再等 10 幀，計時 600 幀。每輪打亂測試順序，跑 8 輪，表格是各輪的中位數。「只算物理」先在同一輪裡相減，再取中位數。
- 計時後另檢查 60 幀：每條鏈都有動、每個 mesh 都看得到而且有蒙皮、每一套的 Animator 姿勢相同，Parent 目標的位置誤差不超過 0.1 mm、旋轉誤差不超過 0.15°。共 304 組，全部通過。

### 各系統的測試設定

- 每一套都用 Physics Converter（Avatar Toolbox 2.2.0）寫入的數值，沒有手動修改物理數值。每一套都是 60 Hz。角色原本的 4 個 constraint 在每一套都拿掉。
- VRM 1.0 使用 UniVRM 0.131.0 的 `Vrm10FastSpringboneRuntime`，沒有 Control Rig。VRM 0.x 使用同一版的 `VRM.VRMSpringBone`。
- Jiggle Physics 的版本是 16.2.2，Imitated Physics 是 0.1.4。

[8 輪逐組結果（CSV）][runs] · [執行環境（JSON）][host]

[runs]: ../data/windows-player.csv
[host]: ../data/windows-environment.json
