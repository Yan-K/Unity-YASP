# Chains

**YASP Chain** moves a bone and everything below it. One component on the first bone is enough for a whole tail or strand of hair.

![Fig jumps and lands. The tail and scarf keep swinging for a moment.][chains-demo]

[chains-demo]: ../../../Images/chains.webp

The bones swing around their rest pose. That is the pose they have when the chain is switched on for the first time. See [Order and teleports](order-and-teleports.md#switching-off-and-on).

A line goes across the middle of the Inspector. Above it is what belongs to this chain only: the bones, **Collision** and **Options**. Below it is what a preset applies: **Motion**, **Limits**, **Stretch** and **Grab**. See [Presets](#presets).

## Bones

| Setting | Default | What it does |
|---|---|---|
| **Root** | None | The first bone of the chain. None: this object. |
| **Ignored** | Empty | Bones to leave out, with everything below them. They keep their pose and move along. Don't add the first bone: set Root to the next one instead. |
| **Exclude Other Chains** | On | Leaves out bones that belong to another chain further down. Off: both chains move them. |
| **Tip Offset** | 0, 0, 0 | Where the last bones end, in their local space. Zero: they have no length, so they don't turn. A chain of one bone needs it. |
| **Branch Mode** | Still | What a bone does when it has more than one child. |

Branch Mode:

- **Still**: the bone stays in its rest pose, and every child moves on its own.
- **First Child**: the bone moves with its first child.
- **Average**: the bone moves with the average of all children.

When no bone can move, such as in a chain of one bone, the top row of the Inspector points it out. Click it, and **Set Tip Offset** below it sets the Tip Offset to where the last bone probably ends: it goes on in the direction from its parent, for the same length. Drag the end with [Edit YASP](preview.md#edit-yasp) if the guess is wrong.

## Collision

| Setting | Default | Range | What it does |
|---|---|---|---|
| **Radius** | 0 | 0 or more | Higher: thicker bones, in meters before the scale of the bone. 0: bones go through spheres and capsules, unless **Keep Inside** is on. |
| **Colliders** | Empty | | What the bones collide with, besides global colliders. |
| **Global Colliders** | On | | Also collide with every collider in the scene that is **Global**, also those of other characters. Not with those on the bones of this chain. |

See [Colliders](colliders.md) and [Global colliders](colliders.md#global-colliders).

With Radius 0, the top row of the Inspector points out when the chain could touch a sphere or capsule. Click it, and **Set Radius** below it sets the Radius to a fifth of the average length of the bones. You can then [adjust a single joint in the Scene view](preview.md#adjust-one-joint) or [set the same radius on several chains](manager.md#changing-several-at-once).

## Options

| Setting | Default | What it does |
|---|---|---|
| **Can Be Grabbed** | Off | YASP Grabbers, the mouse and scripts can hold its bones, also those of other characters. Switching it off lets go of them. See [Grabbing and posing](grabbing.md). |
| **Can Be Posed** | Off | The bones keep the shape that a hand leaves them in, when it lets go with a pose. Switching it off keeps the pose that the chain has, but it gets no new one. |
| **Bones Are Animated** | Off | Swing around the animated pose instead of the rest pose. Switch it on when an Animator or a script moves the bones. Off: the chain overwrites what they do, but the first bone can be put somewhere else. See [Moving the first bone](order-and-teleports.md#moving-the-first-bone). |
| **Settings Are Animated** | Off | Read the settings again every frame. Needed when an animation changes them. Scripts don't need it. |
| **Reset On Disable** | Off | Put the bones back into their rest pose when the chain is switched off. Off: they stop where they are, and swing back when it is switched on again. |
| **Settle Seconds** | 0 | When the chain is switched on, it first moves this long where it is, before it is shown, from 0 to 10 seconds. So it doesn't fall into place in front of the camera. 0: off. See [Settling](order-and-teleports.md#settling). |
| **Pause When Invisible** | Off | The bones stop where they are while no renderer of the character has been seen for half a second. It saves the most time when the Culling Mode of the Animator is Cull Update Transforms. See [Pause When Invisible](order-and-teleports.md#pause-when-invisible). |
| **Detect Teleports** | On | The bones come along when something above them moves faster than Teleport Speed. See [Order and teleports](order-and-teleports.md#teleports). |
| **Teleport Speed (m/s)** | 30 | Higher: more movement counts as motion and swings the bones. Lower: more counts as a teleport. Can't be below 0. |
| **Movement Base** | None | A car, an elevator or anything else that the character rides on. The way it moves and turns doesn't swing the bones. See [Movement Base](order-and-teleports.md#movement-base). |

## Presets

**Presets**, on the right of the line, saves everything below the line in a file, and applies it to other chains. Nothing above the line is part of it. That includes **Radius**, as the bones of another character have another thickness, so applying a preset leaves the Radius of the chain as it is. Scripts do the same with `YaspPreset.ApplyTo`, see [Scripting](scripting.md#presets). A chain gets a copy, so changing the file later doesn't change the chain. The Inspector of a preset shows the same as below the line. You can also create one with **Assets > Create > YASP > Chain Preset**.

YASP comes with four, at the top of the menu. All use Simple and a cone as the limit:

| Preset | For | How it moves |
|---|---|---|
| **Hair** | Strands that hang down | Swings a few times. Turns down when the head tilts, and keeps its shape when it doesn't. |
| **Tail** | Long chains that stick out | Falls far behind and swings for a while |
| **Skirt** | Chains around the hips, one for each strip of the skirt | Hardly swings back. Turns down when the hips tilt, and keeps its shape when they don't. |
| **Ears** | Short chains that stand up | Returns quickly, with a few small swings |

They are a start: apply one, change the settings of the chain, and save them with **Save as New Preset…** as a preset of your own. Those of the project are in the menu below the ones of YASP. The files that come with YASP can't be changed if it was installed from npm or with Git.

## Motion

![The same jump with Sway at 0 on the left and 0.52 on the right. The tail on the right keeps swinging longer.][sway-demo]

Watch the tip of the tail after landing. Only the tail’s **Sway** differs between the two sides. You can [adjust Sway while a motion repeats](preview.md#in-yasp-manager) in YASP Manager.

[sway-demo]: ../../../Images/sway.webp

| Setting | Default | Range | What it does |
|---|---|---|---|
| **Mode** | Simple | | Simple uses Sway. Advanced uses Inertia and Stiffness. |
| **Return** | 0.5 | 0 to 1 | Higher: bones return to the rest pose faster. 0: they don't return, and Gravity does nothing. |
| **Sway** | 0 | 0 to 1 | Higher: bones swing back and forth longer. 0: they return without swinging. Simple only. |
| **Inertia** | 0 | 0 to 1 | Higher: bones keep more of their motion, so they swing longer. Advanced only. |
| **Stiffness** | 0 | 0 to 1 | Higher: bones hold on to the direction they have in the world, so they turn more slowly. 1: they don't turn at all. Advanced only. |
| **Steadiness** | 0 | 0 to 1 | Higher: bones ignore more of the motion from outside. 1: they ignore all of it. |
| **Steady Mode** | All | | What Steadiness takes away. |
| **Gravity** | 0 | -1 to 1 | Higher: bones hang down further. 1: straight down. Below 0: up. |
| **Gravity Falloff** | 0 | 0 to 1 | Higher: less gravity while the bones are the same way up as in the rest pose. 1: none then, so the shape only changes when the character leans. With uneven scale some of it stays, so the bones can still sag a little. |
| **Wind** | 1 | 0 to 1 | Higher: bones feel YASP Winds more. 0: not at all. Without any YASP Wind in the scene, it makes no difference. See [Wind](wind.md). |

Steady Mode:

- **All**: everything the parent of the root does, also turning.
- **Locomotion**: only how the object at the top of the hierarchy moves through the scene, not how it turns. Turning and animations still swing the bones. If your character is inside of another object and only the character moves, this takes nothing away.

Gravity is a part of the way from the rest pose to straight down, and not an acceleration. Return and Sway don't change where the bones come to rest.

## Limits

| Setting | Default | Range | What it does |
|---|---|---|---|
| **Mode** | None | | The shape of the limit. |
| **Angle Limit** | 180 | 0 to 180 | Higher: bones can turn further from the middle of the limit, in degrees. |
| **Side Angle Limit** | 180 | 0 to 180 | The same for sideways. Polar only. |
| **Pitch** | 0 | -180 to 180 | Turns the limit around the local X axis of the bone. |
| **Yaw** | 0 | -180 to 180 | Turns the limit around the local Y axis of the bone. |
| **Roll** | 0 | -180 to 180 | Turns the limit around the local Z axis of the bone. |

Mode:

- **None**: no limit.
- **Cone**: the same angle in every direction.
- **Hinge**: only in one plane, like a knee.
- **Polar**: one angle in the plane of the hinge, and another one sideways.

Without Pitch, Yaw and Roll, the middle of the limit is the rest pose. Limits count more than colliders: a limit can hold a bone inside of one.

## Stretch

| Setting | Default | Range | What it does |
|---|---|---|---|
| **Stretch Limit** | 0 | 0 or more | Higher: bones can get longer. 1: twice as long. |
| **Squash Limit** | 0 | 0 to 1 | Higher: bones can get shorter. 0.5: half as long. |
| **Stretch Response** | 0 | 0 to 1 | Higher: motion stretches and squashes bones more. 0: only colliders do. |

Colliders only make bones shorter, so Stretch Limit needs some Stretch Response.

## Grab

| Setting | Default | Range | What it does |
|---|---|---|---|
| **Grab Follow** | 0.5 | 0 to 1 | Higher: a held joint gets to the hand sooner. 1: it is always at the hand, as far as the bones reach. 0: only Return and Sway or Inertia bring it there. |

It can only be changed while **Can Be Grabbed** is on. See [Grabbing and posing](grabbing.md).

## Curves

The button next to a number adds a curve, which multiplies the number along the chain. The left end is the root, the right end is the last bone of the longest branch. Bones are counted one by one, however long they are. A bone that stays still because the chain branches there counts too. A curve can't take a number out of its range.
