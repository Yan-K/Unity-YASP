# YASP

[繁體中文](zh-TW/index.md) | [日本語](ja/index.md)

Bone physics and constraints for Unity 2022.3 and newer.

How to install it and set up a first tail is in the README of the repo.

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

Fig, the flying squirrel courier, was made for this guide. We recorded the close-ups in Unity Player with YASP running and added lines and labels using the positions and values from each frame. [Preview](preview.md) and [YASP Manager](manager.md) also show the Unity Editor in Edit Mode, with the Scene view and its gizmos beside the controls.

[chains-demo]: ../../../Images/chains.webp

## Samples

Import them in the Package Manager: select YASP, then **Samples**.

- **Tail**: a tail that hangs on a moving body with a Parent constraint, swings, hits a ball and changes a parameter of an Animator.
- **Interaction**: two characters walk past each other. Their bodies are global colliders, which push the tail of the other one aside. A wind blows, and in Play Mode the mouse pulls the tails. Right click while dragging to leave a tail in its shape.
- **Timeline**: a marker for Timelines. Needs the Timeline package. When a Timeline passes it, the chains go back into the pose that they swing around, without motion, as for a cut. With **Settle Seconds** on the marker, they also settle. Add **YASP Marker Receiver** to the object that the track is bound to, such as the Animator of a character, and the marker **YASP Reset Motion** to that track. For markers at the top of the Timeline, put the receiver on the Playable Director. It resets every chain on the object and below it, also those that are switched off.
