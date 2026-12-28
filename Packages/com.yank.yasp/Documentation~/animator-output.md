# Animator output

**YASP Animator Output** writes what a chain is doing to parameters of an Animator, for example to show another expression while a tail swings, or while a hand holds the hair.

![Fig looks surprised when the tail is grabbed. The angle keeps changing as the tail swings back.][animator-output-demo]

In this example, `Grabbed` switches the expression. `Angle` keeps changing after release as the tip swings back.

[animator-output-demo]: ../../../Images/animator-output.webp

| Setting | Default | What it does |
|---|---|---|
| **Chain** | None | The chain to read. |
| **Animator** | None | The Animator to write to. It can be on any object. |
| **Angle Parameter** | Empty | Gets how far the end of the chain has turned from its rest pose. 0: not at all. 0.5: by 90 degrees. 1: it points the opposite way. |
| **Stretch Parameter** | Empty | Gets how much the chain is stretched. 0: not at all. 1: as far as Stretch Limit allows. |
| **Squash Parameter** | Empty | Gets how much the chain is squashed. 0: not at all. 1: as far as Squash Limit allows. |
| **Grabbed Parameter** | Empty | Gets whether a hand holds the chain. A Bool. See [Grabbing and posing](grabbing.md). |
| **Posed Parameter** | Empty | Gets whether bones of the chain swing around a pose. A Bool. |

When you add the component, it looks for a chain on the same object and for an Animator on the same object or above. The button next to a name lists the parameters of the Animator that fit: Float for Angle, Stretch and Squash, Bool for Grabbed and Posed. If you leave a name empty, that value isn't written.

## Good to know

- Angle, Stretch and Squash are from 0 to 1.
- If a chain has several ends, each value is the largest one of them.
- The Animator has already run when the chain moves, so it uses the values in the next frame.
- If the chain is switched off, the parameters keep their last values. With **Reset On Disable** on the chain, they go back to 0 and false.
- After a chain is switched on again, the values go on from the shape that it has then.
- The Animator needs a controller of its own. If only Playables drive it, read the values in a script. See [Scripting](scripting.md#read-the-values-of-a-chain).
- A Float that an animation curve controls isn't written. It only follows the animation, so use another one.
