# Scripting

Everything is in the namespace `YanK.Yasp`. If your scripts have an assembly definition, add a reference to `YanK.Yasp`.

All settings of the Inspector are properties of the components. Changes count from the next simulation on, and the motion carries on.

Values outside of the range of a setting are moved into it.

## Change settings

A number is the same for the whole chain. `CurveValue` adds a curve from the root (0) to the end (1), which multiplies the number.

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

## Copy settings: Capture and Apply

`Capture` returns a copy of everything below the line in the Inspector, and Radius. `Apply` copies it into a chain.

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

A preset has the same settings without Radius. `ApplyTo` leaves the Radius of the chain as it is, like **Presets** in the Inspector. `CopyFrom` saves settings into a preset.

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

## Make objects with chains

An object with chains can be made first and put in its place later in the same frame.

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

If the hat has a chain on its top object and the character has an Animator and is new in this frame too, give the place to `Instantiate`. See [Moving the first bone](order-and-teleports.md#moving-the-first-bone), also before you call `Transform.Rotate` on an object with a chain.

## Teleport

Call `Teleport` after moving a character somewhere else. The bones come along with their shape and their swing. This also works with Detect Teleports off.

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

## Start again: ResetMotion

`ResetMotion` puts the bones back into the pose that they swing around, without motion.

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

## Settle

`Settle` lets a chain move where it is for some seconds, before the next frame is shown, while everything around it stands still. After a cut, the hair then already hangs as it would, and nothing swings. Calls before the same frame don't add up: the longest counts. A chain that is switched off settles when it is switched on.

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

`YaspSimulation.Settle(seconds)` settles every chain in the scene that has been switched on before, and `YaspSimulation.Settle(character, seconds)` every chain whose root is on the character or below it, also if it has never been switched on. These two only work in Play Mode. `YaspChain.Settle` also works in the [preview](preview.md).

Each second takes as much work as a second of motion. Negative seconds, NaN and infinity throw an `ArgumentOutOfRangeException`.

## Ride on something

`YaspSimulation.SetMovementBase` sets [Movement Base](order-and-teleports.md#movement-base) on every chain of a character at once: those on the object or below it, and those whose root is there. Null takes it away. It also works outside of Play Mode.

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

The car doesn't have to be above the character in the hierarchy. Getting in and out doesn't make the bones jump.

## Move bones before the simulation

`YaspSimulation.BeforeSimulate` is called every time right before YASP reads the scene, in the same frame and with every **Timing**. What you change in it counts in this frame. Turn on **Bones Are Animated** for a chain whose bones you move.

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

If a chain is new in this frame and the character was already there in the last one, the pose that you give its first bone also becomes the rest pose of that bone.

## Read bones after the simulation

`YaspSimulation.AfterSimulate` is called every time after the bones have been written, in the same frame. In `LateUpdate` they still have their pose from before the simulation.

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

It isn't called while there are no YASP components in the scene. An exception in one script goes to the Console, and all other scripts are still called.

## Read the values of a chain

`Outputs` has the same values as [YASP Animator Output](animator-output.md): `Angle`, `Stretch` and `Squash`, each from 0 to 1, and `IsGrabbed` and `IsPosed`. They are what the last simulation did.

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

To send them to an Animator, add the component:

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

## Add a chain

A chain takes its rest pose when it is switched on for the first time. So add it to an object that is switched off, and switch that on when everything is set.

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

## Grab and pose

Only chains with **Can Be Grabbed** can be held, and only in Play Mode. See [Grabbing and posing](grabbing.md).

This example pulls bones with a pointer, such as the controller of a game:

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

- **Grabbing:** `YaspSimulation.TryGrab` holds the joint of any chain that is closest to a point, or to a ray, where the first bone along it counts. The distance is how far the surface of the bone can be. `YaspChain.Grab` holds the place of one bone, or with `atTip` the end of a last bone. The joint stays where it is until `MoveTo`, or with `Grab` goes to the place that you pass.
- **A `ChainGrab`** is one hand. `MoveTo` sets where the joint goes from the next simulation on. `Release` lets go, and `ReleaseAndPose` lets go with a pose. `IsHeld` turns false for good once it has let go, also when it let go by itself. `Chain`, `Bone`, `AtTip` and `Position` say what it holds and where. `GetGrabs` lists the hands that hold a chain.
- **Now, or in the last simulation:** `IsGrabbed` and `IsPosed` of a chain say what is true now, right after a call. `Outputs.IsGrabbed` and `Outputs.IsPosed` say what the last simulation did, like YASP Animator Output.
- **Events** of the chain come after the simulation: `Grabbed` and `Released` with the `ChainGrab`, `Posed` and `PoseCleared` with the chain. `Released` also comes when a hand lets go by itself. `PoseCleared` also comes when all bones that were posed were deleted or are in **Ignored** now, but not while the chain is switched off.
- **Poses:** `CapturePose` returns the pose as plain numbers, to keep it or to send it. `ApplyPose` replaces it, and the bones go there by themselves. An empty pose is the same as `ClearPose`. They need **Can Be Posed**. Each `BonePose` names its bone by its place in the list of `GetBones`, root first, which is the same wherever a chain has the same bones.
- Grabbing returns null or false while the chain can't be grabbed, while it is switched off and outside of Play Mode. `YaspChain.Grab` works as soon as the chain is switched on. `YaspSimulation.TryGrab` only finds chains that ran in the last simulation: it returns false before the first one, and leaves out a chain that has just been switched on again.

This example keeps the last shape that a hand left the hair in, and gives it back later:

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

## Share grabs and poses

YASP sends nothing over the network. But what is held and posed can be read on the computer that owns a character, and applied on the others, so that they show the same. How the message gets there is up to the multiplayer framework.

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

- The chain needs the same **Can Be Grabbed** and **Can Be Posed** on every computer.
- Bones are sent as their place in `GetBones`, which is the same on every computer where the chain has the same bones. Hands are sent relative to the character, so it can be anywhere.
- The owner reads after its simulation. The others apply what they got last before their next one.

## Change the sources of a constraint

`Sources` is a list. A source is a copy, so write it back after changing it. Scripts set the offsets themselves, as here: **Activate** and **Zero Offsets** are only in the Inspector.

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

## Simulate by hand

With **Timing** set to **Manual** in the [project settings](project-settings.md), nothing moves until a script calls `YaspSimulation.Simulate` with the seconds since the last call. With any other Timing it throws an `InvalidOperationException`.

```csharp
using UnityEngine;
using YanK.Yasp;

public class SimulateByHand : MonoBehaviour
{
    private void LateUpdate() => YaspSimulation.Simulate(Time.deltaTime);
}
```

## Change the project settings

Assign the file that the [project settings](project-settings.md) have created. In the editor, changes stay in the file after Play Mode.

```csharp
using UnityEngine;
using YanK.Yasp;

public class SlowMotion : MonoBehaviour
{
    [SerializeField] private YaspSettings settings;

    public void KeepHairAtFullSpeed(bool on) => settings.Clock = on ? SimulationClock.Unscaled : SimulationClock.Scaled;
}
```

## Pause the preview

If an editor tool moves the same objects as the [preview](preview.md), each overwrites the poses of the other. `YaspPreview` pauses the preview meanwhile. It is in the namespace `YanK.Yasp.Editor`. An assembly definition needs a reference to `YanK.Yasp.Editor`.

This window pauses it as long as it is open:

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

- **Pausing:** `Pause` gives the scene its own poses back and leaves `AnimationMode` before it returns. The user sees the name that you pass. With an object of a character as the second argument, only that character is paused.
- **Going on:** The preview goes on after every pause is disposed. Disposing one twice does nothing. When Unity loads the scripts again, all pauses end, so ask again in `OnEnable`.
- **Preview button:** The user can start a preview all the same. `Changed` is called then, and `IsRunning` is true.
- **State:** `IsOn` tells whether there is a preview, also a paused one, `IsRunning` whether it moves objects now, and `Root` which object at the top of the scene it is for. `Stop` ends it.

## Draw lines and handles on a copy

If an editor tool shows a copy of a character, `YaspSceneView` draws the lines and handles of the character on that copy. It is in the namespace `YanK.Yasp.Editor`. An assembly definition needs a reference to `YanK.Yasp.Editor`.

`DrawOn` in this window does that until the window is closed. The copy has the same objects in the same order:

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

- **What is on the copy:** The lines and handles of chains, colliders, grabbers and winds, and the shapes of the Body tab. They use the position, rotation and scale of the copy. The lines and handles of constraints stay on the original.
- **Settings:** They come from the components of the original. Dragging a handle on the copy changes them there.
- **Answers:** `ShowAs` calls your method for each bone many times in every repaint, so look the copy up instead of searching for it. Give every object of the character a copy, or lines go from the copy to the original. With null, the object is drawn where it is. If the answers change, call `SceneView.RepaintAll`.
- **Several tools:** The last one that called `ShowAs` is asked first, and after null the one before it. An exception counts as null, and only the first one of each tool goes to the Console.
- **Ending:** Disposing the result ends it. When Unity loads the scripts again, it ends too, so call `ShowAs` again in `OnEnable`.
- **Preview:** The [preview](preview.md) moves the original. To see that, return null while `YaspPreview.IsRunning` is true.

## Data from a newer version

If a newer version of YASP saved a component, it does nothing, and setting a property throws an `InvalidOperationException`. `IsFromNewerVersion` tells you that. Update YASP to use it.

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

## Simulate a character by yourself

`YaspDescription` reads the components of a character, and makes a `SimScene` that moves like it. An editor tool can run the physics with that, without Play Mode and without changing the scene. [Simulate without a scene](#simulate-without-a-scene) has more about `SimScene`. An assembly definition needs references to `YanK.Yasp`, `YanK.Yasp.Core` and `Unity.Mathematics`.

This example shows any frame of an animation on a copy of the character. It saves a state every 30 frames and starts from the last one before the frame, so the frame looks the same as when everything is played from the start.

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

This example poses bones along a path, and finds out how far they swing from there. It writes nothing to the scene.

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

- **Input:** Every frame needs the pose of the animation, and never the result of the last frame. Put all bones back into their rest pose before you sample a clip, also those that the clip doesn't have. Otherwise the frames after `Restore` are wrong.
- **Poses from elsewhere:** Use `description.SetInput` and not `scene.SetInputLocal`. With that one, the first bone of a chain stays where it is when there is no Animator above it. A node with `WorldInput` in `Simulation.Nodes` takes `scene.SetInputWorld`, for example with `WorldPose.FromMatrix(obj.localToWorldMatrix, obj.rotation)`.
- **Numbers of the nodes:** `Nodes[i]` is node `i` of the `SimScene`, so a thread that only has numbers can use `SetInput`, `SetInputWorld` and `GetOutputLocal` with `i`. It is null for the end of a last bone with a Tip Offset, which needs no input. `IndexOf` finds the node of an object, and `MovedNodes` has those that a chain or a constraint can move.
- **Rest pose:** `Read` and `UpdateSettings` take the pose in the scene. If the [preview](preview.md) is running, [pause it](#pause-the-preview) first. If something else has moved the character, pass the local poses from before as `rest`.
- **What is switched off** is in the description, but it doesn't move. So read the original, and not a copy with its components switched off.
- **Global colliders and wind:** Pass global colliders that aren't below the character as `globalColliders`. There is no wind until you call `SetWinds`, in every frame after the inputs and before `Advance`.
- **Other settings than the components:** `adjust` is called each time after the components were read, so what it changes in `Simulation` stays after `UpdateSettings`. It can only change settings. With `SmoothingSeconds` at 0 in the `Settings` of every constraint and without Hold In World, constraints need no states: any frame is right by itself.
- **Changed components:** `UpdateSettings` takes new settings over. Throw away the states from before, as they have the old motion. It returns false with other components, bones, sources or colliders, with another Tip Offset, Ignored, Branch Mode or Global, and with another order in the Hierarchy. Nothing has changed then. Call `Read` and `CreateScene` again.
- **Bones Are Animated** works as in Play Mode: while it is off, only the scale of the animated bones counts.
- **Long frames:** `Advance` runs at most 0.1 seconds. Call it several times for more.
- **Teleports** aren't detected. In the frame where the character is somewhere else, call `scene.Block.BringChain(i)` for every chain and then `scene.Block.IgnoreMovement()`, before `Advance`. Otherwise the bones swing far.
- **Not included:** the steps per second of the project settings, Pause When Invisible, Movement Base and grabs. Set `scene.Block.StepRule`, and call `SetChainPaused`, `SetMovementBase` and `Grab`.
- **Threads:** `Read`, `UpdateSettings`, `ReadInputs`, `WriteOutputs`, `IndexOf` and `YaspWinds.Read` only work on the main thread. Everything else works on any thread without `useJobs`. Don't call `UpdateSettings` while another thread uses the description: read another one for that thread.

## Simulate without a scene

`SimScene` runs the same simulation from plain numbers, without any components, for example to bake an animation in the editor. It is in the namespace `YanK.Yasp.Core`. An assembly definition needs references to `YanK.Yasp.Core` and `Unity.Mathematics`.

`Save` copies everything that the next frames depend on into a `SimState`. `Restore` goes back to it. The frames after that are exactly the same as if nothing had happened in between.

This example saves a state every 60 frames. After a change, it starts at the last one that is still right.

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

- **Size:** Save after `Advance` and before the next input. Otherwise a state also has to keep the new input. `SizeInBytes` tells how large it is. Saving into the same `SimState` again creates no garbage.
- **Input after `Restore`:** Every frame needs the pose of the animation as its input, and not the result of the last frame. That one is different after `Restore`.
- **Settings** aren't part of a state. These are everything that isn't a pose, such as the motion of chains, weights, colliders and what is switched on, and also the rest poses. Set them first and restore then. They count from the next frame on.
- **Another `SimScene`** can go on from the state if it was made from the same description. With other nodes, chains or constraints, `Restore` throws an `ArgumentException` and changes nothing.
- **Burst** rounds differently. For the same digits, both simulations have to run with it or both without it.
- **Threads:** With `useJobs: true`, use a `SimScene` only on the main thread. With `useJobs: false`, it can be made, used and disposed on any thread, but only by one at a time. It runs without Burst then, which is much slower. Different ones can run at the same time, also from one `SimState`, as long as nothing is saved into that.

### Grab a joint

`Grab` holds a joint of a chain at a place in the world, from the next frame on. The bones between the root and the joint go there as far as they can reach, and everything below the joint hangs from it. `MoveGrab` moves the hand. In a frame with several steps, the joint follows the way from the last place. `Release` lets go, and the bones swing on with the speed that they have. A chain can be held at several joints at once.

This example drags the bone under the mouse:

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

- **Finding a bone:** `TryFindBone` finds the bone that is closest to a point, `TryFindBoneOnRay` the first one along a ray. Reach is how far away the surface of the bone can be. `Node` is the joint at the end of the bone, `Place` the closest place on the bone, and `Depth` how far that is along the ray.
- **Joints that can't move:** `CanBeMoved` tells whether a bone above the joint can turn. A joint that can't be moved, like the first one of a chain, stays where it is.
- **What is held:** `IsGrabbed` tells whether any joint of the chain is held, and `TryGetGrab` where the hand of a joint is. `ReleaseAll` lets go of all joints of the chain. A `SimState` keeps what is held.
- **How fast:** `GrabFollow` in the `ChainMotion` of the chain, from 0 to 1, and 0.5 from the start. 1: the bones are at the hand in every step, as far as they can reach. 0: only Return and Sway or Inertia bring them there.
- **Out of reach:** the bones stretch as far as Stretch Limit allows, stop as close to the hand as they can, and don't let go by themselves. They don't go through colliders to get there.
- **Limits** count more than colliders. With strong Hinge or Polar limits, the bones can stop in a pose that isn't the closest possible one.
- **Poses:** `ReleaseAndPose` lets go, and the bones from the root to the joint keep the shape that they were shown in last. They swing around it from then on, and gravity doesn't pull them. `IsPosed` tells whether a chain has a pose. `TryGetPose` and `SetPose` read and write it for each joint, as a rotation relative to the input pose. `ClearPose` lets the bones swing back. A `SimState` keeps poses.

### Wind, settling, pausing and riding

- **Wind:** `SetWind` gives a chain a `ChainWind`, with `Direction` in the world, `Strength`, `Turbulence` and `GustSpeed` as on [YASP Wind](wind.md). It stays until it is set again. Each bone feels as much of it as `Wind` in its `JointSettings` says, which is 0 unless you set it. Set it to 1 for the whole wind.
- **Settling:** `Settle(chain, seconds)` runs a chain this long where it is, at the start of the next frame. `Settle(seconds)` does that for every chain.
- **Pausing:** `SetChainPaused` stops a chain from the next frame on, until it is set again. The bones stay where they are.
- **Going on from a pose:** `SetResumePose` gives a joint the local pose that it is shown in, and `ResumeChain` starts the chain from there in the next frame, without any speed. Pass the index that the joint has in the `Nodes` of its `ChainDescription`. NaN: not known, so that part starts from the input pose. Call `ResumeChain` after `scene.Block.SetChainActive`.
- **Riding:** `SetMovementBase` gives a chain the pose of a car or an elevator, in world space. Set it before every frame. Pass the node of the base if it is one of the nodes of the description, or -1. `ClearMovementBase` takes it away. To change to another base, call `ClearMovementBase` and run one frame without any before you set the new one. Otherwise the way between the two swings the bones.

### Calculate a single constraint

`ConstraintFollower` calculates where the sources of one constraint lead its target in one frame, without a `SimScene`. The simulation uses the same code. It works in your own jobs, also with Burst, and on any thread.

Make a new one for every frame, add the sources and call `TrySolve`. In this example, an item goes from the left hand to the right one:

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

- **Sources:** `Add` is for every kind but Scale, which has `AddScale`. Only Parent has an offset for each source. The others use the `Offset` of the settings. A source with the weight 0 makes no difference.
- **Settings:** Start with `ConstraintSettings.Default`. Without `TargetIsAnimated`, the constraint blends with `Rest` instead of the animation.
- **Aim and Look At** need `SetUpNode` when `UpMode` is `TowardNode` or `NodeRotation`.
- **Result:** the local pose of the target. `Parent.Child(result)` is where it is in the world. What the constraint doesn't control stays as it is in the animation.
- **Nothing to follow:** `TrySolve` returns false when all weights are 0 or an aim has no direction. You can use the result all the same. It is the animated pose, or the rest pose without `TargetIsAnimated`.
- **Several constraints on one object:** pass the result of one as the animated pose of the next.
- **Not included:** Smoothing Seconds, Hold In World and Rebake On Release, as they depend on the frames before.

### Global colliders

`GlobalColliders` holds colliders that any number of simulations share, without having them in their descriptions, such as the hands of other characters. Adding or removing one builds nothing again.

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

- **Every frame:** `SetPose` for the ones that have moved, then `Update` once, then all simulations. Nothing can change while any of them runs.
- **Poses** are in world space. One stays where it is until `SetPose` is called again. With `moves`, which is on unless you pass `false`, it goes there during the next frame. Otherwise it is there when the frame starts. A new one touches nothing until its first pose. After `Hide` it touches nothing until it gets a pose again.
- **Order:** `Add` takes a number, and those with a lower number push first. It should tell what the collider is, for example from its name, and not when it was added. Otherwise the result depends on which character came first.
- **Places and IDs:** `Add` returns the place of the new one. After `RemoveAt`, the last one takes the place of the removed one. `IdAt` gives an ID that never changes and is never used again.
- **Chains** collide with them after `scene.Block.Globals` is set and `SetChainGlobals` switched them on. They don't before. The last argument of `SetChainGlobals` lists the IDs of those that the chain leaves out, such as those on its own bones and those that are in its list anyway.
- **Disposing:** whoever creates them also disposes them. A `SimState` doesn't have them, as they don't belong to one simulation.

## Pin bones

`SetPin` holds a bone in the pose that it has without the physics: the animated pose if **Bones Are Animated** is on, and the rest pose otherwise. Gravity, wind, colliders and hands can't move it then. The bones below it still swing. The settings of the chain stay as they are.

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

- **Amount:** 1 holds the bone completely, and 0 doesn't hold it. At 0.5, gravity bends it about half as far as without a pin. Values outside of 0 to 1 are moved into that range.
- **No sudden moves:** at 1 the bone is in its pose at once, and at 0 gravity pulls it down again at once. If that is too sudden, change the amount over several frames.
- **From the root on:** a pinned bone still hangs from the bone above it, and moves along with it. To keep a part of the chain still, pin every bone from the root to the end of that part.
- **How long:** a pin stays until you change it, also when the chain is switched off and on again or `ResetMotion` is called. It isn't saved with the scene. `GetPin` returns the amount, and `ClearPins` lets go of all bones.
- **In Edit Mode**, pins work in the [preview](preview.md) too.
- **Without a scene**, `SimScene` has the same methods. They take the numbers of the chain and the node instead of a bone, and an amount outside of 0 to 1 throws an `ArgumentOutOfRangeException`. A `SimState` also saves the pins.
