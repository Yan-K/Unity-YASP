# Constraints

A constraint makes an object follow others, its sources. There are six:

| Component | What follows |
|---|---|
| **YASP Position Constraint** | The position |
| **YASP Rotation Constraint** | The rotation |
| **YASP Scale Constraint** | The scale |
| **YASP Parent Constraint** | Position and rotation, as if the object was a child of its sources |
| **YASP Aim Constraint** | The rotation, so that one axis of the object points at the sources |
| **YASP Look At Constraint** | The same with the Z axis, and fewer settings |

![Fig turns to face a moving star while the body stays still.][constraints-demo]

The star is the only source of the **YASP Aim Constraint** on Fig's head. Fig faces along the head's local −Z axis, so **Aim Axis** is set to `(0, 0, -1)`.

[constraints-demo]: ../../../Images/constraints.webp

Constraints run once a frame, before the physics of the same bone. See [Order and teleports](order-and-teleports.md#constraints-and-chains).

## Set one up

1. Add the component to the object that should follow.
2. Drag the objects to follow to the empty field of **Sources**.
3. Move the object to where it should be, compared to its sources.
4. Click **Activate** at the top. This sets the rest pose and the offsets, so that the object stays where it is now.

To put the object exactly where its sources are, click **Zero Offsets** instead of the last two steps.

Without either of them, the object jumps to its sources when the constraint starts. The Inspector shows a hint then.

## All constraints

| Setting | Default | Range | What it does |
|---|---|---|---|
| **Activate** | | | A button. Sets the rest pose and the offsets from where the object is now, and switches Active on. |
| **Zero Offsets** | | | A button. Sets the offsets to 0, or 1 for the scale, so that the object goes exactly to its sources. Sets the rest pose from where the object is now, and switches Active on. |
| **Active** | On | | Off: the object is left alone and stays where it is. Switching the component off does the same. |
| **Weight** | 1 | 0 to 1 | Higher: the object follows the sources more, and is less in its rest pose. |
| **Sources** | Empty | | What to follow, each with a weight of 0 or more. Higher: this source counts more compared to the others. |
| **Constrained Object** | None | | The object that moves. None: this object. What it should follow belongs in Sources. |
| **Object Is Animated** | Off | | Blend with the animated pose instead of the rest pose. Switch it on when an Animator or a script moves the object. Off: the constraint overwrites what they do. |
| **In Local Space** | Off | | Use the local poses of the sources and the object instead of their poses in the world. |
| **Hold In World** | Off | | Ignore the sources and stay where the object is in the world. Weight and Smoothing Seconds make no difference then. |
| **Rebake On Release** | Off | | When Hold In World is switched off, change the offsets so that the object stays there. |
| **Smoothing Seconds** | 0 | 0 or more | Higher: the object follows more slowly. After this time it has gone about two thirds of the way. 0: at once. |

Constrained Object and everything below it is in **Options**. While Options is closed and the constraint moves another object than its own, that object is next to the name of Options.

- **Activate is blue until it is clicked.** After that it is gray and called **Activate Again**. It turns blue again when the sources or the Constrained Object are other ones, as the offsets don't fit them.
- **Weight 0 isn't off.** The object goes to its rest pose then, also when an Animator moves it. With **Object Is Animated** it stays in its animated pose, so you can fade a constraint in and out with its Weight. Use **Active** to let go of it.
- The slider of Weight goes from 0 to 1. The number next to it, scripts and animations can also be outside of that. Above 1 the object goes past its sources, below 0 it goes the other way. With a negative Weight, Aim and Look At turn the back of the object to the sources.
- With a single source, its weight makes no difference unless it is 0. To follow only halfway, use the **Weight** of the constraint.
- If all sources are missing or have the weight 0, the object goes to its rest pose, or stays in its animated pose with Object Is Animated. With an empty list nothing happens.
- A source still counts while its object is switched off.
- The order of the sources only matters for a rotation, and only when two of them are turned 120° or more apart. Drag a source by the handle on its left to change the order.
- With several constraints selected, the list only shows the sources that all of them have. A constraint with more sources keeps the others as they are.
- Rebake On Release keeps the object in place only with Weight 1.
- With Smoothing Seconds, the object goes on from where it was in the last frame. An animation of the same object makes no difference. With Object Is Animated, only the way to the sources is smoothed. The animation and changes of Weight count at once.
- Animations can change the first 16 sources.
- If a parent is scaled to 0 on one axis, the other axes still follow the sources.

With **Object Is Animated**:

- Anything that moves the object counts as an animation. When that stops, the object keeps its last animated pose. If nothing has moved it yet, that is the pose it had in the first frame.
- When several constraints control the same object, the first one blends with the animation and each of the others with the result of the one above it. Switch it on for all of them.
- On a bone of a chain, the physics starts from the result, also when **Bones Are Animated** is off.

## Pose

Which of these a constraint has depends on what it controls.

| Setting | Default | What it does |
|---|---|---|
| **Position Axes**, **Rotation Axes**, **Scale Axes** | X, Y and Z | The axes to control. The others keep the value that the object has, also from an animation. |
| **Rest Position**, **Rest Rotation** | 0, 0, 0 | The local pose without any influence of the sources. Not used with Object Is Animated. |
| **Rest Scale** | 1, 1, 1 | The same for the scale. |
| **Position Offset** | 0, 0, 0 | Added to the position, along the axes of the parent. |
| **Rotation Offset** | 0, 0, 0 | Added to the rotation, along the axes of the object itself. |
| **Scale Offset** | 1, 1, 1 | Multiplies the scale. |

On a Parent constraint, every source has its own **Position Offset** and **Rotation Offset**. They say where the object is in the local space of the source. The scale of the source doesn't count.

The weights of the sources of a Scale constraint should add up to the number of sources if you use Scale Offset, for example with 1 for each. The offset is stronger below that, and weaker above it. Sources without an object or with the weight 0 don't count.

To change the offsets with the mouse, choose **Edit YASP** in the tools of the Scene view. See [Preview and Scene view](preview.md#edit-yasp).

## Aim

Aim constraint:

| Setting | Default | What it does |
|---|---|---|
| **Aim Axis** | 0, 0, 1 | The local axis that points at the sources. |
| **Up Mode** | World Y | What up is. |
| **Up Object** | None | The object for Toward Object and Object Rotation. |
| **Up Vector** | 0, 1, 0 | Up for Vector, in the world. For Object Rotation, in the local space of Up Object. |
| **Up Axis** | 0, 1, 0 | The local axis that points up. |

Up Mode:

- **World Y**: the Y axis of the world.
- **Toward Object**: the direction from the object to Up Object.
- **Object Rotation**: Up Vector, turned with Up Object.
- **Vector**: Up Vector.
- **None**: the object turns as little as possible.

With **In Local Space**, World Y and Vector are along the axes of the parent. Toward Object and Object Rotation still use Up Object as it is in the world.

Look At constraint:

| Setting | Default | What it does |
|---|---|---|
| **Use Up Object** | Off | Point the Y axis toward Up Object. |
| **Up Object** | None | The object for Use Up Object. |
| **Roll** | 0 | Higher: the object turns further around its Z axis, in degrees. |

Both constraints:

- When a source passes straight above or below the object, up has no clear direction and the object can turn around suddenly. Choose another up.
- When a source is in the same place as the object, the object keeps looking where it looked before.
