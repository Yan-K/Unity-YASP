# プロジェクト設定

**Edit > Project Settings > YASP** にあり、プロジェクト全体に適用されます。

| 設定 | 初期値 | 効果 |
|---|---|---|
| **Timing** | After Late Update | フレームの中で、シミュレーションを実行するタイミングです。 |
| **Clock** | Scaled | ボーンの動きに使う時間です。Manual では使いません。 |
| **Max Steps Per Frame** | 6 | 大きいほど、フレームレートが低いときもボーンが速さを保ちますが、遅いフレームにはさらに時間がかかります。1 以上です。 |

Timing：

- **After Late Update**：Animator とすべての `LateUpdate` の後です。
- **Before Late Update**：Animator の後、すべての `LateUpdate` の前です。スクリプトがシミュレーション後のボーンを `LateUpdate` で読み取り、そこで体を動かすスクリプトはないプロジェクト向けです。
- **Manual**：スクリプトが `YaspSimulation.Simulate` を呼び出したときだけ実行します。[スクリプト](scripting.md#手動でシミュレーションする)を参照してください。

Clock：

- **Scaled**：`Time.timeScale` に合わせて、遅くなったり止まったりします。
- **Unscaled**：`Time.timeScale` を無視します。固定フレームレートでの録画には向きません。

1 ステップは 1/60 秒なので、毎秒 10 フレームまでは 6 ステップで足ります。ステップの長さは変更できません。

最初に設定を変更すると、`Assets/YASP Settings.asset` が作成され、ビルドにも含まれるように、プロジェクトの Preloaded Assets に追加されます。このファイルは移動できます。

プロジェクトではなく自分だけに関わる設定は、**Edit > Preferences > YASP** にあります。[プレビューと Scene ビュー](preview.md)を参照してください。
