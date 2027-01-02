# スクリプト

すべて、名前空間 `YanK.Yasp` にあります。スクリプトにアセンブリ定義がある場合は、`YanK.Yasp` への参照を追加してください。

Inspector のすべての設定は、コンポーネントのプロパティです。変更は次のシミュレーションから反映され、動きはそのまま続きます。

設定の範囲から外れた値は、範囲内に収められます。

## 設定を変える

数値は、チェーン全体で同じ値になります。`CurveValue` を使うと、ルート（0）から末端（1）までのカーブを追加でき、数値にカーブの値が掛けられます。

```csharp
using UnityEngine;
using YanK.Yasp;

public class WetHair : MonoBehaviour
{
    [SerializeField] private YaspChain hair;

    public void MakeWet()
    {
        hair.Sway = 0.2f;
        hair.Gravity = new CurveValue(0.5f, AnimationCurve.Linear(0f, 0.5f, 1f, 1f));
    }

    // Keeps the curve and only changes the number.
    public void Dry() => hair.Gravity = hair.Gravity.WithValue(0.1f);
}
```

## 設定をコピーする：Capture と Apply

`Capture` は、Inspector の線より下にあるすべての設定と、Radius のコピーを返します。`Apply` は、それをチェーンにコピーします。

```csharp
using UnityEngine;
using YanK.Yasp;

public class CopySettings : MonoBehaviour
{
    [SerializeField] private YaspChain from;
    [SerializeField] private YaspChain to;

    private void Start()
    {
        ChainSettings settings = from.Capture();
        settings.ReturnStrength = 0.3f;
        to.Apply(settings);
    }
}
```

## Presets

プリセットには、Radius を除いて同じ設定が入っています。`ApplyTo` は、Inspector の **Presets** と同じように、チェーンの Radius をそのまま残します。`CopyFrom` は、設定をプリセットに保存します。

```csharp
using UnityEngine;
using YanK.Yasp;

public class UsePreset : MonoBehaviour
{
    [SerializeField] private YaspChain chain;
    [SerializeField] private YaspPreset preset;

    private void Start() => preset.ApplyTo(chain);
}
```

## チェーン付きのオブジェクトを作る

チェーン付きのオブジェクトは、先に作っておき、同じフレームの中で後から配置できます。

```csharp
using UnityEngine;

public class Hats : MonoBehaviour
{
    [SerializeField] private GameObject hat;
    [SerializeField] private Transform head;

    public void PutOn()
    {
        Transform made = Instantiate(hat, head).transform;
        made.localPosition = new Vector3(0f, 0.2f, 0f);
    }
}
```

