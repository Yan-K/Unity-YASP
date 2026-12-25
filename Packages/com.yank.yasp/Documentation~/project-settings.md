# Project settings

In **Edit > Project Settings > YASP**, for the whole project.

| Setting | Default | What it does |
|---|---|---|
| **Timing** | After Late Update | When the simulation runs in a frame. |
| **Clock** | Scaled | The time that the bones move in. Not used with Manual. |
| **Max Steps Per Frame** | 6 | Higher: bones keep their speed at lower frame rates, but slow frames take even longer. 1 or more. |

Timing:

- **After Late Update**: after the Animator and every `LateUpdate`.
- **Before Late Update**: after the Animator, before every `LateUpdate`. For projects where scripts read simulated bones in `LateUpdate`, and none move the body there.
- **Manual**: only when a script calls `YaspSimulation.Simulate`. See [Scripting](scripting.md#simulate-by-hand).

Clock:

- **Scaled**: slows down and stops with `Time.timeScale`.
- **Unscaled**: ignores `Time.timeScale`. Not for recording at a fixed frame rate.

A step is 1/60 s, so 6 steps are enough down to 10 frames per second. The length of a step can't be changed.

The first change creates `Assets/YASP Settings.asset` and adds it to the Preloaded Assets of the project, so that builds have it. You can move the file.

What only concerns you and not the project is in **Edit > Preferences > YASP**. See [Preview and Scene view](preview.md).
