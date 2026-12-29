# YASP Manager

[繁體中文](zh-TW/manager.md) | [日本語](ja/manager.md)

Select any part of a character and open **Tools > YASP > YASP Manager**. You can [edit several chains together](#changing-several-at-once) and [find problems](#problems) without looking up each bone in the Hierarchy.

**Root Object** sets the scope of the list. Drag an object into the field to work on it and everything below it. You can also drop it anywhere in the window except on the list’s Inspector or the fields in Body. Click **×** to list components in all open scenes, or in the open prefab.

**Chains**, **Colliders** and **Constraints** list those of the root object. **Wind** lists every wind of the open scenes, as a wind blows on every character. **Body** places colliders on the body of a character, see [Colliders](colliders.md#body-tab). The preview at the bottom of the window, which is there while there is a root object, is in [Preview and Scene view](preview.md).

Grabbers, Mouse Grabbers and Animator Outputs aren't listed.

![The Scene view shows Fig swaying beside YASP Manager with the Tail chain selected.][editor-manager]

Set **Test Motion** to **Swing**, set **Show in Scene View** to **All** and click **Preview**. Watch the tip of Fig’s tail as the body changes direction. You can [adjust the swing while the preview runs](preview.md#in-yasp-manager).

[editor-manager]: ../../../Images/editor-manager.webp

## Lists

- The search above the list hides the rows that don't have every word of it in their name, their path, their kind or their shape. Beside it is how many there are, such as "3 of 12 chains" while some are hidden.
- A row shows the name of the object and, in gray, the objects above it, from the root object down. Constraints also show their kind in brackets, such as (Parent) or (Aim), and colliders their shape, such as (Sphere).
- The box at the start of a row switches the component on and off, like the box beside its name in the Inspector. The box of a selected row does that for all selected ones, also those that the search hides. What is selected stays.
- A row that does nothing now is faint. When its box is ticked, it says why: **Object Off**, its object or one above it is switched off; **Active Off**, **Active** of the constraint is off; **Newer Version**, a newer version of YASP saved it.
- Select rows with a click, Ctrl (Cmd on macOS), Shift, ↑, ↓ and Ctrl+A, as in other lists. Rows that the search hides stay selected.
- **Find** selects the object of the row and shows it in the Scene view.
- With **Sync Selection** at the bottom of the window, clicking rows selects their objects in the Hierarchy too, and selecting objects in the Hierarchy or with Edit YASP selects their rows. A selection without any of them leaves the rows as they are. It is on at first, and is the same option as in the Tool Settings of **Edit YASP**.
- While **Edit YASP** is the tool of the Scene view, a click on a row makes it work on the root object of the window. Without Sync Selection, the clicked row shows its handles there.

## Where the list is

In a window at least 720 px wide, the list is on the left and the Inspector of the selected rows on its right. In a narrower one, the list is on top and the Inspector below it. Without a selection, the list takes the whole tab. ⋮ at the top right of the window sets this for every list, in all projects:

- **List on Left When Wide**, the first setting: as above.
- **List on Top**: always on top, also in a wide window.
- **List on Left**: always on the left, also in a narrow window.

## Changing several at once

In **Chains**, click Tail, then Shift-click Scarf. The dash in **Collision > Radius** means the two values differ. Enter 0.08 once. The blue outlines on both chains change together. Click each row in turn to check the new value.

![In YASP Manager, Tail and Scarf are selected together. Both radii change to 0.08, and the blue outlines widen on Fig.][editor-batch]

[editor-batch]: ../../../Images/editor-batch.webp

Set **Show in Scene View** to **All** to keep both outlines visible when you switch rows. For a character with many hair strands, search for their common parent and select the rows you want. Hidden rows stay selected, so clear the search to check your selection before editing.

The Inspector below or beside the list edits every selected component. Each kind of constraint gets its own Inspector with a count, such as "Aim Constraint (2)". To change lists of different lengths, such as chains with different numbers of colliders, use the buttons above the Inspector.

- **Chains**:
  - **Presets** applies a preset to every selected chain. Each keeps its own **Radius**. **Save as New Preset…** saves the settings of one selected chain.
  - **Add Collider** adds a collider to the **Colliders** of every selected chain that doesn't have it yet. It offers the colliders of the root object of the window and of the characters of the chains. Ticked: every selected chain has it.
  - **Remove Collider** takes a collider out of the **Colliders** of every selected chain. **Missing** takes out the entries whose collider was deleted, **None** the empty ones.
- **Colliders**: **Add to Chains** adds the selected colliders to a chain, or with **All Chains** to every chain that it offers: those of the root object of the window and of the characters of the colliders. Ticked: the chain has all of them.
- **Wind**: **Add Wind**, at the bottom of the window, adds an object with a YASP Wind at the top of the scene, where the Scene view looks, and selects its row. In a prefab that is open, it goes below the root of the prefab.

Every change of several at once is one step for Undo.

## Problems

Fig’s tail passes through a sphere even though the sphere is in the chain’s **Colliders** list. The chain has a **Radius** of 0.

1. At the bottom of **Chains**, click **Show** beside the problem count to see only the rows marked ⚠. Select Tail.
2. Start **Preview** and click **Set Radius**. The tail moves clear of the sphere. Adjust the suggested radius to fit the tail.
3. The row disappears from the filtered list once the problem is fixed. Click **Show All** beside the search box to see it again.

![Show isolates Tail. Set Radius changes the chain’s radius from 0 to 0.041 and the sphere pushes Fig’s tail aside.][editor-fix-radius]

[editor-fix-radius]: ../../../Images/editor-fix-radius.webp

Hover over ⚠ on any row for details. If selecting Tail already shows **Radius is 0** at the bottom of the tab, you can go straight to **Set Radius**.

Select a row with a problem, and the line says what is wrong with it in a few words, and how many more problems there are, such as "+2". Where YASP can fix it, there is a button for that, such as **Set Radius** or **Set Tip Offset**, which changes the selected ones. Click the text or ⌃ to show all of the problems in full above the line, with their buttons and the objects that they are about. **×** closes the line until a row is clicked again.

The problems are the [setup hints](preview.md#setup-hints) of the Inspectors, and one more: a collider that isn't **Global** and that no chain has in its **Colliders**, as nothing collides with it. Any chain in the scene counts, also one of another character. The Inspector window says that too.
