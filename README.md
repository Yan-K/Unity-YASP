# YASP

**Yet Another Spring Physics** · by [Yan-K Media Works](https://Yan-K.tv/)

[繁體中文](README.zh-TW.md) | [日本語](README.ja.md)

Bone physics and constraints for Unity. Hair, skirts and tails swing, and objects follow others.

![Fig jumps and lands. The tail and scarf keep swinging for a moment.][chains-demo]

[chains-demo]: Images/chains.webp

- Chains of bones with springs, gravity, angle limits and stretch
- Sphere, capsule and plane colliders, also global ones that the chains of every character collide with
- [Edit several chains at once](Packages/com.yank.yasp/Documentation~/manager.md#changing-several-at-once) in YASP Manager and place colliders with its Body tab
- Position, Rotation, Scale, Parent, Aim and Look At constraints
- Grabbing and posing bones with hands, the mouse or scripts, also those of other characters, and in the Scene view
- Wind, which blows on every chain
- Chains that settle before they are shown, pause while nobody sees them, and ride in cars without swinging
- Values for the Animator: how far a chain is turned, stretched and squashed, and whether it is grabbed or posed
- Grabs and poses that scripts can share in multiplayer games
- [Tune physics in Edit Mode](Packages/com.yank.yasp/Documentation~/index.md#tuning-in-edit-mode) with a live preview and Scene view handles

## Requirements

- Unity 2022.3 or newer
- Burst 1.8.12 and Mathematics 1.2.6 or newer. Unity installs them together with YASP.

## Install

### From npm

1. In Unity open **Edit > Project Settings > Package Manager** and add a scoped registry:
   - Name: `Yan-K`
   - URL: `https://registry.npmjs.org`
   - Scope: `com.yank`
2. Open **Window > Package Manager** (newer versions: **Window > Package Management > Package Manager**), choose **My Registries** and install YASP.

### From a release

1. Download `com.yank.yasp-<version>.unitypackage` from [Releases](https://github.com/Yan-K/Unity-YASP/releases).
2. Drag it into the Project window of Unity, or choose **Assets > Import Package > Custom Package…** and select it.
3. Click **Import**. YASP is now in `Packages/com.yank.yasp` of your project.

To update, delete `Packages/com.yank.yasp` before you import the new version.

### With Git

1. Install [Git](https://git-scm.com/) on your computer.
2. In Unity open **Window > Package Manager** (newer versions: **Window > Package Management > Package Manager**).
3. Click **+**, choose **Add package from git URL…** (Unity 6: **Install package from git URL…**) and enter:

```
https://github.com/Yan-K/Unity-YASP.git?path=/Packages/com.yank.yasp
```

### From a folder

1. Clone the repo.
2. In the same menu choose **Add package from disk…** (Unity 6: **Install package from disk…**) and select `Packages/com.yank.yasp/package.json`.

## A tail in three minutes

You need a character with a tail made of bones, each one the child of the one before.

1. Select the first bone of the tail, the one at the body.
2. Click **Add Component** and choose **YASP > YASP Chain**. It moves this bone and everything below it.
3. Click **Presets** on the right of the line in the Inspector, and choose **Tail**.
4. Click **Preview** at the top of the chain, and drag or turn the character in the Scene view. The tail falls behind, swings past its rest pose and settles. Change the values while it moves: they stay. **Stop Preview** ends it.

![The Scene view shows Fig swaying beside YASP Manager with the Tail chain selected.][editor-manager]

In [YASP Manager](Packages/com.yank.yasp/Documentation~/manager.md), set **Test Motion** to **Swing** and click **Preview**. [Adjust Sway as Fig moves](Packages/com.yank.yasp/Documentation~/preview.md#in-yasp-manager) and watch the tip of the tail at each turn.

[editor-manager]: Images/editor-manager.webp

Change these next:

| You want | Change |
|---|---|
| Less swinging | Lower **Sway** |
| A faster return | Raise **Return** |
| A tail that hangs down | Raise **Gravity** a little, such as 0.1 |
| The last bone to move too | Set **Tip Offset** to where the tail ends |
| A tail that doesn't go through the leg | See below |

To keep the tail out of a leg:

1. Select the bone of the leg and add **YASP > YASP Collider**. Set **Shape** to **Capsule**, and **Radius**, **Height** and **Rotation** to fit the leg.
2. On the chain, under **Collision**, add the collider to **Colliders**.
3. Set **Radius** on the chain to half the thickness of the tail. With 0, the tail goes through spheres and capsules.

To give the whole body colliders in one step, use the **Body** tab of **Tools > YASP > YASP Manager**. See [Colliders](Packages/com.yank.yasp/Documentation~/colliders.md#body-tab).

What you change during the preview stays. What you change in Play Mode doesn't, as Unity discards it: to keep settings that you found there, save them with **Presets > Save as New Preset…** and apply them afterwards. A preset has no Radius, so write that down.

There is also a sample with all of this: select YASP in the Package Manager and import **Tail** under **Samples**. The sample **Interaction** has two characters that push each other's tails, wind, and tails that you pull with the mouse.

## Documentation

The [documentation](Packages/com.yank.yasp/Documentation~/index.md) covers settings, grabbing, wind, update order, teleports, known limits and scripting.

## Support YASP

YASP is open source under the MIT License and free to use, even in commercial projects. Bug reports and pull requests are always welcome.

If you enjoy using YASP, a star on GitHub or a mention of **YASP by Yan-K Media Works** in your project's credits would mean a lot to me.

You can also support my work on [BOOTH](https://yan-k.booth.pm/).

[MIT](LICENSE) © [Yan-K Media Works](https://Yan-K.tv/)
