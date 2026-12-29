# Colliders

**YASP Collider** is a shape that bones bump into. It works for the chains that have it in their **Colliders** list, and with **Global** for all chains. One collider can be in the lists of many chains, also of other characters.

![The sphere passes through the tail on the left and lifts it on the right.][colliders-demo]

Both sides use the same sphere. The **Radius** on the chain is 0 on the left and 0.12 m on the right. See how to [find a chain with zero radius](manager.md#problems) or [resize the sphere during preview](preview.md#fit-a-collider-to-the-character).

[colliders-demo]: ../../../Images/colliders.webp

To give the body of a character its colliders in one step, use the [Body tab](#body-tab) of YASP Manager.

| Setting | Default | Range | What it does |
|---|---|---|---|
| **Root** | None | | The collider moves with this object. None: this object. |
| **Shape** | Sphere | | Sphere, Capsule or Plane. |
| **Radius** | 0.1 | 0 or more | Higher: a thicker sphere or capsule, in local space. |
| **Height** | 0.3 | 0 or more | Higher: a longer capsule, including its round ends, in local space. |
| **Position** | 0, 0, 0 | | The middle of the shape, in local space. |
| **Rotation** | 0, 0, 0 | | Turns a capsule or plane, in local space. |
| **Global** | Off | | Every chain in the scene collides with it, also those of other characters, without having it in its list. See [Global colliders](#global-colliders). |
| **Keep Inside** | Off | | Keeps the ends of the bones inside instead of outside. Not for planes. |
| **Bones As Spheres** | Off | | Only the end of each bone collides, as a ball, instead of its whole length. |

Shapes:

- **Sphere**: a ball.
- **Capsule**: along the Y axis, with round ends.
- **Plane**: endless, facing along the Y axis. The ends of the bones stay on the side it faces.

## Global colliders

Switch **Global** on for hands and arms that should touch the hair and clothes of anyone, also of other characters. Every chain in the scene collides with the collider then, also chains that are added later. A chain leaves it out only when

- **Global Colliders** is off on the chain. It is on from the start.
- the collider is on the first bone of the chain, or anywhere below it. It would push the chain away from itself.

If the collider is also in the **Colliders** list of a chain, it counts once there.

A selected chain shows the global colliders that it collides with in the Scene view.

Where a chain sees a global collider:

- Moved by an Animator, a script, or a constraint of the same character or a [linked](order-and-teleports.md#linked-characters) one: where it is in this frame.
- Moved by a chain, or by a constraint of any other character: where it was at the end of the last frame. A hand that moves at 5 m/s is about 8 cm behind at 60 frames per second. Where that matters, also add the collider to the **Colliders** list of the chain. It counts where it is in this frame there, and links the two characters.

Good to know:

- Characters below the same object at the top of the hierarchy are simulated together. When one is added there, all of them are built again. For characters that come and go, such as the players of a multiplayer game, put each one at the top of the scene. Then adding or removing one builds nothing else again.
- With **Radius** 0, a chain goes through global spheres and capsules too. Its Inspector points that out.

## Body tab

The tab **Body** of the window **Tools > YASP > YASP Manager** gives a character colliders on the head, chest, hips, upper arms, forearms, hands, thighs and calves, in one step. **Tools > YASP > Body Setup** opens the window on this tab.

1. Select the character, or any part of it, and open the window. Or drag the character into **Root Object**, or onto the window, anywhere but on **Body Mesh** and **Bones**: what is dropped becomes the root object, with everything below it. **×** beside it, which is there while there is one, clears it.
2. Check the parts that should get a collider. The Scene view shows their shapes before they are placed.
3. Click **Place** at the bottom of the window.

Each collider goes onto the bone of its part. **Place** doesn't add them to the **Colliders** list of any chain. When there are chains, a line at the bottom of the tab says how many of them aren't used yet, as they aren't **Global** and no chain has them in its list: "7 colliders aren't used yet". **Add to Chains** there adds them to a chain, or with **All Chains** to every chain of the character.

- **Global** is on for arms and hands, so they touch the hair and clothes of every character. The head, chest, hips and legs only touch chains that have them in their **Colliders** list. You can change that for each part.
- Lengths come from the bones, and the thickness from the vertices of the mesh that follow each bone. The head gets a sphere, all other parts a capsule. Left and right get the same size.
- **Body Mesh** is the mesh that is measured. Parts that it doesn't have are measured on the others. None: the mesh with the most parts, but the head is measured on the one with the most blend shapes, usually the face. Without any mesh, the sizes come from the height of the character.
- The bones of a Humanoid come from its Avatar. **Guess Bones**, on from the start, finds the ones that the Avatar doesn't have by their names. For other characters, or to choose other bones, assign them under **Bones**. That list opens by itself when a part has no bone.

A part that already has a collider on its bone shows

- **Placed**: it has the size and place that **Place** gives it.
- **Adjusted**: its size or place was changed, or the tab didn't place it.

**Place** never adds a second collider to a part, and leaves adjusted ones as they are. **Reset** gives one the size and place of Place again, **Reset All** does that for all adjusted ones. **Select** selects the collider. Uncheck a part to remove its collider: the button then says **Remove** or **Place and Remove**. If chains have a removed collider in their list, the tab warns that it stays there as missing.

**Show Shapes**, at the bottom of the window with **Reset All** and **Place**, switches the shapes in the Scene view on and off. The character has to be in an open scene. Changes in Play Mode are lost when it ends.

## Good to know

- With **Radius** 0 on the chain, bones go through spheres and capsules. Only planes and **Keep Inside** stop them.
- A bone that crosses a capsule is pushed out where the two are closest to each other.
- A bone that is thicker than a collider with **Keep Inside** rests in the middle of it.
- If the object is scaled unevenly, its longest axis counts for the size.
- For fast colliders and several that push at once, see [Known limits](known-limits.md).
