# Known limits

## Not there

- Events when bones or colliders touch each other.
- Network sync. YASP sends nothing over the network, but scripts can share what is grabbed and posed. See [Scripting](scripting.md#share-grabs-and-poses).
- Running in `Update` or `FixedUpdate`. A script can call the simulation itself with **Timing** set to **Manual**. See [Scripting](scripting.md#simulate-by-hand).

## Known limits

Chains and colliders:

- Something fast and thin can pass through a bone between two steps. Make it thicker.
- A bone that several colliders push at once can stay a bit inside of one.
- Limits count more than colliders. A limit can hold a bone inside of a collider, also while a hand pulls it.
- When a bone with an **Angle Limit** can also stretch or squash, its length can keep changing a little while gravity or wind pulls it almost the opposite way of where the limit holds it. The bones below it move along.
- **Detect Teleports** can't tell a teleport from real speed. See [Teleports](order-and-teleports.md#teleports).
- Below 10 frames per second, the bones move more slowly, unless **Max Steps Per Frame** is higher. See [Project settings](project-settings.md).
- When [linked characters](order-and-teleports.md#linked-characters) are several kilometers apart, the bones of the ones that are far away can jitter.
- When the object of an Animator is switched off and on, Unity takes the pose that the bones were left in for its default values. With **Bones Are Animated** on, the bones then swing around that pose in states with Write Defaults that have no curves for them, and without Write Defaults until the first state with curves. Switch **Reset On Disable** on, or switch only the YASP Chain off and on.
- YASP doesn't notice when a bone gets another parent in the same character while the scene plays, and the same goes for the object in **Root** or **Constrained Object**, unless the component itself is on it. After moving a bone, set **Ignored** again in the same frame, and the chain reads all its bones again: `chain.Ignored = chain.Ignored;`. For a constraint, set `ConstrainedObject` to null and back.

Global colliders:

- Those that a chain or another character moves are a frame late. A hand at 5 m/s is about 8 cm behind at 60 frames per second. See [Global colliders](colliders.md#global-colliders).
- In the first frame of a chain, the global colliders on its bones don't touch anything yet.

Grabbing:

- A held chain with strong Hinge or Polar limits can stop in a pose that isn't the closest one to the hand.
- When the hand is in the gap between two colliders that overlap, the bones go to about the closest place outside of both.
- YASP Mouse Grabber can't tell UI Toolkit panels from the scene while there is no EventSystem, so clicks there pull bones.

Constraints:

- Animations can only change the first 16 sources.
- When a source passes straight above or below the object of an Aim or Look At constraint, the object can turn around suddenly. See [Aim](constraints.md#aim).
- When three or more constraints follow each other in a circle and the weights of all of them are above 0 for a while, like when one fades out while another one fades in, an object can jump in the first or the last frame of that. See [Constraints and chains](order-and-teleports.md#constraints-and-chains).

Characters that nobody sees:

- Pause When Invisible counts the camera of the Scene view and cameras that only draw shadows as seeing the character. See [Pause When Invisible](order-and-teleports.md#pause-when-invisible).
- When the Culling Mode of an Animator isn't Always Animate, the bones that its clips move show no swing in the first frame in which the character is seen again. See [Skip hidden characters](order-and-teleports.md#skip-hidden-characters).
