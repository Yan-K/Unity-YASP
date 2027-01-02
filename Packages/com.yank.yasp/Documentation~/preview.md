# Preview and Scene view

## Preview

The **Preview** button at the top of chains, colliders and constraints moves the whole character without Play Mode. Drag the character around in the Scene view, and change settings while it moves. Nothing in the scene changes, except for the settings that you change: those stay. **Stop Preview** ends it.

![In Unity’s Scene view, the green sphere pushes Fig’s tail aside. The Inspector shows YASP Chain with Preview running.][editor-preview]

In Edit Mode, move the collider to see where it touches the chain. YASP draws the green wireframe and blue joints in the Scene view. Fig’s demo adds the translucent surface to make the sphere easier to see.

[editor-preview]: ../../../Images/editor-preview.webp

You can also [repeat a motion in YASP Manager](#in-yasp-manager), [resize the sphere](#fit-a-collider-to-the-character), [adjust one joint](#adjust-one-joint) or [pull the tail and let go](grabbing.md#in-the-scene-view).

The preview stops and puts the bones back when you

- select something that isn't part of the character, unless **Grab YASP Chain** is chosen or the preview was started in YASP Manager,
- close YASP Manager, or choose another root object there, if the preview was started there,
- delete the character,
- enter Play Mode,
- close the scene, or open or close a prefab,
- change scripts, so that Unity loads them again,
- close Unity.

It also stops after an error. The Console says what went wrong.

Saving doesn't stop it. The file gets the poses from before the preview.

Other tools can [pause it](scripting.md#pause-the-preview) while they move the character themselves. The Inspector and YASP Manager then say `Preview paused by` with the name of the tool. Click **Preview** to start it all the same.

While it runs:

- You can't edit bones that are being simulated, the root of the chain included. They go back at once. Move the object above them, or the whole character.
- Only one preview can run at a time. It can't start while the Animation window or Timeline shows one, and the Animation window can't preview or record until you stop this one.
- **Duplicate** (Ctrl+D) gives the copy the poses from before the preview. Copying and pasting it doesn't, and other tools that read the scene can also get the poses of the preview. Stop it before that.
- YASP Animator Output writes nothing to the Animator.
- Wind, Settle Seconds, Pause When Invisible and Movement Base work as in Play Mode. Settle Seconds counts when the preview starts.
- **Grab YASP Chain** pulls bones with the mouse. See below.

### In YASP Manager

Select the character and open **Tools > YASP > YASP Manager**. The preview controls appear below every tab when **Root Object** is set.

To compare two settings, keep the motion the same. Select Tail in **Chains**, set **Test Motion** to **Swing** and click **Preview**. Under **Motion**, with **Mode** set to **Simple**, lower **Sway** from 0.8 to 0.17. Watch the white tip of Fig’s tail each time the body changes direction.

![As Fig moves from side to side, lowering Sway reduces the swing of the tail. Stopping the preview restores the pose and leaves Sway at 0.17.][editor-tuning]

[editor-tuning]: ../../../Images/editor-tuning.webp

Click **Preview** again. Fig returns to the starting pose and **Sway** stays at 0.17. To compare from the same pose while the preview runs, click **Restart** after each change. Lower **Speed** to watch a quick turn in slow motion.

- **Preview** starts it and stops it. Changes in the tabs go straight into the components, so the preview shows them at once, and they stay.
- **Grab** chooses **Grab YASP Chain**, or the tool from before when it is chosen already. With **Auto Preview**, the tool starts the preview of the root object of the window rather than of the selected character, and stops it with the next tool. A preview that already runs is used as it is.
- **Restart** starts the preview again from the rest pose, without stopping it.
- **Speed**: how fast the preview runs, from 0 to 2. At 1 it runs as fast as time passes, at 0 it stands still.
- **Test Motion** moves the root object during the preview, so that its chains swing. Nothing of it stays in the scene.
  - **Swing**: from side to side.
  - **Turn**: around its up axis, 60° each way.
  - **Bounce**: up and down.
  - **Animator Controller**: plays the controller that you assign next to it, such as a walk or a dance, without root motion. Only the poses of the bones that its clips animate reach the character. Blend shapes, objects that switch on and off and everything else that it animates stay as they are. State Machine Behaviours and Animation Events don't run.
- Set **Show in Scene View** to **None** to see the silhouette without the blue outlines, as in the recording. See [Scene view](#scene-view).

![Swing moves Fig sideways, Turn rotates the body and Bounce moves it up and down.][preview-demo]

The clip recreates **Swing**, **Turn** and **Bounce** in Unity Player. The timing is adjusted so the three motions loop together.

[preview-demo]: ../../../Images/preview.webp

A preview that was started here goes on while you select something else. It stops when the window closes, or when you clear the root object or choose one below another object at the top of the hierarchy. Speed and Test Motion change the preview of the root object of the window while the window is open, also one that was started elsewhere.

Swing, Turn and Bounce move the root object, and Animator Controller the bones that it animates. During the preview you can't move these, like the simulated bones.

## Scene view

Selected components draw their bones, limits, colliders and sources. A selected chain also draws the global colliders that it collides with, and a selected YASP Grabber draws its Radius as a ball. **Show in Scene View**, in the foot of YASP Manager, while it has a root object, or in **Edit > Preferences > YASP**, changes that:

- **Selected** shows the current selection. This is the default.
- **All** shows everything, keeping both the chain and the collider visible as you switch between them.
- **None** hides the outlines so you can judge the silhouette. **Edit YASP** still draws the selected shape while you work on it.

If the outlines are missing, turn on Gizmos in the Scene view and choose **Selected** or **All**. Tool Settings changes with the active tool.

### Edit YASP

To change settings with the mouse, choose **Edit YASP** in the tools of the Scene view, or press Shift+E there. Its icon is a purple chain with a pencil. It works on the character of the selected object: its chains, colliders and constraints get dots. Click one for its handles:

| Click | What you can drag |
|---|---|
| A joint of a chain | Radius, limits and Tip Offset of that bone. Click another joint for another bone. |
| A collider | Position, rotation, radius and height |
| A constraint | Its offsets. On a Parent constraint, click a source for another one. |

Selected components show their handles too. A click that reaches no dot or handle changes nothing, so that the selection stays. Select another character in the Hierarchy. While nothing with YASP components is selected, a click selects as usual in Unity, so you can click a character in the Scene view.

In the Tool Settings overlay:

- **Chains**, **Colliders** and **Constraints**: which of them get dots and handles. All of them are on at first.
- **Sync Selection**: clicking a dot also selects its object. On at first. YASP Manager has the same option.
- **Drag changes**: what the radius and the limits of a chain change.
  - **Value**: the value of the setting. With a curve, the whole chain changes. This is the default.
  - **This bone**: the setting at this bone, through its curve. The first drag switches the curve on, with a key at every bone, so that the bones above and below it keep their value. Bones on other branches that are just as many bones away from the root share this key, and change too. To change them on their own, give each branch a chain of its own.

#### Fit a collider to the character

Start **Preview** on a chain that has the sphere in its **Colliders** list. Choose **Edit YASP** (Shift+E). In Tool Settings, turn off **Chains** to hide the joints’ handles and leave **Colliders** on.

Click the green dot at the center of the sphere. With **Sync Selection** on, the Inspector switches to the sphere. Drag the green square at its edge. Watch the sphere’s **Radius** change and Fig’s tail lift as the sphere grows.

![In Edit YASP, turning off Chains clears the joint handles. Dragging the sphere’s edge out and back lifts and lowers the tail during preview.][editor-collider]

[editor-collider]: ../../../Images/editor-collider.webp

#### Adjust one joint

To fit the thicker part of the tail, select Tail, choose **Edit YASP** (Shift+E) and turn **Chains** on in Tool Settings. Click a joint in the middle of the tail and drag the blue square beside it.

- With **Drag changes** set to **Value**, the blue outline widens along the whole chain.
- Switch to **This bone** and drag the same handle again. Only that joint widens on Fig’s tail. The Inspector shows a peak in the **Radius** curve.

![The first drag widens every blue circle. After switching to This bone, the second drag widens one circle and creates a peak in the radius curve.][editor-this-bone]

[editor-this-bone]: ../../../Images/editor-this-bone.webp

### Grab YASP Chain

Choose the purple chain with an arrow in the Scene view toolbar or press Shift+G. Drag a bone of a chain with **Can Be Grabbed** during preview or in Play Mode. Right-click while dragging to leave a pose. The pose isn’t saved. You can also [try a chain in the preview without changing its settings](grabbing.md#in-the-scene-view).

With **Auto Preview** in the Tool Settings overlay, which is on at first, choosing the tool starts the preview of the selected character. Choosing another tool stops that preview again. A preview that already runs is used as it is, and goes on afterwards. Until it has started a preview, selecting a character starts one. After Play Mode, it starts again if the tool is still chosen.

**All Chains**, next to it, also pulls chains without **Can Be Grabbed** in the preview, to feel how they move without changing them. Off at first. Letting go with a pose still needs **Can Be Posed**. It makes no difference in Play Mode, where it is grayed out, or in the game.

While the tool is chosen, selecting something else doesn't stop the preview, and a click that doesn't reach a bone changes nothing. Without a preview or Play Mode, a click selects as usual in Unity, so you can click a character in the Scene view.

Change the shortcuts in **Edit > Shortcuts**, under **YASP**.

## Setup hints

The top row of an Inspector points out problems, such as a source that was deleted. It says what is wrong in a few words, in amber, and how many more problems there are, such as "+2". The mouse on it shows all of them in full. A click lists them below the row, with buttons such as **Set Radius**, **Set Tip Offset** and **Activate**, and the objects that they are about, and a second click closes the list. YASP Animator Output has no Preview, so its hints are right of the name of **Parameters**, in its title row, and a click lists them below that row. In [YASP Manager](manager.md#problems), the rows of its list show ⚠ instead, and a line at the bottom of the tab shows the problems of the selected ones. Switch the hints off with **Show Setup Hints** in **Edit > Preferences > YASP**. YASP Manager then still shows ⚠ and how many rows have a problem.