帽子の最上位のオブジェクトにチェーンがあり、キャラクターに Animator があって、キャラクターもこのフレームで新しく作られた場合は、位置を `Instantiate` に渡してください。[最初のボーンを動かす](order-and-teleports.md#最初のボーンを動かす)を参照してください。チェーンの付いたオブジェクトで `Transform.Rotate` を呼び出す前にも、参照してください。

## テレポート

キャラクターを別の場所に動かした後に、`Teleport` を呼び出します。ボーンは形と揺れを保ったまま一緒に移動します。Detect Teleports がオフでも機能します。

```csharp
using UnityEngine;
using YanK.Yasp;

public class Respawn : MonoBehaviour
{
    public void MoveTo(Vector3 place)
    {
        transform.position = place;
        foreach (YaspChain chain in GetComponentsInChildren<YaspChain>()) chain.Teleport();
    }
}
```

## やり直す：ResetMotion

`ResetMotion` は、ボーンを揺れの中心になるポーズに戻し、動きのない状態にします。

```csharp
using UnityEngine;
using YanK.Yasp;

public class CalmDown : MonoBehaviour
{
    public void StopSwinging()
    {
        foreach (YaspChain chain in GetComponentsInChildren<YaspChain>()) chain.ResetMotion();
    }
}
```

## 落ち着かせる：Settle

`Settle` は、次のフレームが表示される前に、周りのものがすべて止まった状態で、チェーンをその場で数秒間動かします。そのため、カットが切り替わった後、髪はすでに自然に垂れていて、何も揺れません。同じフレームの前に何度呼び出しても加算されず、最も長いものが使われます。オフになっているチェーンは、オンにしたときに落ち着かせる処理を行います。

```csharp
using UnityEngine;
using YanK.Yasp;

public class Arrive : MonoBehaviour
{
    public void AppearAt(Vector3 place)
    {
        transform.position = place;
        foreach (YaspChain chain in GetComponentsInChildren<YaspChain>())
        {
            chain.ResetMotion();
            chain.Settle(1f);
        }
    }
}
```

`YaspSimulation.Settle(seconds)` は、シーンのチェーンのうち、一度でもオンになったものをすべて落ち着かせます。`YaspSimulation.Settle(character, seconds)` は、ルートがそのキャラクターまたはその下にあるチェーンを、一度もオンになっていないものも含めて落ち着かせます。この 2 つは Play Mode でだけ機能します。`YaspChain.Settle` は、[プレビュー](preview.md)でも機能します。

1 秒ごとに、実際に 1 秒動かすのと同じだけの処理が必要です。負の秒数、NaN、無限大を渡すと、`ArgumentOutOfRangeException` がスローされます。

## 乗り物に乗る：SetMovementBase

`YaspSimulation.SetMovementBase` は、キャラクターのすべてのチェーンに [Movement Base](order-and-teleports.md#movement-base) をまとめて設定します。対象は、そのオブジェクトまたはその下にあるチェーンと、ルートがそこにあるチェーンです。null を渡すと解除されます。Play Mode 以外でも機能します。

```csharp
using UnityEngine;
using YanK.Yasp;

public class Seat : MonoBehaviour
{
    [SerializeField] private Transform car;

    public void GetIn(Transform character) => YaspSimulation.SetMovementBase(character, car);

    public void GetOut(Transform character) => YaspSimulation.SetMovementBase(character, null);
}
```

車が階層でキャラクターの上にある必要はありません。乗り降りのときにボーンが飛ぶことはありません。

## シミュレーションの前にボーンを動かす

`YaspSimulation.BeforeSimulate` は、YASP がシーンを読み取る直前に毎回、同じフレームの中で呼び出されます。**Timing** の設定には関係ありません。ここで変えたものは、そのフレームから反映されます。チェーンのボーンを動かすときは、そのチェーンの **Bones Are Animated** をオンにします。

```csharp
using UnityEngine;
using YanK.Yasp;

public class CurlTail : MonoBehaviour
{
    [SerializeField] private Transform bone;
    [SerializeField] private float angle = 30f;

    private void OnEnable() => YaspSimulation.BeforeSimulate += Curl;

    private void OnDisable() => YaspSimulation.BeforeSimulate -= Curl;

    private void Curl() => bone.localRotation = Quaternion.Euler(angle, 0f, 0f);
}
```

チェーンがそのフレームで追加されたばかりで、キャラクターが前のフレームですでに存在していた場合は、最初のボーンに設定したポーズが、そのボーンの静止ポーズにもなります。

## シミュレーションの後でボーンを読む

`YaspSimulation.AfterSimulate` は、ボーンが書き込まれた後に毎回、同じフレームの中で呼び出されます。`LateUpdate` では、ボーンはまだシミュレーション前のポーズです。

```csharp
using UnityEngine;
using YanK.Yasp;

public class FollowTip : MonoBehaviour
{
    [SerializeField] private Transform tip;

    private void OnEnable() => YaspSimulation.AfterSimulate += Follow;

    private void OnDisable() => YaspSimulation.AfterSimulate -= Follow;

    private void Follow() => transform.position = tip.position;
}
```

シーンに YASP のコンポーネントが 1 つもない間は、呼び出されません。あるスクリプトで例外が発生すると Console に表示され、ほかのスクリプトはすべてそのまま呼び出されます。

## チェーンの値を読む

`Outputs` には、[YASP Animator Output](animator-output.md) と同じ値があります。それぞれ 0 から 1 までの `Angle`、`Stretch`、`Squash` と、`IsGrabbed`、`IsPosed` です。これらは、前回のシミュレーションの結果です。

```csharp
using UnityEngine;
using YanK.Yasp;

public class TailSound : MonoBehaviour
{
    [SerializeField] private YaspChain tail;
    [SerializeField] private AudioSource sound;

    private void OnEnable() => YaspSimulation.AfterSimulate += SetVolume;

    private void OnDisable() => YaspSimulation.AfterSimulate -= SetVolume;

    private void SetVolume() => sound.volume = tail.Outputs.Angle;
}
```

Animator に送るには、コンポーネントを追加します。

```csharp
using UnityEngine;
using YanK.Yasp;

public class TailToAnimator : MonoBehaviour
{
    [SerializeField] private YaspChain tail;
    [SerializeField] private Animator animator;

    private void Start()
    {
        var output = tail.gameObject.AddComponent<YaspAnimatorOutput>();
        output.Chain = tail;
        output.Animator = animator;
        output.AngleParameter = "Tail Angle";
    }
}
```

## チェーンを追加する

チェーンは、初めてオンになったときに静止ポーズを取得します。そのため、オフにしたオブジェクトにチェーンを追加し、すべて設定してから、そのオブジェクトをオンにしてください。

```csharp
using UnityEngine;
using YanK.Yasp;

public class AddTail : MonoBehaviour
{
    [SerializeField] private Transform firstBone;
    [SerializeField] private Transform leg;

    private void Start()
    {
        var capsule = leg.gameObject.AddComponent<YaspCollider>();
        capsule.Shape = ColliderShape.Capsule;
        capsule.Radius = 0.08f;
        capsule.Height = 0.5f;

        var holder = new GameObject("Tail Physics");
        holder.SetActive(false);
        holder.transform.SetParent(transform, false);

        var chain = holder.AddComponent<YaspChain>();
        chain.Root = firstBone;
        chain.ReturnStrength = 0.2f;
        chain.Sway = 0.8f;
        chain.Radius = 0.05f;
        chain.Colliders = new[] { capsule };

        holder.SetActive(true);
    }
}
```

## ボーンを固定する：SetPin

`SetPin` は、ボーンを物理演算がないときのポーズに保ちます。**Bones Are Animated** がオンならアニメーションのポーズ、オフなら静止ポーズです。この間は、重力、風、コライダー、手のどれでも動きません。その先のボーンは、これまでどおり揺れます。チェーンの設定は変わりません。

```csharp
using UnityEngine;
using YanK.Yasp;

public class HeldTail : MonoBehaviour
{
    [SerializeField] private YaspChain tail;

    // From the root on.
    [SerializeField] private Transform[] bones;

    // How much of the tail is held. 0: nothing, 1: all of it.
    [SerializeField, Range(0f, 1f)] private float held;

    // One bone after the other is held, and the last one of them only in part.
    private void Update()
    {
        for (int i = 0; i < bones.Length; i++) tail.SetPin(bones[i], held * bones.Length - i);
    }

    private void OnDisable() => tail.ClearPins();
}
```

- **値：** 1 で完全に固定し、0 で固定しません。0.5 なら、重力で曲がる角度は、固定しないときの約半分になります。0 から 1 の範囲を外れた値は、範囲内に収められます。
- **急に動かさない：** 1 にすると、ボーンはすぐにそのポーズになります。0 にすると、すぐにまた重力で引っ張られます。動きが急すぎるときは、数フレームかけて値を変えてください。
- **ルートから順に：** 固定したボーンも、1 つ上のボーンにぶら下がったままで、一緒に動きます。チェーンの一部をまったく動かないようにするには、ルートからその部分の終わりまで、すべてのボーンを固定します。
- **いつまで：** 固定は、値を変えるまで続きます。チェーンをオフにしてまたオンにしても、`ResetMotion` を呼び出しても変わりません。シーンには保存されません。`GetPin` は今の値を返し、`ClearPins` はすべてのボーンの固定を解除します。
- **Edit Mode** では、[プレビュー](preview.md)でも有効です。
- **シーンを使わないとき**は、`SimScene` に同じメソッドがあります。ボーンの代わりにチェーンとノードの番号を渡します。0 から 1 の範囲を外れた値では、`ArgumentOutOfRangeException` がスローされます。固定した値は、`SimState` にも保存されます。

## つかんでポーズを付ける

つかめるのは、**Can Be Grabbed** がオンのチェーンだけです。また、Play Mode でだけつかめます。[つかむ操作とポーズ](grabbing.md)を参照してください。

次の例は、ゲームのコントローラーなどのポインターでボーンを引っ張ります。

```csharp
using UnityEngine;
using YanK.Yasp;

public class PullWithPointer : MonoBehaviour
{
    [SerializeField] private Camera view;

    private ChainGrab held;
    private float depth;

    public void Press(Vector2 screenPoint)
    {
        Ray ray = view.ScreenPointToRay(screenPoint);
        if (YaspSimulation.TryGrab(ray, 0.02f, out held)) depth = Vector3.Dot(held.Position - ray.origin, ray.direction);
    }

    // Before the simulation, for example in Update. The joint keeps its distance from the camera.
    public void Drag(Vector2 screenPoint)
    {
        if (held == null || !held.IsHeld) return;
        Ray ray = view.ScreenPointToRay(screenPoint);
        held.MoveTo(ray.origin + ray.direction * depth);
    }

    public void LetGo(bool keepShape)
    {
        if (held == null) return;
        if (keepShape) held.ReleaseAndPose();
        else held.Release();
        held = null;
    }
}
```

- **つかむ：** `YaspSimulation.TryGrab` は、すべてのチェーンの中から、点に最も近い関節をつかみます。レイを渡した場合はレイに最も近い関節で、レイに沿って最初にあるボーンが優先されます。距離は、ボーンの表面がどこまで離れていてもよいかを表します。`YaspChain.Grab` は、1 つのボーンの位置をつかみます。`atTip` を指定すると、最後のボーンの末端をつかみます。関節は `MoveTo` を呼び出すまでその場にとどまります。`Grab` の場合は、渡した位置へ動きます。
- **`ChainGrab`** は、1 つの手を表します。`MoveTo` は、次のシミュレーションから関節が向かう位置を設定します。`Release` は手を離し、`ReleaseAndPose` はポーズを残して手を離します。一度離すと、`IsHeld` はその後ずっと false になります。手が自動的に離れたときも同じです。`Chain`、`Bone`、`AtTip`、`Position` は、何をどこでつかんでいるかを示します。`GetGrabs` は、チェーンをつかんでいる手の一覧を取得します。
- **現在の状態と、前回のシミュレーションの結果：** チェーンの `IsGrabbed` と `IsPosed` は、現在の状態を示し、呼び出しの直後から正しい値になります。`Outputs.IsGrabbed` と `Outputs.IsPosed` は、YASP Animator Output と同じように、前回のシミュレーションの結果を示します。
- チェーンの**イベント**は、シミュレーションの後に発生します。`Grabbed` と `Released` は `ChainGrab` を、`Posed` と `PoseCleared` はチェーンを渡します。`Released` は、手が自動的に離れたときにも発生します。`PoseCleared` は、ポーズの付いたボーンがすべて削除されるか **Ignored** に追加されたときにも発生しますが、チェーンがオフの間は発生しません。
- **ポーズ：** `CapturePose` は、保存や送信ができるように、ポーズを単純な数値で返します。`ApplyPose` はポーズを置き換え、ボーンは自動的にそのポーズへ動きます。空のポーズは `ClearPose` と同じです。これらには **Can Be Posed** が必要です。それぞれの `BonePose` は、`GetBones` のリストでの順番でボーンを表します。リストはルートが先頭で、チェーンのボーンが同じなら、どこでも同じ順番になります。
- チェーンをつかめないとき、チェーンがオフのとき、Play Mode 以外では、つかむ操作は null または false を返します。`YaspChain.Grab` は、チェーンをオンにした直後から使えます。`YaspSimulation.TryGrab` が見つけるのは、前回のシミュレーションで動いていたチェーンだけです。最初のシミュレーションの前は false を返し、もう一度オンにしたばかりのチェーンは見つけません。

次の例は、手が最後に残した髪の形を保存し、後でその形に戻します。

```csharp
using UnityEngine;
using YanK.Yasp;

public class SavedHairstyle : MonoBehaviour
{
    [SerializeField] private YaspChain hair;

    private string saved;

    private void OnEnable() => hair.Posed += Save;

    private void OnDisable() => hair.Posed -= Save;

    private void Save(YaspChain chain) => saved = JsonUtility.ToJson(chain.CapturePose());

    public void Restore()
    {
        if (saved != null) hair.ApplyPose(JsonUtility.FromJson<ChainPose>(saved));
    }
}
```

## つかんだ状態とポーズを共有する

YASP は、ネットワークには何も送信しません。ただし、つかんでいるものとポーズを、キャラクターを所有するコンピューターで読み取り、ほかのコンピューターで適用すると、同じように表示できます。メッセージをどのように届けるかは、マルチプレイヤーのフレームワークしだいです。

```csharp
using System;
using System.Collections.Generic;
using UnityEngine;
using YanK.Yasp;

[Serializable]
public class ChainMessage
{
    public List<HeldJoint> Held = new List<HeldJoint>();
    public ChainPose Pose = new ChainPose();
}

[Serializable]
public struct HeldJoint
{
    // The place of the bone in the list of YaspChain.GetBones.
    public int Bone;
    public bool AtTip;

    // Relative to the character, so that it is right wherever the character is shown.
    public Vector3 Position;
}

public class ChainSync
{
    private readonly YaspChain chain;
    private readonly List<Transform> bones = new List<Transform>();
    private readonly List<ChainGrab> grabs = new List<ChainGrab>();

    public ChainSync(YaspChain chain) => this.chain = chain;

    private Transform Character => chain.transform.root;

    // On the computer that owns the character, for example in YaspSimulation.AfterSimulate.
    public ChainMessage Read()
    {
        var message = new ChainMessage { Pose = chain.CapturePose() };
        chain.GetBones(bones);
        chain.GetGrabs(grabs);
        foreach (ChainGrab grab in grabs)
        {
            message.Held.Add(new HeldJoint
            {
                Bone = bones.IndexOf(grab.Bone),
                AtTip = grab.AtTip,
                Position = Character.InverseTransformPoint(grab.Position)
            });
        }
        return message;
    }

    // On the other computers, before their next simulation, for example in LateUpdate.
    public void Apply(ChainMessage message)
    {
        chain.GetBones(bones);
        chain.GetGrabs(grabs);

        // Letting go comes first, so that a pose that the owner left behind can come after it.
        foreach (ChainGrab grab in grabs)
            if (!message.Held.Exists(held => Holds(grab, held))) grab.Release();
        if (!IsSame(chain.CapturePose(), message.Pose)) chain.ApplyPose(message.Pose);

        foreach (HeldJoint held in message.Held)
        {
            if (held.Bone < 0 || held.Bone >= bones.Count) continue;
            Vector3 position = Character.TransformPoint(held.Position);
            ChainGrab grab = grabs.Find(other => other.IsHeld && Holds(other, held));
            if (grab != null) grab.MoveTo(position);
            else chain.Grab(bones[held.Bone], position, held.AtTip);
        }
    }

    private bool Holds(ChainGrab grab, HeldJoint held) =>
        held.Bone >= 0 && held.Bone < bones.Count && grab.Bone == bones[held.Bone] && grab.AtTip == held.AtTip;

    private static bool IsSame(ChainPose a, ChainPose b)
    {
        if (a.Bones.Count != b.Bones.Count) return false;
        for (int i = 0; i < a.Bones.Count; i++)
            if (a.Bones[i].Bone != b.Bones[i].Bone || a.Bones[i].Rotation != b.Bones[i].Rotation) return false;
        return true;
    }
}
```

- チェーンの **Can Be Grabbed** と **Can Be Posed** は、すべてのコンピューターで同じにする必要があります。
- ボーンは `GetBones` での順番として送られます。チェーンのボーンが同じなら、順番はどのコンピューターでも同じです。手の位置はキャラクターに対する相対位置で送られるので、キャラクターはどこにいてもかまいません。
- 所有者は、自分のシミュレーションの後に読み取ります。ほかのコンピューターは、最後に受け取ったものを、次のシミュレーションの前に適用します。

## コンストレイントのソースを変える

`Sources` はリストです。取り出したソースはコピーなので、変更した後で書き戻してください。オフセットは、次の例のように、スクリプトが自分で設定します。**Activate** と **Zero Offsets** は Inspector にしかありません。

```csharp
using UnityEngine;
using YanK.Yasp;

public class HoldItem : MonoBehaviour
{
    [SerializeField] private YaspParentConstraint item;
    [SerializeField] private Transform otherHand;

    public void SwitchHands()
    {
        item.Sources.Clear();
        item.Sources.Add(new ConstraintSource(otherHand) { PositionOffset = new Vector3(0f, 0.1f, 0f) });
    }

    public void SetWeight(float weight)
    {
        ConstraintSource source = item.Sources[0];
        source.Weight = weight;
        item.Sources[0] = source;
    }
}
```

## 手動でシミュレーションする

[プロジェクト設定](project-settings.md)の **Timing** を **Manual** にすると、スクリプトが前回の呼び出しからの秒数を渡して `YaspSimulation.Simulate` を呼び出すまで、何も動きません。Timing がほかの設定のときに呼び出すと、`InvalidOperationException` がスローされます。

```csharp
using UnityEngine;
using YanK.Yasp;

public class SimulateByHand : MonoBehaviour
{
    private void LateUpdate() => YaspSimulation.Simulate(Time.deltaTime);
}
```

## プロジェクト設定を変える

[プロジェクト設定](project-settings.md)で作成されたファイルを割り当てます。エディターでは、Play Mode の後も変更がファイルに残ります。

```csharp
using UnityEngine;
using YanK.Yasp;

public class SlowMotion : MonoBehaviour
{
    [SerializeField] private YaspSettings settings;

    public void KeepHairAtFullSpeed(bool on) => settings.Clock = on ? SimulationClock.Unscaled : SimulationClock.Scaled;
}
```

## プレビューを一時停止する

エディターツールが[プレビュー](preview.md)と同じオブジェクトを動かすと、互いのポーズを上書きしてしまいます。その間は、`YaspPreview` でプレビューを一時停止できます。名前空間は `YanK.Yasp.Editor` です。アセンブリ定義には、`YanK.Yasp.Editor` への参照が必要です。

次のウィンドウは、開いている間プレビューを一時停止します。

```csharp
using System;
using UnityEditor;
using YanK.Yasp.Editor;

public class PoseTool : EditorWindow
{
    private IDisposable pause;

    [MenuItem("Tools/Pose Tool")]
    private static void Open() => GetWindow<PoseTool>("Pose Tool");

    private void OnEnable() => pause = YaspPreview.Pause("Pose Tool");

    private void OnDisable() => pause.Dispose();
}
```

- **一時停止：** `Pause` から戻った時点で、シーンは元のポーズに戻り、`AnimationMode` も終了しています。渡した名前はユーザーに表示されます。2 番目の引数にキャラクターのオブジェクトをどれか渡すと、そのキャラクターだけを一時停止します。
- **再開：** すべての一時停止を Dispose すると、プレビューが続きます。同じものを 2 回 Dispose しても何も起きません。Unity がスクリプトを読み込み直すと、すべての一時停止が終わるので、`OnEnable` でもう一度呼び出してください。
- **Preview ボタン：** ユーザーは一時停止中でもプレビューを始められます。そのときは `Changed` が呼び出され、`IsRunning` が true になります。
- **状態：** `IsOn` はプレビューがあるかどうか（一時停止中も含む）、`IsRunning` は今オブジェクトを動かしているかどうか、`Root` はシーンの最上位にあるどのオブジェクトのプレビューかを表します。`Stop` はプレビューを終わらせます。

## 線とハンドルをコピーの上に描画する

エディターツールがキャラクターのコピーを表示するときは、`YaspSceneView` でキャラクターの線とハンドルをコピーの上に描画できます。名前空間は `YanK.Yasp.Editor` です。アセンブリ定義には、`YanK.Yasp.Editor` への参照が必要です。

次のウィンドウの `DrawOn` は、ウィンドウを閉じるまでそうします。コピーには、同じオブジェクトが同じ順序で必要です。

```csharp
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using YanK.Yasp.Editor;

public class StageTool : EditorWindow
{
    private readonly Dictionary<Transform, Transform> copies = new Dictionary<Transform, Transform>();
    private IDisposable showing;

    public void DrawOn(Transform character, Transform copy)
    {
        Transform[] from = character.GetComponentsInChildren<Transform>(true);
        Transform[] to = copy.GetComponentsInChildren<Transform>(true);
        copies.Clear();
        for (int i = 0; i < from.Length; i++) copies.Add(from[i], to[i]);
        showing?.Dispose();
        showing = YaspSceneView.ShowAs(Find);
    }

    private Transform Find(Transform original) => copies.TryGetValue(original, out Transform copy) ? copy : null;

    private void OnDisable() => showing?.Dispose();
}
```

- **コピーの上に描画されるもの：** チェーン、コライダー、Grabber、風の線とハンドル、Body タブの形状です。コピーの位置、回転、スケールを使います。コンストレイントの線とハンドルは、元の位置に描画されます。
- **設定：** 元のコンポーネントの設定を使います。コピーの上でハンドルをドラッグしても、変わるのは元のコンポーネントです。
- **戻り値：** `ShowAs` は、再描画のたびにボーンごとに何度もメソッドを呼び出します。検索せずに、辞書などから取り出してください。キャラクターのすべてのオブジェクトにコピーが必要です。足りないと、線がコピーから元のキャラクターまで伸びます。null を返すと、そのオブジェクトは元の位置に描画されます。戻り値が変わるときは、`SceneView.RepaintAll` を呼び出してください。
- **複数のツール：** 最後に `ShowAs` を呼び出したツールから順に使われ、null なら 1 つ前のツールに進みます。例外は null として扱われ、Console に表示されるのはツールごとに最初の 1 つだけです。
- **終了：** 戻り値を Dispose すると終わります。Unity がスクリプトを読み込み直したときも終わるので、`OnEnable` でもう一度 `ShowAs` を呼び出してください。
- **プレビュー：** [プレビュー](preview.md)が動かすのは元のキャラクターです。その動きを見るには、`YaspPreview.IsRunning` が true の間は null を返します。

## 新しいバージョンのデータ

より新しいバージョンの YASP で保存されたコンポーネントは何も行わず、プロパティを設定すると `InvalidOperationException` がスローされます。これは `IsFromNewerVersion` で確認できます。使うには、YASP を更新してください。

```csharp
using UnityEngine;
using YanK.Yasp;

public class SoftTail : MonoBehaviour
{
    private void Start()
    {
        foreach (YaspChain chain in GetComponentsInChildren<YaspChain>())
            if (!chain.IsFromNewerVersion) chain.ReturnStrength = 0.1f;
    }
}
```

## 自分でキャラクターをシミュレーションする

`YaspDescription` は、キャラクターのコンポーネントを読み取り、同じように動く `SimScene` を作ります。エディターツールは、Play Mode に入らず、シーンも変えずに、自分で物理を実行できます。`SimScene` については、[シーンなしでシミュレーションする](#シーンなしでシミュレーションする)を見てください。アセンブリ定義には、`YanK.Yasp`、`YanK.Yasp.Core`、`Unity.Mathematics` への参照が必要です。

次の例は、アニメーションの好きなフレームを、キャラクターのコピーで表示します。30 フレームごとに状態を保存し、そのフレームより前の最後の状態から始めるので、最初から再生した場合と同じ結果になります。

```csharp
using System;
using System.Collections.Generic;
using UnityEngine;
using YanK.Yasp;
using YanK.Yasp.Core;

public sealed class PhysicsTrack : IDisposable
{
    private const int FramesPerState = 30;

    private readonly YaspDescription description;
    private readonly Func<Transform, Transform> copyOf;
    private readonly Action<int> pose;
    private readonly float frameSeconds;
    private readonly List<SimState> states = new List<SimState>();
    private readonly SimScene scene;

    // How many of the states are still right, and the frame that comes next.
    private int count;
    private int next;

    // Original: the character with the components. CopyOf: finds the bone of the copy for one of the original.
    // Pose: puts the copy into the pose of the animation in a frame, and every bone that isn't animated into its rest pose.
    public PhysicsTrack(Transform original, Func<Transform, Transform> copyOf, Action<int> pose, float frameRate)
    {
        description = YaspDescription.Read(original);
        scene = description.CreateScene(useJobs: true);
        this.copyOf = copyOf;
        this.pose = pose;
        frameSeconds = 1f / frameRate;
    }

    public void Show(int frame)
    {
        int state = Math.Min(frame / FramesPerState, count - 1);
        if (frame < next || state * FramesPerState > next)
        {
            scene.Restore(states[state]);
            next = state * FramesPerState;
        }
        for (; next <= frame; next++)
        {
            if (next == count * FramesPerState)
            {
                if (count == states.Count) states.Add(new SimState());
                scene.Save(states[count++]);
            }
            pose(next);
            description.ReadInputs(scene, copyOf);
            scene.Advance(frameSeconds);
        }
        description.WriteOutputs(scene, copyOf);
    }

    // The animation is different from this frame on.
    public void AnimationChanged(int frame)
    {
        count = Math.Min(count, frame / FramesPerState + 1);
        if (next > frame) Rewind();
    }

    // False: this can't go on with the components, so make a new PhysicsTrack.
    public bool SettingsChanged()
    {
        if (!description.UpdateSettings(scene)) return false;
        count = Math.Min(count, 1);
        Rewind();
        return true;
    }

    public void Dispose() => scene.Dispose();

    private void Rewind()
    {
        if (count == 0) return;
        scene.Restore(states[count - 1]);
        next = (count - 1) * FramesPerState;
    }
}
```

次の例は、ボーンをパスに沿って配置し、そこからどれだけ揺れるかを求めます。シーンには何も書き込みません。

```csharp
using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using YanK.Yasp;
using YanK.Yasp.Core;
using YanK.Yasp.Editor;

public sealed class PathPreview : IDisposable
{
    private readonly YaspDescription description;
    private readonly SimScene scene;
    private readonly List<YaspWind> winds;
    private readonly IDisposable pause;

    public PathPreview(Transform character, YaspChain chain, IEnumerable<YaspCollider> globalColliders, IEnumerable<YaspWind> winds)
    {
        // First, so that Read finds the bones in their rest pose.
        pause = YaspPreview.Pause("Path Tool", character);
        description = YaspDescription.Read(character, globalColliders: globalColliders, adjust: d =>
        {
            int index = d.IndexOf(chain);
            if (index >= 0) d.Simulation.Chains[index].Motion.BonesAreAnimated = true;
        });
        scene = description.CreateScene(useJobs: true);
        this.winds = new List<YaspWind>(winds);
    }

    // Path: the local poses of the bones on the path. Swing: how far each of them has turned away from there.
    public void Advance(float deltaTime, IReadOnlyDictionary<Transform, LocalPose> path, Dictionary<Transform, quaternion> swing)
    {
        // Everything that isn't on the path is where it is in the scene.
        description.ReadInputs(scene);
        foreach (KeyValuePair<Transform, LocalPose> bone in path)
        {
            int node = description.IndexOf(bone.Key);
            if (node >= 0) description.SetInput(scene, node, bone.Value);
        }
        description.SetWinds(scene, YaspWinds.Read(winds));
        scene.Advance(deltaTime);
        foreach (KeyValuePair<Transform, LocalPose> bone in path)
        {
            int node = description.IndexOf(bone.Key);
            if (node >= 0) swing[bone.Key] = math.mul(math.inverse(bone.Value.Rotation), scene.GetOutputLocal(node).Rotation);
        }
    }

    public void Dispose()
    {
        pause.Dispose();
        scene.Dispose();
    }
}
```

- **入力：** どのフレームにも、アニメーションのポーズを渡してください。前のフレームの結果は渡さないでください。クリップをサンプリングする前に、クリップにないボーンも含めて、すべてのボーンを静止ポーズに戻します。そうしないと、`Restore` の後のフレームが正しくなりません。
- **別の場所から来るポーズ：** `scene.SetInputLocal` ではなく、`description.SetInput` を使ってください。`scene.SetInputLocal` では、上に Animator がないチェーンの最初のボーンが、元の場所にとどまります。`Simulation.Nodes` で `WorldInput` が true のノードには、`scene.SetInputWorld` を使います。たとえば `WorldPose.FromMatrix(obj.localToWorldMatrix, obj.rotation)` を渡します。
- **ノードの番号：** `Nodes[i]` は `SimScene` のノード `i` です。そのため、数値だけを持つスレッドでも、`i` を使って `SetInput`、`SetInputWorld`、`GetOutputLocal` を呼び出せます。Tip Offset がある場合、最後のボーンの先端は null で、入力はいりません。`IndexOf` はオブジェクトのノードを返し、`MovedNodes` はチェーンやコンストレイントが動かせるノードの一覧です。
- **静止ポーズ：** `Read` と `UpdateSettings` は、シーンの今のポーズを使います。[プレビュー](preview.md)の実行中は、先に[一時停止](#プレビューを一時停止する)してください。ほかのものがキャラクターを動かした場合は、その前のローカルのポーズを `rest` に渡します。
- **オフになっているもの**も記述に含まれますが、動きません。そのため、コンポーネントをオフにしたコピーではなく、元のキャラクターを読み取ってください。
- **グローバルコライダーと風：** キャラクターの下にないグローバルコライダーは、`globalColliders` に渡します。`SetWinds` を呼び出さない限り、風は吹きません。毎フレーム、入力の後、`Advance` の前に呼び出してください。
- **コンポーネントと違う設定：** `adjust` は、コンポーネントを読み取るたびに呼び出されます。そのため、`Simulation` に加えた変更は、`UpdateSettings` の後も残ります。変えられるのは設定だけです。すべてのコンストレイントで `Settings` の `SmoothingSeconds` を 0 にし、Hold In World を使わなければ、コンストレイントに状態はいりません。どのフレームも、そのまま正しく計算できます。
- **コンポーネントが変わったとき：** `UpdateSettings` は、新しい設定を反映します。前に保存した状態は古い設定での動きなので、捨ててください。コンポーネント、ボーン、ソース、コライダーが違うとき、Tip Offset、Ignored、Branch Mode、Global が違うとき、Hierarchy での順序が違うときは、false を返し、何も変更しません。その場合は、`Read` と `CreateScene` をもう一度呼び出してください。
- **Bones Are Animated** は、Play Mode と同じように働きます。オフの間、ボーンのアニメーションはスケールだけが使われます。
- **長いフレーム：** `Advance` が 1 回に進めるのは、最大 0.1 秒です。それより長い場合は、何回かに分けて呼び出してください。
- **テレポート**は検出されません。キャラクターが別の場所に移るフレームでは、`Advance` の前に、すべてのチェーンで `scene.Block.BringChain(i)` を呼び出し、次に `scene.Block.IgnoreMovement()` を呼び出してください。そうしないと、ボーンが大きく揺れます。
- **含まれないもの：** プロジェクト設定の 1 秒あたりのステップ数、Pause When Invisible、Movement Base、つかむ操作です。使うときは、`scene.Block.StepRule` を設定し、`SetChainPaused`、`SetMovementBase`、`Grab` を呼び出してください。
- **スレッド：** `Read`、`UpdateSettings`、`ReadInputs`、`WriteOutputs`、`IndexOf`、`YaspWinds.Read` は、メインスレッドでだけ使えます。それ以外は、`useJobs` を使わなければ、どのスレッドでも使えます。別のスレッドが記述を使っている間は、`UpdateSettings` を呼び出さないでください。そのスレッド用に、もう 1 つ読み取ってください。

## シーンなしでシミュレーションする

`SimScene` は、コンポーネントを使わずに、単純な数値から同じシミュレーションを実行します。たとえば、エディターでアニメーションをベイクするときに使います。名前空間は `YanK.Yasp.Core` です。アセンブリ定義には、`YanK.Yasp.Core` と `Unity.Mathematics` への参照が必要です。

`Save` は、以降のフレームに必要なものをすべて `SimState` にコピーします。`Restore` は、その状態に戻します。その後のフレームは、間に何も起きなかった場合とまったく同じになります。

次の例は、60 フレームごとに状態を保存します。変更があったときは、まだ正しい最後の状態から始めます。

```csharp
using System;
using System.Collections.Generic;
using YanK.Yasp.Core;

public sealed class Bake : IDisposable
{
    private const int FramesPerState = 60;

    private readonly SimScene scene;
    private readonly List<SimState> states = new List<SimState>();

    // How many of the states are still right. The others are only kept to be used again.
    private int count;

    public Bake(SimDescription description) => scene = new SimScene(description, useJobs: true);

    // First: the first frame that has changed since the last time.
    // SetInput: calls SetInputLocal and SetInputWorld for a frame.
    public void Run(int first, int last, Action<SimScene, int> setInput, Action<SimScene, int> readOutput)
    {
        count = Math.Min(count, first / FramesPerState + 1);
        if (count > 0) scene.Restore(states[count - 1]);
        for (int frame = Math.Max(count - 1, 0) * FramesPerState; frame <= last; frame++)
        {
            if (frame % FramesPerState == 0)
            {
                count = frame / FramesPerState + 1;
                if (count > states.Count) states.Add(new SimState());
                scene.Save(states[count - 1]);
            }
            setInput(scene, frame);
            scene.Advance(1f / 60f);
            readOutput(scene, frame);
        }
    }

    public void Dispose() => scene.Dispose();
}
```

- **サイズ：** `Advance` の後、次の入力の前に保存してください。そうしないと、状態は新しい入力も保持することになります。大きさは `SizeInBytes` で分かります。同じ `SimState` にもう一度保存しても、ガベージは発生しません。
- **`Restore` の後の入力：** どのフレームの入力も、前のフレームの結果ではなく、アニメーションのポーズにしてください。`Restore` の後は、前のフレームの結果が変わります。
- **設定**は状態に含まれません。設定とは、チェーンの動き方、ウェイト、コライダー、何がオンになっているかなど、ポーズ以外のすべてのことです。静止ポーズも設定に入ります。先に設定してから、`Restore` を呼び出してください。設定は次のフレームから反映されます。
- **別の `SimScene`** でも、同じ記述から作られていれば、その状態から続けられます。ノード、チェーン、コンストレイントが異なると、`Restore` は `ArgumentException` をスローし、何も変更しません。
- **Burst** では、丸め方が異なります。まったく同じ数値にするには、両方のシミュレーションを Burst ありで実行するか、両方とも Burst なしで実行する必要があります。
- **スレッド：** `useJobs: true` の場合、`SimScene` はメインスレッドでだけ使ってください。`useJobs: false` の場合は、どのスレッドでも作成、使用、破棄ができますが、同時に使えるのは 1 つのスレッドだけです。このときは Burst なしで実行されるので、かなり遅くなります。別々の `SimScene` は同時に実行できます。1 つの `SimState` から始めることもできますが、その `SimState` に何も保存していない間に限ります。

### 関節をつかむ

`Grab` は、次のフレームから、チェーンの関節をワールド内の指定した位置でつかみます。ルートと関節の間のボーンは、届く範囲でそこへ動き、関節より下のものはすべて関節から垂れ下がります。`MoveGrab` は手を動かします。1 フレームに複数のステップがあるときは、関節は前の位置からの経路をたどります。`Release` は手を離し、ボーンはそのときの速度のまま揺れ続けます。1 つのチェーンの複数の関節を、同時につかむこともできます。

次の例は、マウスの下にあるボーンをドラッグします。

```csharp
using Unity.Mathematics;
using YanK.Yasp.Core;

public sealed class DragBone
{
    private readonly SimScene scene;
    private readonly int chain;
    private int node = -1;
    private float depth;
    private float3 offset;

    public DragBone(SimScene scene, int chain)
    {
        this.scene = scene;
        this.chain = chain;
    }

    // The ray from the camera through the mouse. Holds the joint where it is now, so that nothing jumps.
    public bool Press(float3 origin, float3 direction)
    {
        if (!scene.TryFindBoneOnRay(chain, origin, direction, 0.02f, out FoundBone found)) return false;
        node = found.Node;
        depth = found.Depth;
        float3 joint = scene.GetOutputWorld(node).Position;
        offset = joint - (origin + math.normalize(direction) * depth);
        scene.Grab(chain, node, joint);
        return true;
    }

    // Before the next Advance. The joint keeps its distance from the camera.
    public void Drag(float3 origin, float3 direction)
    {
        if (node >= 0) scene.MoveGrab(chain, node, origin + math.normalize(direction) * depth + offset);
    }

    public void Release()
    {
        if (node >= 0) scene.Release(chain, node);
        node = -1;
    }
}
```

- **ボーンを探す：** `TryFindBone` は点に最も近いボーンを、`TryFindBoneOnRay` はレイに沿って最初にあるボーンを見つけます。Reach は、ボーンの表面がどこまで離れていてもよいかを表します。`Node` はボーンの末端の関節、`Place` はボーン上で最も近い位置、`Depth` はその位置までのレイに沿った距離です。
- **動かせない関節：** `CanBeMoved` は、関節より上に回転できるボーンがあるかどうかを示します。チェーンの最初の関節のように動かせない関節は、その場にとどまります。
- **つかまれているもの：** `IsGrabbed` は、チェーンのいずれかの関節がつかまれているかどうかを示し、`TryGetGrab` は、関節をつかんでいる手の位置を示します。`ReleaseAll` は、チェーンのすべての関節を離します。`SimState` は、つかまれているものも保持します。
- **速さ：** チェーンの `ChainMotion` にある `GrabFollow` で決まります。範囲は 0 から 1 までで、初期値は 0.5 です。1 では、ボーンは届く範囲で、どのステップでも手の位置にあります。0 では、Return と、Sway または Inertia だけがボーンをそこへ動かします。
- **届かないとき：** ボーンは Stretch Limit の範囲まで伸び、できるだけ手に近い位置で止まります。自動的に離れることはありません。また、手に近づくためにコライダーを通り抜けることもありません。
- **角度の制限**は、コライダーより優先されます。Hinge や Polar の制限が強いと、ボーンは、手に最も近いとは限らないポーズで止まることがあります。
- **ポーズ：** `ReleaseAndPose` は手を離し、ルートから関節までのボーンは、最後に表示された形を保ちます。それ以降はその形を中心に揺れ、重力には引っ張られません。`IsPosed` は、チェーンにポーズがあるかどうかを示します。`TryGetPose` と `SetPose` は、関節ごとのポーズを、入力ポーズに対する回転として読み書きします。`ClearPose` を呼び出すと、ボーンは揺れながら元に戻ります。`SimState` は、ポーズも保持します。

### 風、落ち着かせる処理、一時停止、乗り物

- **風：** `SetWind` は、チェーンに `ChainWind` を設定します。これには、ワールドでの `Direction` と、[YASP Wind](wind.md) と同じ `Strength`、`Turbulence`、`GustSpeed` があります。もう一度設定するまで、そのまま有効です。各ボーンが受ける風の量は、`JointSettings` の `Wind` で決まります。設定しない限り 0 です。風をすべて受けるには、1 にしてください。
- **落ち着かせる処理：** `Settle(chain, seconds)` は、次のフレームの始めに、チェーンをその場で指定した秒数だけ動かします。`Settle(seconds)` は、すべてのチェーンで同じことを行います。
- **一時停止：** `SetChainPaused` は、もう一度設定するまで、次のフレームからチェーンを止めます。ボーンはその場にとどまります。
- **ポーズから続ける：** `SetResumePose` は、関節に、今表示されているローカルのポーズを設定します。`ResumeChain` は、次のフレームで、チェーンをそのポーズから速度のない状態で始めます。関節は、`ChainDescription` の `Nodes` の中でのインデックスで渡します。NaN は不明という意味で、その部分は入力ポーズから始まります。`ResumeChain` は、`scene.Block.SetChainActive` の後で呼び出してください。
- **乗り物：** `SetMovementBase` は、車やエレベーターのポーズを、ワールド空間でチェーンに設定します。毎フレーム、フレームの前に設定してください。乗り物が記述のノードの 1 つなら、そのノードを渡し、そうでなければ -1 を渡します。`ClearMovementBase` で解除します。別の乗り物に替えるときは、`ClearMovementBase` を呼び出し、乗り物なしで 1 フレーム進めてから、新しい乗り物を設定してください。そうしないと、2 つの乗り物の間の距離でボーンが揺れます。

### コンストレイントを 1 つだけ計算する

`ConstraintFollower` は、1 つのコンストレイントのソースが、あるフレームで対象をどこに導くかを、`SimScene` なしで計算します。シミュレーションも同じコードを使っています。自分のジョブの中で、Burst ありでもなしでも使えます。どのスレッドでも使えます。

フレームごとに新しく作り、ソースを追加してから、`TrySolve` を呼び出します。次の例では、アイテムを左手から右手に持ち替えます。

```csharp
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using YanK.Yasp.Core;

[BurstCompile]
public struct HandOver : IJobParallelFor
{
    // In the world.
    [ReadOnly] public NativeArray<RigidTransform> LeftHand;
    [ReadOnly] public NativeArray<RigidTransform> RightHand;
    [ReadOnly] public NativeArray<float> LeftWeight;
    [ReadOnly] public NativeArray<float> RightWeight;

    // The local pose of the item in its own animation.
    [ReadOnly] public NativeArray<LocalPose> Animated;

    // Where the item is in the space of each hand.
    public RigidTransform LeftOffset;
    public RigidTransform RightOffset;

    // What the item is below. WorldPose.Identity if it has no parent.
    public WorldPose Parent;

    [WriteOnly] public NativeArray<LocalPose> Results;

    public void Execute(int frame)
    {
        var follower = new ConstraintFollower(ConstraintKind.Parent);
        follower.Add(LeftHand[frame], LeftWeight[frame], LeftOffset);
        follower.Add(RightHand[frame], RightWeight[frame], RightOffset);

        ConstraintSettings settings = ConstraintSettings.Default;
        settings.Options = ConstraintOptions.TargetIsAnimated;
        SimErrors errors = SimErrors.None;
        follower.TrySolve(settings, 1f, Parent, Animated[frame], out LocalPose result, ref errors);
        Results[frame] = result;
    }
}
```

- **ソース：** `Add` は Scale 以外の種類で使い、Scale では `AddScale` を使います。ソースごとのオフセットがあるのは Parent だけで、ほかの種類では設定の `Offset` を使います。ウェイトが 0 のソースは影響しません。
- **設定：** `ConstraintSettings.Default` から始めてください。`TargetIsAnimated` がないと、コンストレイントはアニメーションではなく `Rest` とブレンドします。
- **Aim と Look At** では、`UpMode` が `TowardNode` か `NodeRotation` のとき、`SetUpNode` が必要です。
- **結果：** 対象のローカルのポーズです。ワールドでのポーズは `Parent.Child(result)` で求めます。コンストレイントが制御しない部分は、アニメーションのままです。
- **追従する相手がないとき：** ウェイトがすべて 0 のときや、Aim の方向が決まらないとき、`TrySolve` は false を返します。その場合も、結果はそのまま使えます。結果はアニメーションのポーズで、`TargetIsAnimated` がなければ静止ポーズです。
- **1 つのオブジェクトに複数のコンストレイントがあるとき：** 1 つの結果を、次のコンストレイントのアニメーションのポーズとして渡します。
- **含まれないもの：** Smoothing Seconds、Hold In World、Rebake On Release は、前のフレームに依存するので含まれません。

### グローバルコライダー

`GlobalColliders` は、ほかのキャラクターの手など、いくつものシミュレーションが共有するコライダーを保持します。それぞれの記述に入れる必要はありません。追加や削除をしても、何も作り直されません。

```csharp
using System;
using System.Collections.Generic;
using Unity.Mathematics;
using YanK.Yasp.Core;

public sealed class SharedHand : IDisposable
{
    private readonly GlobalColliders globals = new GlobalColliders();
    private readonly List<SimScene> scenes = new List<SimScene>();
    private readonly int hand;

    public SharedHand()
    {
        hand = globals.Add(1);
        globals.SetSettings(hand, new ColliderSettings { Kind = ColliderKind.Sphere, Radius = 0.05f, Rotation = quaternion.identity });
    }

    // Chains: how many chains the description of the scene has.
    public void Use(SimScene scene, int chains)
    {
        scene.Block.Globals = globals;
        for (int chain = 0; chain < chains; chain++) scene.Block.SetChainGlobals(chain, true);
        scenes.Add(scene);
    }

    public void Advance(float3 handPosition, float deltaTime)
    {
        WorldPose pose = WorldPose.Identity;
        pose.Position = handPosition;
        globals.SetPose(hand, pose);
        globals.Update();
        foreach (SimScene scene in scenes) scene.Advance(deltaTime);
    }

    // The scenes stop using the colliders first.
    public void Dispose()
    {
        foreach (SimScene scene in scenes) scene.Block.Globals = null;
        globals.Dispose();
    }
}
```

- **毎フレーム：** 動いたものに `SetPose` を呼び出し、次に `Update` を 1 回呼び出してから、すべてのシミュレーションを実行します。どれかが実行されている間は、何も変更できません。
- **ポーズ**は、ワールド空間で指定します。コライダーは、もう一度 `SetPose` が呼び出されるまで、その場にとどまります。`moves` は、`false` を渡さない限りオンです。オンの場合、コライダーは次のフレームの間にその位置へ動きます。オフの場合は、フレームが始まる時点でその位置にあります。新しいコライダーは、最初のポーズが設定されるまで何にも触れません。`Hide` の後は、またポーズが設定されるまで何にも触れません。
- **順序：** `Add` には数値を渡します。数値の小さいものから先に押します。この数値は、いつ追加したかではなく、たとえば名前から求めるなどして、何のコライダーかを表すものにしてください。そうしないと、どのキャラクターが先に現れたかによって結果が変わります。
- **インデックスと ID：** `Add` は、新しいコライダーのインデックスを返します。`RemoveAt` の後は、最後のコライダーが、削除されたもののインデックスに移ります。`IdAt` は、変わることも再利用されることもない ID を返します。
- **チェーン**がこれらのコライダーに当たるのは、`scene.Block.Globals` を設定し、`SetChainGlobals` でオンにした後です。その前は当たりません。`SetChainGlobals` の最後の引数には、チェーンが除外するコライダーの ID を並べます。たとえば、自分のボーンにあるものや、もともと自分のリストに入っているものです。
- **破棄：** 作成した側が、破棄も行います。1 つのシミュレーションに属するものではないので、`SimState` には含まれません。
