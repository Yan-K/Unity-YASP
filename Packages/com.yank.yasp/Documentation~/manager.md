# YASP Manager

[繁體中文](zh-TW/manager.md) | [日本語](ja/manager.md)

**Tools > YASP > YASP Manager** opens a window for the YASP components of one object and everything below it, for example a character. Select the character, or any part of it, before you open it, or drag an object into **Root Object** or onto the window, anywhere but on the Inspector below the list and the fields of Body: what is dropped becomes the root object. **×** beside it, which is there while there is one, clears it. Without a root object, the tabs list what is in all open scenes, or in the prefab that is open.

**Chains**, **Colliders** and **Constraints** list those of the root object. **Wind** lists every wind of the open scenes, as a wind blows on every character. **Body** places colliders on the body of a character, see [Colliders](colliders.md#body-tab). The preview at the bottom of the window, which is there while there is a root object, is in [Preview and Scene view](preview.md).

Grabbers, Mouse Grabbers and Animator Outputs aren't listed.

![The Scene view shows Fig swaying beside YASP Manager with the Tail chain selected.][editor-manager]

In the Unity Editor, set **Test Motion** to **Swing** and **Show in Scene View** to **All**. Watch the tip of the tail as Fig changes direction.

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

Below the list, or on its right, is the Inspector of the selected ones. A change there changes all of them, as in the Inspector when several objects are selected. Each kind of constraint has its own Inspector, with the kind and how many are selected, such as "Aim Constraint (2)". Lists of different lengths, such as the **Colliders** of chains that have different ones, can't be changed together there. The buttons above the Inspector do that:

- **Chains**:
  - **Presets** applies a preset to every selected chain. Each keeps its own **Radius**. **Save as New Preset…** saves the settings of one selected chain.
  - **Add Collider** adds a collider to the **Colliders** of every selected chain that doesn't have it yet. It offers the colliders of the root object of the window and of the characters of the chains. Ticked: every selected chain has it.
  - **Remove Collider** takes a collider out of the **Colliders** of every selected chain. **Missing** takes out the entries whose collider was deleted, **None** the empty ones.
- **Colliders**: **Add to Chains** adds the selected colliders to a chain, or with **All Chains** to every chain that it offers: those of the root object of the window and of the characters of the colliders. Ticked: the chain has all of them.
- **Wind**: **Add Wind**, at the bottom of the window, adds an object with a YASP Wind at the top of the scene, where the Scene view looks, and selects its row. In a prefab that is open, it goes below the root of the prefab.

Every change of several at once is one step for Undo.

## Problems

A row with a problem shows ⚠. The mouse on it shows what is wrong. At the bottom of the tab, a line says how many rows have a problem, such as "2 problems". **Show** there lists only those rows, and **Show All** beside the search lists all of them again.

Select a row with a problem, and the line says what is wrong with it in a few words, and how many more problems there are, such as "+2". Where YASP can fix it, there is a button for that, such as **Set Radius** or **Set Tip Offset**, which changes the selected ones. Click the text or ⌃ to show all of the problems in full above the line, with their buttons and the objects that they are about. **×** closes the line until a row is clicked again.

The problems are the [setup hints](preview.md#setup-hints) of the Inspectors, and one more: a collider that isn't **Global** and that no chain has in its **Colliders**, as nothing collides with it. Any chain in the scene counts, also one of another character. The Inspector window says that too.
