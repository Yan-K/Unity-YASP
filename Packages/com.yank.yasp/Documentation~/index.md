# YASP

[繁體中文](zh-TW/index.md) | [日本語](ja/index.md)

Bone physics and constraints for Unity 2022.3 and newer.

The repo’s README covers installation and your first tail. To fine-tune it, jump to [six Edit Mode examples](#tuning-in-edit-mode).

| Page | What it is about |
|---|---|
| [Chains](chains.md) | Bones that swing: hair, skirts, tails |
| [Colliders](colliders.md) | What the bones bump into, also on other characters, and the Body tab of YASP Manager |
| [Constraints](constraints.md) | Objects that follow others |
| [Grabbing and posing](grabbing.md) | Hands and the mouse that pull bones, and shapes that stay |
| [Wind](wind.md) | Wind that blows on every chain |
| [Animator output](animator-output.md) | Parameters that follow a chain |
| [YASP Manager](manager.md) | Lists of the chains, colliders, constraints and winds of a character, changing several at once, problems |
| [Preview and Scene view](preview.md) | Motion without Play Mode, also with test motions in YASP Manager, handles, hints |
| [Project settings](project-settings.md) | When the simulation runs, and its clock |
| [Order and teleports](order-and-teleports.md) | What runs after what, sudden movement, switching off and on, settling, riding in a car, pausing |
| [Performance](performance.md) | Frame times for bone physics and Parent constraints as the number of characters grows |
| [Known limits](known-limits.md) | What is missing, and what can go wrong |
| [Scripting](scripting.md) | Methods and events with examples, also for multiplayer |

All components are in **Add Component > YASP**.

![Fig jumps and lands. The tail and scarf keep swinging for a moment.][chains-demo]

Fig, the flying squirrel courier, was made for this guide. We recorded the close-ups in Unity Player with YASP running and added lines and labels using the positions and values from each frame.

[chains-demo]: ../../../Images/chains.webp

## Tuning in Edit Mode

Select a character and open **Tools > YASP > YASP Manager**. You can keep the same motion running while you adjust the settings. In these Unity Editor recordings, the yellow ring shows when the mouse button is down.

| I want to… | Watch Fig in the Editor |
|---|---|
| Compare two settings on the same motion | [Lower Sway while Swing runs](preview.md#in-yasp-manager) |
| Change several chains at once | [Set the radius of the tail and scarf together](manager.md#changing-several-at-once) |
| Find out why a chain goes through a sphere | [Filter the list and fix a zero radius](manager.md#problems) |
| Fit a collider by eye | [Drag the sphere’s edge with Edit YASP](preview.md#fit-a-collider-to-the-character) (Shift+E) |
| Give one joint a larger radius | [Switch from Value to This bone](preview.md#adjust-one-joint) (Shift+E) |
| Check how a bone springs back | [Pull and release the tail with All Chains](grabbing.md#in-the-scene-view) (Shift+G) |

## Samples

Import them in the Package Manager: select YASP, then **Samples**.

- **Tail**: a tail that hangs on a moving body with a Parent constraint, swings, hits a ball and changes a parameter of an Animator.
- **Interaction**: two characters walk past each other. Their bodies are global colliders, which push the tail of the other one aside. A wind blows, and in Play Mode the mouse pulls the tails. Right click while dragging to leave a tail in its shape.
- **Timeline**: a marker for Timelines. Needs the Timeline package. When a Timeline passes it, the chains go back into the pose that they swing around, without motion, as for a cut. With **Settle Seconds** on the marker, they also settle. Add **YASP Marker Receiver** to the object that the track is bound to, such as the Animator of a character, and the marker **YASP Reset Motion** to that track. For markers at the top of the Timeline, put the receiver on the Playable Director. It resets every chain on the object and below it, also those that are switched off.
