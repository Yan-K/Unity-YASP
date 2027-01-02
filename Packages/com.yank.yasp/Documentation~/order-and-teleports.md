# Order and teleports

## In a frame

YASP runs once a frame, after the Animator and after every `LateUpdate`. So inverse kinematics and other scripts that move the body in `LateUpdate` are done by then. To change something right before YASP runs, use the `BeforeSimulate` event. See [Scripting](scripting.md#move-bones-before-the-simulation).

This also means that a script reading a simulated bone in `LateUpdate` gets its pose from before the simulation. There are two ways around it:

- Read the bone in the `AfterSimulate` event. See [Scripting](scripting.md#read-bones-after-the-simulation).
- Set **Timing** in the [project settings](project-settings.md) to **Before Late Update**. Then no script may move the body in `LateUpdate`.

## Constraints and chains

Everything is sorted by what depends on what. An object that follows another one moves after it, so nothing is a frame late. The order in the Inspector only matters when two constraints or two chains control the same part of an object, and then the lower one wins. If the lower one is a constraint with **Smoothing Seconds**, the object stops between the two. If it has **Object Is Animated**, it blends with the result of the other one instead.

**When a constraint and a chain control the same bone, the constraint runs first and the physics starts from its result.** A tail that is attached to the hips with a Parent constraint follows the hips and still swings.

To fix a bone completely to its constraint, leave it out of the chain. If it is the first bone, set **Root** to the next one. If it is further down, add it to **Ignored**. That also leaves out everything below it, so give the bones below a chain of their own if they should move.

If objects follow each other in a circle, constraints that are off don't count, and neither do constraints and sources with a weight of 0. So objects can take turns, like something that goes from one hand to the other, and nothing is late, also in the frame where they change over. For weights that change slowly, see [Known limits](known-limits.md).

While the whole circle is on, one of them can't be right. It sees the other one where that was in the last frame, or in its animated pose if that one has **Object Is Animated**. Which one it is depends on their order. The Inspector shows a hint for every circle, also when not all of it is on, and when it goes through other characters. Two constraints that only follow each other, both with all of their weight and with offsets, add up every frame and move away.

## Linked characters

All of this also works from one character to another, and for props at the top of the scene. When a constraint follows something that YASP moves in another character, or a chain has it in its **Colliders**, YASP simulates the two together. A hand that holds the hand of someone else, and hair that touches it, are both right in the same frame.

- They are linked for as long as they need each other. The swing goes on when that begins and ends.
- When something is added to one of them or removed, all of them are built again.
- The lowest **Teleport Speed** counts for all of them. See [Teleports](#teleports).
- If they are several kilometers apart, the bones of the ones that are far away can jitter.

Something that only an Animator or a script moves doesn't link anything, as it is in its place before the simulation. Neither do [global colliders](colliders.md#global-colliders). A [Movement Base](#movement-base) that YASP moves counts where it was before the simulation, also within one character.

## Moving the first bone

A chain turns its first bone, but never moves it. So the object with the chain can be put anywhere at any time, by a script, by physics or in the Scene view, like a rope at the top of the scene. Where it is put is where it rests from then on, and the other bones swing as if something above it had moved.

**Below an Animator or Animation, the first bone keeps its rest pose instead**, as nobody can tell what an animation has moved from what a script has moved. There it only rests in a new place when:

- it gets another parent, like a hat that is put on a head, also if it keeps its place in the world.
- the chain is new, and the character was already there in the last frame.
- it was moved while the chain was switched off.

To move it at any other time, do one of these:

- Add the chain to a child, and move the object above it.
- Switch **Bones Are Animated** on. Then all bones swing around the pose that the scene has.
- Switch the chain off, move the bone, and switch it on again.

**Set the rotation of the first bone, and don't add to it.** The bone is shown with its swing, and `Transform.Rotate` or a Rigidbody adds to that. When something does so in every frame, YASP notices it and leaves the swing out. That takes a moment, longer if the speed changes all the time, and until then the bone turns too far or not far enough. `transform.rotation = ...` is always exact. So is anything on an object above the chain.

An Animator that is added while the scene plays counts from the next time on that something about the chains of the character changes. **Steady Mode** only looks at what is above the first bone, and not at what moves the bone itself.

## Teleports

A character that is suddenly somewhere else would drag its hair behind it. With **Detect Teleports**, the bones come along instead and keep their shape and their swing.

- Anything faster than **Teleport Speed** counts, 30 m/s from the start.
- What counts is how fast the root of the chain, or any object above it, moves relative to its own parent. Turning never counts.
- If only a part of the character moves too fast, only the chains on that part come along.
- For one character, the lowest Teleport Speed of all its chains with Detect Teleports counts. [Linked characters](#linked-characters) count as one.

**It can't tell a teleport from real speed.** A long fall reaches 30 m/s after about three seconds. Dashes and race cars can be faster too. While that lasts, the bones don't react to this movement. Raise **Teleport Speed** above the top speed of your character, or switch **Detect Teleports** off.

When a script moves the character, call `Teleport()` on its chains. That works for any distance, and also with Detect Teleports off. See [Scripting](scripting.md#teleport).

## Switching off and on

The rest pose is the pose the bones have when the chain is switched on for the first time.

A chain that is switched off while it is bent stays bent. When it or another chain with these bones is switched on after that, **the bones swing back from there to the same rest pose**. With **Reset On Disable**, they go back to it at once when the chain is switched off. To put them back at once without that, call `ResetMotion` after switching the chain on. See [Scripting](scripting.md#start-again-resetmotion).

The same happens when the object of the component is switched off and on. A bone that something else has moved meanwhile rests where it was put. Without **Reset On Disable**, bones that only a YASP constraint has moved keep their rest pose instead, and so do bones below an Animator or Animation that were already moved in every frame before the chain was switched off. There is an exception when the object of an Animator is switched off and on: see [Known limits](known-limits.md).

Root, Ignored, Exclude Other Chains, Tip Offset, Branch Mode and Colliders can change while the scene plays. That counts at once, and the rest pose stays the same. Bones that are still in the chain keep swinging, new ones start from where they are, and bones that are left out go back to their rest pose.

A constraint that is switched off leaves the object where it is.

## Settling

Bones start from their rest pose, or from where they stopped, and need a moment to come to rest, for example to hang down with Gravity or wind. With **Settle Seconds**, a chain does that before its first frame is shown: it moves this long where it is, while everything around it stands still.

- It counts when the chain is switched on: when Play Mode starts, when the chain is added, and when it or its object is switched on again. A chain that is built again after a change doesn't settle again.
- Scripts call `Settle` for the same at any time, for example after `Teleport`, `ResetMotion` or a jump in a Timeline. Calls before the same frame don't add up: the longest counts. See [Scripting](scripting.md#settle).
- Many characters that appear in the same frame with long Settle Seconds make that frame slower.

The Timeline sample has a marker that resets the motion of chains, and can settle them, when a Timeline passes it. See [Samples](index.md#samples).

## Movement Base

The hair of a character in a car swings whenever the car speeds up or turns. Assign the car to **Movement Base**, and the way that it moves and turns doesn't swing the bones. The way that the character moves in it still does.

![The tail and scarf sway as the lift starts and stops on the left. On the right they ride with the lift.][movement-base-demo]

On the left, **Movement Base** is empty. On the right, both the tail and scarf use the lift as their base.

[movement-base-demo]: ../../../Images/movement-base.webp

- Teleports count relative to it too, so a fast car isn't a teleport.
- Gravity and wind stay as they are in the world.
- `YaspSimulation.SetMovementBase` sets it on all chains of a character at once, for getting on and off. See [Scripting](scripting.md#ride-on-something).
- In the frame where it is set or taken away, the bones move as they would without it. So getting on and off doesn't make them jump.
- It doesn't have to be above the character in the hierarchy. Then the whole character counts as riding on it.
- If it is deleted, the chain moves as without it.
- Constraints don't use it.

## Pause When Invisible

With **Pause When Invisible**, a chain stops while nobody sees its character, which saves time.

- The character is everything below the object at the top of the hierarchy. When none of its renderers has been seen for half a second, the bones stop where they are.
- When one is seen again, the bones go on from the shape they had, without speed, so nothing flies off. They come along to where the character is now.
- Every camera counts: also the one of the Scene view, and those that only draw shadows.
- A character without renderers never stops. Renderers that are added later count within half a second.
- Constraints keep running.

### Skip hidden characters

While all chains of a character have stopped, nothing runs for it if its animation stops too when nobody sees it. The **Culling Mode** of its Animator decides that:

- **Cull Update Transforms** or **Cull Completely**: the character is skipped. To save the most time, choose Cull Update Transforms. The animation still goes on in time with it.
- **Always Animate**: the character isn't skipped, or the first frame in which it is seen again would show the animation without the swing of the bones.
- Without an Animator, or while it is switched off: like Always Animate.

Every Animator that is switched on counts, on any object of the character. One with Always Animate is enough to keep the character running. The old Animation component counts in the same way, with its **Culling Type**. One that is added later counts within half a second.

What you can see with these Culling Modes:

- In the first frame in which the character is seen again, Unity puts the bones that its clips move into the pose of the animation, after YASP. So they show no swing in that frame. That is so for every chain, also for those that never stop. Always Animate avoids it. Bones that no clip moves aren't affected.
- When a script moves bones of a character that is skipped, they stay where it puts them, also in the first frame in which the character is seen again. Scripts, colliders and other characters that use these bones get that pose too.
- When a skipped character comes back, colliders count as standing still for one frame. So a fast one can miss a bone in that frame.

A character still runs while any of these is true:

- One of its chains goes on, can be grabbed or has a Movement Base.
- One of its constraints is switched on.
- A global collider is on a bone that a chain moves, or below one.

Characters that need each other, for example because of a collider or a constraint, are only skipped when all of them can be. So each of them needs an Animator with one of these Culling Modes.

## Low frame rates

The bones move in steps of 1/60 s, so they swing the same at every frame rate, down to 10 frames per second. See [Known limits](known-limits.md).
