# 腳本

所有東西都在 `YanK.Yasp` 這個 namespace。你的腳本有 assembly definition 的話，要加上 `YanK.Yasp` 的參照。

Inspector 裡的每個設定，都是元件的屬性。改了從下一次模擬開始生效，動作會接著進行。

超出範圍的值，會被移回範圍內。

## 改設定

一個數字代表整條鏈都一樣。`CurveValue` 會加一條從 root（0）到末端（1）的曲線，乘上這個數字。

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

## 複製設定：Capture 和 Apply

`Capture` 傳回 Inspector 裡線下面所有設定和 Radius 的複本。`Apply` 把它複製進一條鏈。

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

preset 裡是同樣的設定，但沒有 Radius。`ApplyTo` 和 Inspector 的 **Presets** 一樣，鏈的 Radius 維持原樣。`CopyFrom` 把設定存進 preset。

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

## 產生有鏈的物件

有鏈的物件可以先產生，在同一幀之後再放到定位。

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

如果帽子最上層的物件上有鏈，而角色有 Animator、也是這一幀才出現的，就把位置直接交給 `Instantiate`。見[移動第一根骨頭](order-and-teleports.md#移動第一根骨頭)，要對有鏈的物件呼叫 `Transform.Rotate` 之前也請先看。

## 瞬移

把角色移到別的地方之後，呼叫 `Teleport`。骨頭會跟過去，保持它們的形狀和晃動。Detect Teleports 關掉時也有效。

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

## 重新開始：ResetMotion

`ResetMotion` 把骨頭放回它們繞著晃的姿勢，並且停止晃動。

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

## 先跑幾秒：Settle

`Settle` 讓鏈在下一幀顯示之前，先在原地跑幾秒，周圍的東西都不動。鏡頭切換之後，頭髮就已經垂成該有的樣子，也不會晃。同一幀之前呼叫好幾次不會累加，取最長的。停用的鏈會在啟用時才跑。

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

`YaspSimulation.Settle(seconds)` 讓場景裡所有啟用過的鏈先跑，`YaspSimulation.Settle(character, seconds)` 則是 root 在這個角色上或它底下的鏈，從沒啟用過的也算。這兩個只在 Play Mode 有效。`YaspChain.Settle` 在[預覽](preview.md)裡也有效。

每跑一秒，花的工夫和實際動一秒一樣。秒數是負數、NaN 或無限大時，會丟出 `ArgumentOutOfRangeException`。

## 搭車：SetMovementBase

`YaspSimulation.SetMovementBase` 一次設定一個角色所有鏈的 [Movement Base](order-and-teleports.md#movement-base)：在這個物件上或它底下的鏈，以及 root 在那裡的鏈。傳 null 會拿掉。不在 Play Mode 也有效。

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

車子不一定要在 Hierarchy 裡角色的上面。上下車時骨頭不會跳。

## 在模擬之前移動骨頭

每次 YASP 讀取場景之前，同一幀裡都會呼叫 `YaspSimulation.BeforeSimulate`，不管 **Timing** 是哪一種。在裡面改的東西，這一幀就算數。要移動鏈的骨頭時，把那條鏈的 **Bones Are Animated** 打開。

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

如果鏈在這一幀才加上去，而角色上一幀就已經在了，你給第一根骨頭的姿勢也會變成它的靜止姿勢。

## 在模擬之後讀骨頭

骨頭寫入之後，同一幀裡每次都會呼叫 `YaspSimulation.AfterSimulate`。在 `LateUpdate` 裡，骨頭還是模擬之前的姿勢。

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

場景裡沒有任何 YASP 元件時，不會呼叫它。一個腳本丟出的例外會顯示在 Console，其他腳本照樣會被呼叫。

## 讀鏈的數值

`Outputs` 有和 [YASP Animator Output](animator-output.md) 一樣的值：`Angle`、`Stretch` 和 `Squash`，都在 0 到 1 之間，還有 `IsGrabbed` 和 `IsPosed`。它們是上一次模擬的結果。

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

要送到 Animator，就加上這個元件：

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

## 加一條鏈

鏈在第一次啟用時取得靜止姿勢。所以先把它加到停用的物件上，全部設定好再啟用那個物件。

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

## 抓取和擺姿勢

只有打開 **Can Be Grabbed** 的鏈能被抓，而且只在 Play Mode 裡。見[抓取和擺姿勢](grabbing.md)。

這個範例用指標拉骨頭，例如遊戲手把的指標：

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

- **抓：** `YaspSimulation.TryGrab` 抓住所有鏈裡離一個點最近的關節，或離一條射線最近的，射線上的第一根骨頭優先。距離是骨頭的表面最遠可以離多遠。`YaspChain.Grab` 抓住一根指定骨頭的位置；加上 `atTip` 時，抓的是最後一根骨頭的末端。關節會留在原地直到 `MoveTo`；用 `Grab` 時則往你傳入的位置去。
- **一個 `ChainGrab`** 就是一隻手。`MoveTo` 設定關節從下一次模擬開始要去哪裡。`Release` 放開，`ReleaseAndPose` 放開並留下姿勢。放開之後 `IsHeld` 永遠是 false，手自己放開時也一樣。`Chain`、`Bone`、`AtTip` 和 `Position` 告訴你它抓著什麼、在哪裡。`GetGrabs` 列出抓著一條鏈的所有手。
- **現在，或上一次模擬：** 鏈的 `IsGrabbed` 和 `IsPosed` 是現在的狀態，呼叫完馬上就會變。`Outputs.IsGrabbed` 和 `Outputs.IsPosed` 是上一次模擬的結果，和 YASP Animator Output 一樣。
- **事件**在模擬之後送出：`Grabbed` 和 `Released` 帶著 `ChainGrab`，`Posed` 和 `PoseCleared` 帶著鏈。手自己放開時也會送 `Released`。擺過姿勢的骨頭全部被刪掉或加進 **Ignored** 時，也會送 `PoseCleared`，但鏈關著時不會。
- **姿勢：** `CapturePose` 把姿勢變成單純的數字，可以存起來或傳出去。`ApplyPose` 換成另一個姿勢，骨頭會自己過去。空的姿勢等於 `ClearPose`。這些都需要 **Can Be Posed**。每個 `BonePose` 用骨頭在 `GetBones` 清單裡的位置代表它，root 在最前面；只要鏈的骨頭一樣，在哪裡順序都一樣。
- 鏈不能被抓、被停用，以及不在 Play Mode 時，抓取會傳回 null 或 false。鏈一啟用，`YaspChain.Grab` 就可以用。`YaspSimulation.TryGrab` 只找得到上一次模擬有在跑的鏈：第一次模擬之前會傳回 false，剛重新啟用的鏈也還找不到。

這個範例記住手最後留給頭髮的形狀，之後再還原：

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

## 多人同步：分享抓取和姿勢

YASP 不會透過網路傳任何東西。但擁有角色的那台電腦，可以讀出抓著什麼、擺了什麼姿勢，在其他電腦上套用，大家就會看到一樣的結果。訊息怎麼傳過去，由多人連線的框架決定。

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

- 每一台電腦上，這條鏈的 **Can Be Grabbed** 和 **Can Be Posed** 要一樣。
- 骨頭用它在 `GetBones` 裡的位置傳送，只要鏈的骨頭一樣，每台電腦上都相同。手的位置相對於角色傳送，所以角色在哪裡都可以。
- 擁有角色的電腦在模擬之後讀。其他電腦在下一次模擬之前，套用最後收到的訊息。

## 改 constraint 的來源

`Sources` 是一個清單。拿到的來源是複本，改完要寫回去。偏移由腳本自己設，像下面這樣：**Activate** 和 **Zero Offsets** 只有 Inspector 裡有。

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

## 手動模擬

[專案設定](project-settings.md)的 **Timing** 設成 **Manual** 時，什麼都不會動，直到腳本呼叫 `YaspSimulation.Simulate`，傳入距離上次呼叫的秒數。Timing 是其他值時，呼叫它會丟出 `InvalidOperationException`。

```csharp
using UnityEngine;
using YanK.Yasp;

public class SimulateByHand : MonoBehaviour
{
    private void LateUpdate() => YaspSimulation.Simulate(Time.deltaTime);
}
```

## 改專案設定

指定[專案設定](project-settings.md)建立的那個檔案。在 Editor 裡，Play Mode 結束後，修改會留在檔案裡。

```csharp
using UnityEngine;
using YanK.Yasp;

public class SlowMotion : MonoBehaviour
{
    [SerializeField] private YaspSettings settings;

    public void KeepHairAtFullSpeed(bool on) => settings.Clock = on ? SimulationClock.Unscaled : SimulationClock.Scaled;
}
```

## 暫停預覽

Editor 工具和[預覽](preview.md)移動同樣的物件時，會互相蓋掉對方的姿勢。這時可以用 `YaspPreview` 暫停預覽。它在 `YanK.Yasp.Editor` 這個 namespace。assembly definition 要參照 `YanK.Yasp.Editor`。

這個視窗開著時，預覽會暫停：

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

- **暫停：** `Pause` 回傳之前，場景已經回到自己的姿勢，`AnimationMode` 也已經放開。使用者會看到你傳入的名稱。第二個參數傳入角色的任一個物件，就只暫停那個角色。
- **繼續：** 所有的暫停都 Dispose 之後，預覽才會繼續。同一個 Dispose 兩次沒有作用。Unity 重新載入腳本時，所有的暫停都會結束，所以要在 `OnEnable` 裡重新要求。
- **Preview 按鈕：** 使用者還是可以開始預覽。這時會呼叫 `Changed`，`IsRunning` 是 true。
- **狀態：** `IsOn` 是有沒有預覽，暫停中也算；`IsRunning` 是現在有沒有在移動物件；`Root` 是正在預覽場景頂端的哪個物件。`Stop` 會結束預覽。

## 把線框和把手畫在複本上

Editor 工具在別的地方顯示角色的複本時，可以用 `YaspSceneView` 把角色的線框和把手畫在複本上。它在 `YanK.Yasp.Editor` 這個 namespace。assembly definition 要參照 `YanK.Yasp.Editor`。

這個視窗的 `DrawOn` 會這樣做，直到視窗關閉。複本要有同樣的物件，順序也一樣：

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

- **畫在複本上的：** 鏈、collider、Grabber 和風的線框和把手，還有 Body 分頁的形狀，用的是複本的位置、旋轉和縮放。constraint 的線和把手還是畫在原本的位置。
- **設定：** 讀的是原本的元件。在複本上拖曳把手，改的也是原本的元件。
- **回傳值：** 每次重畫，`ShowAs` 都會為每根骨頭呼叫你的方法很多次，所以要用查表的，不要搜尋。角色的每個物件都要有複本，不然線會從複本拉到原本的角色。回傳 null，那個物件就畫在原本的位置。回傳值改變時，呼叫 `SceneView.RepaintAll`。
- **好幾個工具：** 先問最後呼叫 `ShowAs` 的，它回傳 null 就問前一個。丟出例外當作 null，每個工具只有第一個例外會顯示在 Console。
- **結束：** Dispose 回傳的物件就會結束。Unity 重新載入腳本時也會結束，所以要在 `OnEnable` 裡重新呼叫 `ShowAs`。
- **預覽：** [預覽](preview.md)移動的是原本的角色。要看到預覽的動作，`YaspPreview.IsRunning` 是 true 時回傳 null。

## 新版本存的資料

元件如果是較新版的 YASP 存的，它什麼都不會做，設定屬性會丟出 `InvalidOperationException`。可以用 `IsFromNewerVersion` 判斷。要使用它，請更新 YASP。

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

## 自己模擬一個角色

`YaspDescription` 讀取角色的元件，做出動作和它一樣的 `SimScene`。Editor 工具可以用它自己跑物理，不用進 Play Mode，也不會改到場景。`SimScene` 的說明在[不用場景的模擬](#不用場景的模擬)。assembly definition 要參照 `YanK.Yasp`、`YanK.Yasp.Core` 和 `Unity.Mathematics`。

這個範例在角色的複製品上顯示動畫的任何一幀。它每 30 幀存一次狀態，從那一幀之前的最後一個狀態開始跑，所以結果和從頭播放一樣。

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

這個範例把骨頭擺在一條路徑上，算出它們從那裡晃開多少。它不會寫入場景。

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

- **輸入：** 每一幀都要給動畫的姿勢，不能給上一幀的結果。取樣 clip 之前，先把所有骨頭放回靜止姿勢，clip 裡沒有的骨頭也要。不然 `Restore` 之後的幀會是錯的。
- **別處來的姿勢：** 用 `description.SetInput`，不要用 `scene.SetInputLocal`。用後者時，上面沒有 Animator 的鏈，第一根骨頭會留在原地。`Simulation.Nodes` 裡 `WorldInput` 為 true 的節點要用 `scene.SetInputWorld`，例如給它 `WorldPose.FromMatrix(obj.localToWorldMatrix, obj.rotation)`。
- **節點的編號：** `Nodes[i]` 就是 `SimScene` 的節點 `i`，所以只有數字的執行緒可以用 `i` 呼叫 `SetInput`、`SetInputWorld` 和 `GetOutputLocal`。有 Tip Offset 時，最後一根骨頭的尾端是 null，不用給輸入。`IndexOf` 找出物件的節點，`MovedNodes` 是鏈或 constraint 會動到的節點。
- **靜止姿勢：** `Read` 和 `UpdateSettings` 用場景裡現在的姿勢。[預覽](preview.md)在跑時，先[暫停它](#暫停預覽)。角色被其他東西動過時，把之前的 local 姿勢傳給 `rest`。
- **關掉的元件**也在描述裡，但不會動。所以要讀原本的角色，不要讀元件關著的複製品。
- **全域 collider 和風：** 不在角色底下的全域 collider 要傳給 `globalColliders`。沒有呼叫 `SetWinds` 就沒有風。每一幀都要呼叫，在給完輸入之後、`Advance` 之前。
- **和元件不同的設定：** 每次讀完元件都會呼叫 `adjust`，所以它在 `Simulation` 裡改的東西，`UpdateSettings` 之後也還在。它只能改設定。把每個 constraint 的 `Settings` 裡的 `SmoothingSeconds` 設成 0，而且沒有打開 Hold In World 時，constraint 不需要狀態：任何一幀都能直接算對。
- **元件改了：** `UpdateSettings` 會套用新的設定。之前存的狀態是舊設定的動作，要丟掉。元件、骨頭、來源或 collider 不同，Tip Offset、Ignored、Branch Mode 或 Global 不同，或 Hierarchy 裡的順序不同時，它傳回 false，什麼都不改。這時要重新呼叫 `Read` 和 `CreateScene`。
- **Bones Are Animated** 和 Play Mode 一樣：關著時，骨頭的動畫只有縮放有作用。
- **很長的幀：** `Advance` 一次最多跑 0.1 秒。更長時分成幾次呼叫。
- **瞬移**不會自動偵測。角色換到別處的那一幀，在 `Advance` 之前，對每條鏈呼叫 `scene.Block.BringChain(i)`，再呼叫 `scene.Block.IgnoreMovement()`。不然骨頭會甩得很遠。
- **不包含的：** 專案設定的每秒步數、Pause When Invisible、Movement Base 和抓取。要用時設定 `scene.Block.StepRule`，並呼叫 `SetChainPaused`、`SetMovementBase` 和 `Grab`。
- **執行緒：** `Read`、`UpdateSettings`、`ReadInputs`、`WriteOutputs`、`IndexOf` 和 `YaspWinds.Read` 只能在主執行緒使用。沒有 `useJobs` 時，其他的都可以在任何執行緒使用。別的執行緒在用這份描述時，不要呼叫 `UpdateSettings`，另外讀一份給那個執行緒用。

## 不用場景的模擬

`SimScene` 用單純的數字跑同樣的模擬，不需要任何元件，例如在 Editor 裡烘焙動畫。它在 `YanK.Yasp.Core` 這個 namespace。assembly definition 要參照 `YanK.Yasp.Core` 和 `Unity.Mathematics`。

`Save` 把之後的幀需要的所有東西複製進一個 `SimState`。`Restore` 回到那個狀態。之後的幀會和中間什麼都沒發生過時完全一樣。

這個範例每 60 幀存一次狀態。有修改時，從最後一個還正確的狀態開始。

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

- **大小：** 在 `Advance` 之後、下一次輸入之前存。不然狀態還得保留新的輸入。`SizeInBytes` 告訴你它有多大。重複存進同一個 `SimState` 不會產生垃圾。
- **`Restore` 之後的輸入：** 每一幀的輸入都要是動畫的姿勢，不能是上一幀的結果。`Restore` 之後，上一幀的結果會不一樣。
- **設定**不在狀態裡。設定就是姿勢以外的所有東西，例如鏈的動作、權重、collider、哪些有啟用，還有靜止姿勢。先設定好再 restore。它們從下一幀開始生效。
- **另一個 `SimScene`** 只要是用同一份描述建立的，就能從這個狀態接著跑。節點、鏈或 constraint 不同時，`Restore` 會丟出 `ArgumentException`，什麼都不改。
- **Burst** 的捨入方式不同。要得到同樣的數字，兩邊都要用 Burst，或都不用。
- **執行緒：** `useJobs: true` 時，`SimScene` 只能在主執行緒使用。`useJobs: false` 時，可以在任何執行緒建立、使用和 Dispose，但同時只能有一個執行緒在用。這時不會用 Burst，會慢很多。不同的 `SimScene` 可以同時跑，也可以從同一個 `SimState` 開始，只要沒有人存進那個 `SimState`。

### 抓住關節

`Grab` 從下一幀開始，把鏈的一個關節抓在世界裡的某個位置。root 到這個關節之間的骨頭，在搆得到的範圍內往那裡去，關節底下的全部從它垂下來。`MoveGrab` 移動手的位置。一幀有好幾步時，關節會沿著從上一個位置過來的路徑走。`Release` 放手，骨頭帶著當時的速度繼續晃。一條鏈可以同時被抓住好幾個關節。

這個範例用滑鼠拖曳底下的骨頭：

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

- **找骨頭：** `TryFindBone` 找離一個點最近的骨頭，`TryFindBoneOnRay` 找沿著射線的第一根。Reach 是骨頭表面最遠可以離多遠。`Node` 是骨頭末端的關節，`Place` 是骨頭上最近的位置，`Depth` 是那裡沿著射線有多遠。
- **不能動的關節：** `CanBeMoved` 告訴你關節上面有沒有能轉的骨頭。不能動的關節，例如鏈的第一個，會留在原地。
- **抓著什麼：** `IsGrabbed` 告訴你鏈有沒有任何關節被抓著，`TryGetGrab` 告訴你某個關節的手在哪裡。`ReleaseAll` 放開這條鏈的所有關節。`SimState` 會記住抓著什麼。
- **多快：** 鏈的 `ChainMotion` 裡的 `GrabFollow`，0 到 1，一開始是 0.5。1：每一步骨頭都在手的位置，在搆得到的範圍內。0：只靠 Return，和 Sway 或 Inertia 帶過去。
- **搆不到：** 骨頭最多拉長到 Stretch Limit，停在離手最近的地方，不會自己放開。過去的途中不會穿過 collider。
- **限制**比 collider 優先。Hinge 或 Polar 的限制很強時，骨頭可能停在一個不是最近的姿勢。
- **姿勢：** `ReleaseAndPose` 放開，從 root 到這個關節的骨頭維持上一次顯示的形狀。之後就繞著它晃，重力不會拉它們。`IsPosed` 告訴你鏈有沒有姿勢。`TryGetPose` 和 `SetPose` 讀寫每個關節的姿勢，是相對於輸入姿勢的旋轉。`ClearPose` 讓骨頭晃回去。`SimState` 會記住姿勢。

### 風、先跑幾秒、暫停和搭車

- **風：** `SetWind` 給鏈一個 `ChainWind`，裡面有世界座標的 `Direction`，以及和 [YASP Wind](wind.md) 一樣的 `Strength`、`Turbulence` 和 `GustSpeed`。設了之後一直有效，直到再設一次。每根骨頭受多少風，看它 `JointSettings` 裡的 `Wind`。這個值預設是 0，要自己設，設成 1 才會受到完整的風。
- **先跑幾秒：** `Settle(chain, seconds)` 讓鏈在下一幀一開始，先在原地跑這麼久。`Settle(seconds)` 對所有的鏈都這樣做。
- **暫停：** `SetChainPaused` 讓鏈從下一幀開始停住，直到再設一次。骨頭停在原地。
- **從某個姿勢接下去：** `SetResumePose` 給一個關節它現在顯示的 local 姿勢，`ResumeChain` 讓鏈在下一幀從那裡開始，沒有任何速度。關節要傳它在 `ChainDescription` 的 `Nodes` 裡的索引。NaN：不知道，那一部分就從輸入姿勢開始。`ResumeChain` 要在 `scene.Block.SetChainActive` 之後呼叫。
- **搭車：** `SetMovementBase` 給鏈一個車子或電梯的姿勢，用世界座標。每一幀之前都要設。基準是描述裡的節點時傳它的節點，不是就傳 -1。`ClearMovementBase` 拿掉它。要換成另一個基準時，先呼叫 `ClearMovementBase`，在沒有基準的情況下跑一幀，再設新的。不然兩個基準之間的距離會讓骨頭擺動。

### 只算一個 constraint

`ConstraintFollower` 算出一個 constraint 的來源在某一幀把目標帶到哪裡，不需要 `SimScene`。模擬用的是同一份程式。可以在你自己的 job 裡用，有沒有 Burst 都行，也可以在任何執行緒上用。

每一幀建立一個新的，加入來源，再呼叫 `TrySolve`。這個範例把一個物品從左手換到右手：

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

- **來源：** `Add` 給 Scale 以外的種類用，Scale 用 `AddScale`。只有 Parent 的每個來源有自己的偏移，其他種類用設定裡的 `Offset`。權重 0 的來源沒有影響。
- **設定：** 從 `ConstraintSettings.Default` 開始改。沒有 `TargetIsAnimated` 時，constraint 和 `Rest` 混合，而不是和動畫混合。
- **Aim 和 Look At** 的 `UpMode` 是 `TowardNode` 或 `NodeRotation` 時，要呼叫 `SetUpNode`。
- **結果：** 目標的 local 姿勢。`Parent.Child(result)` 是它在世界裡的位置。constraint 不控制的部分維持動畫的樣子。
- **沒有東西可以跟：** 權重全部是 0，或 Aim 沒有方向時，`TrySolve` 傳回 false。結果還是可以直接用，它是動畫的姿勢；沒有 `TargetIsAnimated` 時是靜止姿勢。
- **同一個物件有好幾個 constraint：** 把上一個的結果當成下一個的動畫姿勢傳進去。
- **不包含：** Smoothing Seconds、Hold In World 和 Rebake On Release，因為它們要看前面的幀。

### 全域 collider

`GlobalColliders` 裝著任意數量的模擬共用的 collider，不用寫進它們的描述，例如別的角色的手。加入或移除一個，什麼都不用重建。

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

- **每一幀：** 先對移動過的呼叫 `SetPose`，再呼叫一次 `Update`，然後跑所有的模擬。任何一個模擬在跑的時候，都不能改。
- **姿勢**用世界座標。呼叫 `SetPose` 之前，它一直留在原地。`moves` 除非傳入 `false`，不然是開的：它會在下一幀之中移過去。傳入 `false` 時，下一幀一開始它就在那裡。新加的在第一次拿到姿勢之前，什麼都碰不到。呼叫 `Hide` 之後，在重新拿到姿勢之前，什麼都碰不到。
- **順序：** `Add` 要一個數字，數字小的先推。這個數字應該代表 collider 是什麼，例如從名稱算出來，而不是什麼時候加的。不然結果會隨著哪個角色先出現而不同。
- **位置和 ID：** `Add` 傳回新的那個的位置。`RemoveAt` 之後，最後一個會移到被移除的位置。`IdAt` 給一個永遠不變、也不會再給別人用的 ID。
- **鏈**要等設好 `scene.Block.Globals`、並用 `SetChainGlobals` 打開之後，才會碰到它們。之前不會。`SetChainGlobals` 的最後一個參數，列出這條鏈不要碰的 ID，例如它自己骨頭上的，和已經在它清單裡的。
- **Dispose：** 誰建立，誰負責 Dispose。`SimState` 不包含它們，因為它們不屬於任何一個模擬。

## 定住骨頭：SetPin

`SetPin` 讓一根骨頭維持沒有物理時的姿勢：打開 **Bones Are Animated** 時是動畫的姿勢，否則是靜止姿勢。這時重力、風、collider 和手都動不了它。它底下的骨頭照樣會晃。鏈的設定都不會變。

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

- **數值：** 1 是完全定住，0 是不定住。0.5 時，重力讓它彎的角度大約是沒定住時的一半。超出 0 到 1 的值會移到這個範圍內。
- **不要突然動：** 設成 1 時，骨頭馬上回到它的姿勢；設成 0 時，重力馬上又把它往下拉。覺得太突然時，分成好幾幀慢慢改這個值。
- **從 root 開始：** 被定住的骨頭還是接在上面那根骨頭底下，會跟著它動。要讓鏈的一段完全不動，請把從 root 到那一段最後的每一根骨頭都定住。
- **維持多久：** 定住之後會一直維持到你改它為止，鏈停用再啟用、呼叫 `ResetMotion` 之後也一樣。它不會存進場景。`GetPin` 傳回現在的值，`ClearPins` 放開所有的骨頭。
- **在 Edit Mode** 裡，[預覽](preview.md)時也有效。
- **不用場景時**，`SimScene` 有同樣的方法。它們用鏈和節點的編號，而不是骨頭；超出 0 到 1 的值會丟出 `ArgumentOutOfRangeException`。`SimState` 也會存下定住的骨頭。
