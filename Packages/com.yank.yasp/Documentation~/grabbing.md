# Grabbing and posing

A hand can hold a bone of a chain and pull it: a **YASP Grabber**, the mouse, or a script. When it lets go, the bones swing back. When it lets go with a pose, they keep the shape that it left them in.

![Both tails are pulled up together. The left one swings back when released. The right one stays up until the pose is cleared.][grabbing-demo]

On the left, `Release` lets the tail swing back. On the right, `ReleaseAndPose` keeps the shape until `ClearPose`.

[grabbing-demo]: ../../../Images/grabbing.webp

Want to try it in Edit Mode? [Pull a chain in the Scene view](#in-the-scene-view) without changing its settings.

For Play Mode, turn on **Can Be Grabbed** for each chain that may be held and **Can Be Posed** where it may keep a shape. Both are off by default under [Options](chains.md#options). Any hand can then hold the chain, including one on another character.

## How the bones follow

- The held joint goes to the hand. The bones between the root and the joint follow as far as they reach, and everything below the joint hangs from it.
- **Grab Follow** says how fast. 1: the joint is at the hand in every frame. 0: only Return and Sway or Inertia bring it there.
- When the hand is too far away, the bones stretch as far as **Stretch Limit** allows and stop as close to the hand as they can. They don't let go by themselves.
- They don't go through colliders to get there. Limits still count, and count more than colliders.
- Bones that a script has [pinned](scripting.md#pin-bones) don't follow a hand.
- Several hands can hold one chain at different joints. When a hand takes a joint that another one holds, the other one lets go.

## Posing

A hand lets go with a pose when you click the right mouse button while dragging, or when a script or event calls `ReleaseAndPose`. With **Can Be Posed** on, the bones from the root to the joint keep the shape that they have then, and swing around it from then on:

- Gravity doesn't pull them, but wind still blows them.
- Limits stay where they were, so posing again and again can't turn a bone past them.
- A script calls `ClearPose` to take the pose away. The bones swing back to their rest pose, not at once.
- Switching the chain off and on keeps the pose. With **Reset On Disable**, switching it off takes the pose away.

Without Can Be Posed, letting go with a pose is the same as letting go.

## YASP Grabber

Put it on a hand. While **Grabbing** is on, it holds the bone that is closest to it.

| Setting | Default | Range | What it does |
|---|---|---|---|
| **Radius** | 0.1 | 0 or more | How far from this object the surface of a bone can be, in meters. |
| **Grabbing** | Off | | Holds the closest bone while this is on. Switching it off lets go. |

- It grabs at the moment that Grabbing is switched on, and only then. A bone that comes close later isn't taken.
- It holds one bone, of any chain with Can Be Grabbed, also of other characters. It leaves out chains that move the hand itself.
- The joint keeps its place next to the hand, so turning the hand turns it too.
- Radius and Grabbing can be animated, for example by the Animator of the character. For events in the Inspector, such as those of a button, it has the methods `Grab`, `Release` and `ReleaseAndPose`.
- Switching the component off lets go.

## YASP Mouse Grabber

Put it on a camera. In Play Mode, drag a bone with the left mouse button. It moves on a plane that faces the camera. Click the right button while dragging to let go with a pose.

| Setting | Default | What it does |
|---|---|---|
| **Ignore UI** | On | Clicks on UI don't pull bones. |

- The mouse has to be within about 8 pixels of a bone.
- It reads the mouse of the Input System package if the project uses that, and the one of the Input Manager otherwise.
- UI is what the EventSystem of the Unity UI package sends clicks to: Canvases, and UI Toolkit panels while the scene has an EventSystem. Without that package or an EventSystem, every click counts.
- A bone that is held follows the mouse over UI too.

## In the Scene view

In Edit Mode, you can check how a tail springs back even with **Can Be Grabbed** off.

1. Select the character and choose **Grab YASP Chain** in the Scene view toolbar (Shift+G). The preview starts automatically by default. If **Auto Preview** is off, click **Preview** in the chain’s Inspector.
2. Turn on **All Chains** in Tool Settings. Drag near the white tip of Fig’s tail and let go. Watch the tail swing back.
3. Choose another tool to stop the preview that **Auto Preview** started. If you started the preview yourself, it keeps running.

![All Chains lets you pull Fig’s tail up and down. The tail swings back on release. Can Be Grabbed stays off in the Inspector.][editor-grab]

[editor-grab]: ../../../Images/editor-grab.webp

**All Chains** only affects the preview. In Play Mode the chain needs **Can Be Grabbed**. See [Preview and Scene view](preview.md#grab-yasp-chain).

In the preview, chains don't send events, and `IsGrabbed` stays false.

## When a hand lets go

A hand lets go by itself when

- another hand takes the same joint,
- the chain or the bone is switched off or deleted,
- **Can Be Grabbed** is switched off,
- the YASP Grabber or YASP Mouse Grabber is switched off.

It holds on when the chain is built again after a change, and when the root or the character gets another parent. A pose stays then too.

A teleport doesn't move the hand. A YASP Grabber on the character comes along with it. A hand of a script stays where it is, so move it with `MoveTo`, or let go.

## Scripts and multiplayer

Scripts can grab, move, let go, and read and apply poses. See [Scripting](scripting.md#grab-and-pose). In multiplayer games, a script has to [share what is held and posed](scripting.md#share-grabs-and-poses).
