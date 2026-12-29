# YASP

**Yet Another Spring Physics** · by [Yan-K Media Works](https://Yan-K.tv/)

[English](README.md) | [繁體中文](README.zh-TW.md)

Unity 用のボーン物理とコンストレイントです。髪、スカート、しっぽを揺らしたり、オブジェクトをほかのオブジェクトに追従させたりできます。

![Fig が着地したあとも、しっぽとマフラーがしばらく揺れます。][chains-demo]

[chains-demo]: Images/chains.webp

- ばね、重力、角度の制限、伸び縮みのあるボーンのチェーン
- 球、カプセル、平面のコライダー。すべてのキャラクターのチェーンがぶつかるグローバルコライダーもあります
- YASP Manager での[複数のチェーンの一括編集](Packages/com.yank.yasp/Documentation~/ja/manager.md#まとめて変更する)と、Body タブでのコライダーの配置
- Position、Rotation、Scale、Parent、Aim、Look At コンストレイント
- 手、マウス、スクリプトでボーンをつかんでポーズを付ける機能。ほかのキャラクターのボーンにも、Scene ビューでも使えます
- すべてのチェーンに吹く風
- 表示する前に落ち着かせる、誰も見ていない間は止める、車に乗っても揺れないようにする、といったチェーンの動作
- Animator 用の値：チェーンの回転、伸び、縮みの量と、つかまれているか、ポーズが付いているか
- つかんだ状態とポーズを、マルチプレイヤーゲームでスクリプトから共有できます
- プレビューと Scene ビューのハンドルを使った [Edit Mode での揺れの調整](Packages/com.yank.yasp/Documentation~/ja/index.md#edit-mode-で揺れを調整する)

## 必要なもの

- Unity 2022.3 以降
- Burst 1.8.12 以降と Mathematics 1.2.6 以降。YASP と一緒に Unity がインストールします。

## インストール

### npm から

1. Unity で **Edit > Project Settings > Package Manager** を開き、Scoped Registry を追加します。
   - Name: `Yan-K`
   - URL: `https://registry.npmjs.org`
   - Scope: `com.yank`
2. **Window > Package Manager**（新しいバージョンでは **Window > Package Management > Package Manager**）を開き、**My Registries** で YASP をインストールします。

### リリースから

1. [Releases](https://github.com/Yan-K/Unity-YASP/releases) から `com.yank.yasp-<バージョン>.unitypackage` をダウンロードします。
2. Unity の Project ウィンドウにドラッグするか、**Assets > Import Package > Custom Package…** でこのファイルを選びます。
3. **Import** をクリックします。YASP はプロジェクトの `Packages/com.yank.yasp` に入ります。

更新するときは、`Packages/com.yank.yasp` を削除してから新しいバージョンをインポートします。

### Git で

1. コンピューターに [Git](https://git-scm.com/) をインストールします。
2. Unity で **Window > Package Manager** を開きます（新しいバージョンでは **Window > Package Management > Package Manager**）。
3. **+** をクリックし、**Add package from git URL…**（Unity 6 では **Install package from git URL…**）を選んで、次の URL を入力します。

```
https://github.com/Yan-K/Unity-YASP.git?path=/Packages/com.yank.yasp
```

### フォルダーから

1. このリポジトリをクローンします。
2. 同じメニューで **Add package from disk…**（Unity 6 では **Install package from disk…**）を選び、`Packages/com.yank.yasp/package.json` を選びます。

## 3 分でしっぽを作る

しっぽのボーンがあるキャラクターを用意します。それぞれのボーンが、1 つ前のボーンの子になっている必要があります。

1. しっぽの最初のボーン（体につながっているボーン）を選択します。
2. **Add Component** をクリックし、**YASP > YASP Chain** を選びます。このボーンと、その下にあるすべてのボーンが動くようになります。
3. Inspector で、線の右にある **Presets** をクリックし、**Tail** を選びます。
4. チェーンの一番上にある **Preview** をクリックし、Scene ビューでキャラクターをドラッグしたり回したりします。しっぽは遅れて付いてきて、静止ポーズを通り過ぎて揺れ、やがて落ち着きます。動いている間に値を変えられます。変えた値はそのまま残ります。**Stop Preview** で終わります。

![左の Scene ビューで Fig が左右に動き、右の YASP Manager では Tail のチェーンが選択されています。][editor-manager]

[YASP Manager](Packages/com.yank.yasp/Documentation~/ja/manager.md) の **Test Motion** を **Swing** に設定し、**Preview** をクリックします。[プレビュー中に Sway を下げて](Packages/com.yank.yasp/Documentation~/ja/preview.md#yasp-manager-で)、Fig が折り返すたびにしっぽの先がどう揺れるか見てみましょう。

[editor-manager]: Images/editor-manager.webp

次に変えるとよい設定：

| したいこと | 変える設定 |
|---|---|
| 揺れを小さくする | **Sway** を下げる |
| 早く戻す | **Return** を上げる |
| しっぽを垂らす | **Gravity** を少し上げる（0.1 など） |
| 最後のボーンも動かす | **Tip Offset** をしっぽの先端に合わせる |
| しっぽが脚を突き抜けないようにする | 下を参照 |

しっぽが脚を突き抜けないようにするには：

1. 脚のボーンを選択し、**YASP > YASP Collider** を追加します。**Shape** を **Capsule** にし、**Radius**、**Height**、**Rotation** を脚に合わせます。
2. チェーンの **Collision** で、このコライダーを **Colliders** に追加します。
3. チェーンの **Radius** を、しっぽの太さの半分にします。0 だと、しっぽは球とカプセルを突き抜けます。

体全体にまとめてコライダーを付けるには、**Tools > YASP > YASP Manager** の **Body** タブを使います。[コライダー](Packages/com.yank.yasp/Documentation~/ja/colliders.md#body-タブ) を参照してください。

プレビュー中の変更は残ります。Play Mode 中の変更は Unity が破棄するので残りません。Play Mode で見つけた設定を残すには、**Presets > Save as New Preset…** で保存し、後で適用します。プリセットに Radius は入らないので、別にメモしておいてください。

ここまでの内容をすべて含むサンプルもあります。Package Manager で YASP を選び、**Samples** から **Tail** をインポートします。サンプル **Interaction** には、互いのしっぽを押しのける 2 人のキャラクター、風、マウスで引っ張れるしっぽがあります。

## ドキュメント

[ドキュメント](Packages/com.yank.yasp/Documentation~/ja/index.md)では、各設定、つかむ操作、風、フレーム内の実行順序、テレポート、既知の制限、スクリプトを解説しています。

## YASP の開発を応援する

YASP は MIT ライセンスで公開しているオープンソースソフトウェアです。商用でも無料で使えます。不具合の報告やプルリクエストも歓迎しています。

YASP を気に入っていただけたら、ぜひ GitHub でスターを付けてください。作品のクレジットに「**YASP by Yan-K Media Works**」と書いていただけると励みになります。

[BOOTH のショップ](https://yan-k.booth.pm/) からもご支援いただけます。

[MIT](LICENSE) © [Yan-K Media Works](https://Yan-K.tv/)
