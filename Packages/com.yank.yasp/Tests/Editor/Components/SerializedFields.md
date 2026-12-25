# Serialized fields

Everything that YASP saves, with the paths for `SerializedObject` and animation clips. Scenes, prefabs, animations and other tools depend on it, so the tests fail when anything here is different from the code.

- A field with another name loses what was saved under the old one, and animations and other tools break.
- New enum values, and values that mean something else now, need a higher `kDataVersion` of the type, so that older versions of YASP leave the data alone.
- Only the paths marked as animated work in animations.
- Other tools shouldn't write `dataVersion`.
- Presets have no version. What a file has that this version doesn't know is left out, and what it lacks has its default.

## YanK.Yasp.YaspChain, YanK.Yasp

| Path | Type | Default | Animated |
|---|---|---|---|
| `dataVersion` | int | 1 | |
| `root` | Transform | none | |
| `ignored` | List&lt;Transform&gt; | empty | |
| `excludeOtherChains` | bool | true | |
| `tipOffset` | Vector3 | (0, 0, 0) | |
| `branchMode` | BranchMode | Still | |
| `colliders` | List&lt;YaspCollider&gt; | empty | |
| `useGlobalColliders` | bool | true | |
| `settings.model` | BehaviourModel | V1 | |
| `settings.motionMode` | MotionMode | Simple | |
| `settings.returnStrength.value` | float | 0.5 | yes |
| `settings.returnStrength.useCurve` | bool | false | |
| `settings.returnStrength.curve` | AnimationCurve | (0, 1) (1, 1) | |
| `settings.sway.value` | float | 0 | yes |
| `settings.sway.useCurve` | bool | false | |
| `settings.sway.curve` | AnimationCurve | (0, 1) (1, 1) | |
| `settings.inertia.value` | float | 0 | yes |
| `settings.inertia.useCurve` | bool | false | |
| `settings.inertia.curve` | AnimationCurve | (0, 1) (1, 1) | |
| `settings.stiffness.value` | float | 0 | yes |
| `settings.stiffness.useCurve` | bool | false | |
| `settings.stiffness.curve` | AnimationCurve | (0, 1) (1, 1) | |
| `settings.gravity.value` | float | 0 | yes |
| `settings.gravity.useCurve` | bool | false | |
| `settings.gravity.curve` | AnimationCurve | (0, 1) (1, 1) | |
| `settings.gravityFalloff.value` | float | 0 | yes |
| `settings.gravityFalloff.useCurve` | bool | false | |
| `settings.gravityFalloff.curve` | AnimationCurve | (0, 1) (1, 1) | |
| `settings.steadiness.value` | float | 0 | yes |
| `settings.steadiness.useCurve` | bool | false | |
| `settings.steadiness.curve` | AnimationCurve | (0, 1) (1, 1) | |
| `settings.wind.value` | float | 1 | yes |
| `settings.wind.useCurve` | bool | false | |
| `settings.wind.curve` | AnimationCurve | (0, 1) (1, 1) | |
| `settings.steadyMode` | SteadyMode | All | |
| `settings.limitMode` | LimitMode | None | |
| `settings.angleLimitDegrees.value` | float | 180 | yes |
| `settings.angleLimitDegrees.useCurve` | bool | false | |
| `settings.angleLimitDegrees.curve` | AnimationCurve | (0, 1) (1, 1) | |
| `settings.sideAngleLimitDegrees.value` | float | 180 | yes |
| `settings.sideAngleLimitDegrees.useCurve` | bool | false | |
| `settings.sideAngleLimitDegrees.curve` | AnimationCurve | (0, 1) (1, 1) | |
| `settings.limitPitchDegrees.value` | float | 0 | yes |
| `settings.limitPitchDegrees.useCurve` | bool | false | |
| `settings.limitPitchDegrees.curve` | AnimationCurve | (0, 1) (1, 1) | |
| `settings.limitYawDegrees.value` | float | 0 | yes |
| `settings.limitYawDegrees.useCurve` | bool | false | |
| `settings.limitYawDegrees.curve` | AnimationCurve | (0, 1) (1, 1) | |
| `settings.limitRollDegrees.value` | float | 0 | yes |
| `settings.limitRollDegrees.useCurve` | bool | false | |
| `settings.limitRollDegrees.curve` | AnimationCurve | (0, 1) (1, 1) | |
| `settings.radius.value` | float | 0 | yes |
| `settings.radius.useCurve` | bool | false | |
| `settings.radius.curve` | AnimationCurve | (0, 1) (1, 1) | |
| `settings.stretchLimit.value` | float | 0 | yes |
| `settings.stretchLimit.useCurve` | bool | false | |
| `settings.stretchLimit.curve` | AnimationCurve | (0, 1) (1, 1) | |
| `settings.squashLimit.value` | float | 0 | yes |
| `settings.squashLimit.useCurve` | bool | false | |
| `settings.squashLimit.curve` | AnimationCurve | (0, 1) (1, 1) | |
| `settings.stretchResponse.value` | float | 0 | yes |
| `settings.stretchResponse.useCurve` | bool | false | |
| `settings.stretchResponse.curve` | AnimationCurve | (0, 1) (1, 1) | |
| `settings.grabFollow` | float | 0.5 | yes |
| `bonesAreAnimated` | bool | false | |
| `settingsAreAnimated` | bool | false | |
| `resetOnDisable` | bool | false | |
| `detectTeleports` | bool | true | |
| `teleportSpeed` | float | 30 | |
| `settleSeconds` | float | 0 | |
| `pauseWhenInvisible` | bool | false | |
| `movementBase` | Transform | none | |
| `canBeGrabbed` | bool | false | yes |
| `canBePosed` | bool | false | yes |

## YanK.Yasp.YaspCollider, YanK.Yasp

| Path | Type | Default | Animated |
|---|---|---|---|
| `dataVersion` | int | 1 | |
| `root` | Transform | none | |
| `shape` | ColliderShape | Sphere | |
| `radius` | float | 0.1 | yes |
| `height` | float | 0.3 | yes |
| `position` | Vector3 | (0, 0, 0) | yes |
| `rotationDegrees` | Vector3 | (0, 0, 0) | yes |
| `keepInside` | bool | false | yes |
| `bonesAsSpheres` | bool | false | yes |
| `isGlobal` | bool | false | |

## YanK.Yasp.YaspPositionConstraint, YanK.Yasp

| Path | Type | Default | Animated |
|---|---|---|---|
| `dataVersion` | int | 1 | |
| `constrainedObject` | Transform | none | |
| `active` | bool | true | yes |
| `weight` | float | 1 | yes |
| `sources.count` | int | 0 | |
| `sources.item0…15.transform` | Transform | none | |
| `sources.item0…15.weight` | float | 0 | yes |
| `sources.item0…15.positionOffset` | Vector3 | (0, 0, 0) | yes |
| `sources.item0…15.rotationOffsetDegrees` | Vector3 | (0, 0, 0) | yes |
| `sources.more` | List&lt;ConstraintSource&gt; | empty | |
| `sources.more.Array.data[…].transform` | Transform | none | |
| `sources.more.Array.data[…].weight` | float | 0 | |
| `sources.more.Array.data[…].positionOffset` | Vector3 | (0, 0, 0) | |
| `sources.more.Array.data[…].rotationOffsetDegrees` | Vector3 | (0, 0, 0) | |
| `locked` | bool | true | |
| `activatedObjects` | List&lt;Transform&gt; | empty | |
| `objectIsAnimated` | bool | false | |
| `inLocalSpace` | bool | false | yes |
| `holdInWorld` | bool | false | yes |
| `rebakeOnRelease` | bool | false | yes |
| `smoothingSeconds` | float | 0 | yes |
| `positionAxes.x` | bool | true | yes |
| `positionAxes.y` | bool | true | yes |
| `positionAxes.z` | bool | true | yes |
| `restPosition` | Vector3 | (0, 0, 0) | yes |
| `positionOffset` | Vector3 | (0, 0, 0) | yes |

## YanK.Yasp.YaspRotationConstraint, YanK.Yasp

| Path | Type | Default | Animated |
|---|---|---|---|
| `dataVersion` | int | 1 | |
| `constrainedObject` | Transform | none | |
| `active` | bool | true | yes |
| `weight` | float | 1 | yes |
| `sources.count` | int | 0 | |
| `sources.item0…15.transform` | Transform | none | |
| `sources.item0…15.weight` | float | 0 | yes |
| `sources.item0…15.positionOffset` | Vector3 | (0, 0, 0) | yes |
| `sources.item0…15.rotationOffsetDegrees` | Vector3 | (0, 0, 0) | yes |
| `sources.more` | List&lt;ConstraintSource&gt; | empty | |
| `sources.more.Array.data[…].transform` | Transform | none | |
| `sources.more.Array.data[…].weight` | float | 0 | |
| `sources.more.Array.data[…].positionOffset` | Vector3 | (0, 0, 0) | |
| `sources.more.Array.data[…].rotationOffsetDegrees` | Vector3 | (0, 0, 0) | |
| `locked` | bool | true | |
| `activatedObjects` | List&lt;Transform&gt; | empty | |
| `objectIsAnimated` | bool | false | |
| `inLocalSpace` | bool | false | yes |
| `holdInWorld` | bool | false | yes |
| `rebakeOnRelease` | bool | false | yes |
| `smoothingSeconds` | float | 0 | yes |
| `rotationAxes.x` | bool | true | yes |
| `rotationAxes.y` | bool | true | yes |
| `rotationAxes.z` | bool | true | yes |
| `restRotationDegrees` | Vector3 | (0, 0, 0) | yes |
| `rotationOffsetDegrees` | Vector3 | (0, 0, 0) | yes |

## YanK.Yasp.YaspScaleConstraint, YanK.Yasp

| Path | Type | Default | Animated |
|---|---|---|---|
| `dataVersion` | int | 1 | |
| `constrainedObject` | Transform | none | |
| `active` | bool | true | yes |
| `weight` | float | 1 | yes |
| `sources.count` | int | 0 | |
| `sources.item0…15.transform` | Transform | none | |
| `sources.item0…15.weight` | float | 0 | yes |
| `sources.item0…15.positionOffset` | Vector3 | (0, 0, 0) | yes |
| `sources.item0…15.rotationOffsetDegrees` | Vector3 | (0, 0, 0) | yes |
| `sources.more` | List&lt;ConstraintSource&gt; | empty | |
| `sources.more.Array.data[…].transform` | Transform | none | |
| `sources.more.Array.data[…].weight` | float | 0 | |
| `sources.more.Array.data[…].positionOffset` | Vector3 | (0, 0, 0) | |
| `sources.more.Array.data[…].rotationOffsetDegrees` | Vector3 | (0, 0, 0) | |
| `locked` | bool | true | |
| `activatedObjects` | List&lt;Transform&gt; | empty | |
| `objectIsAnimated` | bool | false | |
| `inLocalSpace` | bool | false | yes |
| `holdInWorld` | bool | false | yes |
| `rebakeOnRelease` | bool | false | yes |
| `smoothingSeconds` | float | 0 | yes |
| `scaleAxes.x` | bool | true | yes |
| `scaleAxes.y` | bool | true | yes |
| `scaleAxes.z` | bool | true | yes |
| `restScale` | Vector3 | (1, 1, 1) | yes |
| `scaleOffset` | Vector3 | (1, 1, 1) | yes |

## YanK.Yasp.YaspParentConstraint, YanK.Yasp

| Path | Type | Default | Animated |
|---|---|---|---|
| `dataVersion` | int | 1 | |
| `constrainedObject` | Transform | none | |
| `active` | bool | true | yes |
| `weight` | float | 1 | yes |
| `sources.count` | int | 0 | |
| `sources.item0…15.transform` | Transform | none | |
| `sources.item0…15.weight` | float | 0 | yes |
| `sources.item0…15.positionOffset` | Vector3 | (0, 0, 0) | yes |
| `sources.item0…15.rotationOffsetDegrees` | Vector3 | (0, 0, 0) | yes |
| `sources.more` | List&lt;ConstraintSource&gt; | empty | |
| `sources.more.Array.data[…].transform` | Transform | none | |
| `sources.more.Array.data[…].weight` | float | 0 | |
| `sources.more.Array.data[…].positionOffset` | Vector3 | (0, 0, 0) | |
| `sources.more.Array.data[…].rotationOffsetDegrees` | Vector3 | (0, 0, 0) | |
| `locked` | bool | true | |
| `activatedObjects` | List&lt;Transform&gt; | empty | |
| `objectIsAnimated` | bool | false | |
| `inLocalSpace` | bool | false | yes |
| `holdInWorld` | bool | false | yes |
| `rebakeOnRelease` | bool | false | yes |
| `smoothingSeconds` | float | 0 | yes |
| `positionAxes.x` | bool | true | yes |
| `positionAxes.y` | bool | true | yes |
| `positionAxes.z` | bool | true | yes |
| `rotationAxes.x` | bool | true | yes |
| `rotationAxes.y` | bool | true | yes |
| `rotationAxes.z` | bool | true | yes |
| `restPosition` | Vector3 | (0, 0, 0) | yes |
| `restRotationDegrees` | Vector3 | (0, 0, 0) | yes |

## YanK.Yasp.YaspAimConstraint, YanK.Yasp

| Path | Type | Default | Animated |
|---|---|---|---|
| `dataVersion` | int | 1 | |
| `constrainedObject` | Transform | none | |
| `active` | bool | true | yes |
| `weight` | float | 1 | yes |
| `sources.count` | int | 0 | |
| `sources.item0…15.transform` | Transform | none | |
| `sources.item0…15.weight` | float | 0 | yes |
| `sources.item0…15.positionOffset` | Vector3 | (0, 0, 0) | yes |
| `sources.item0…15.rotationOffsetDegrees` | Vector3 | (0, 0, 0) | yes |
| `sources.more` | List&lt;ConstraintSource&gt; | empty | |
| `sources.more.Array.data[…].transform` | Transform | none | |
| `sources.more.Array.data[…].weight` | float | 0 | |
| `sources.more.Array.data[…].positionOffset` | Vector3 | (0, 0, 0) | |
| `sources.more.Array.data[…].rotationOffsetDegrees` | Vector3 | (0, 0, 0) | |
| `locked` | bool | true | |
| `activatedObjects` | List&lt;Transform&gt; | empty | |
| `objectIsAnimated` | bool | false | |
| `inLocalSpace` | bool | false | yes |
| `holdInWorld` | bool | false | yes |
| `rebakeOnRelease` | bool | false | yes |
| `smoothingSeconds` | float | 0 | yes |
| `rotationAxes.x` | bool | true | yes |
| `rotationAxes.y` | bool | true | yes |
| `rotationAxes.z` | bool | true | yes |
| `restRotationDegrees` | Vector3 | (0, 0, 0) | yes |
| `rotationOffsetDegrees` | Vector3 | (0, 0, 0) | yes |
| `aimAxis` | Vector3 | (0, 0, 1) | yes |
| `upAxis` | Vector3 | (0, 1, 0) | yes |
| `upMode` | AimUpMode | WorldY | |
| `upVector` | Vector3 | (0, 1, 0) | yes |
| `upObject` | Transform | none | |

## YanK.Yasp.YaspLookAtConstraint, YanK.Yasp

| Path | Type | Default | Animated |
|---|---|---|---|
| `dataVersion` | int | 1 | |
| `constrainedObject` | Transform | none | |
| `active` | bool | true | yes |
| `weight` | float | 1 | yes |
| `sources.count` | int | 0 | |
| `sources.item0…15.transform` | Transform | none | |
| `sources.item0…15.weight` | float | 0 | yes |
| `sources.item0…15.positionOffset` | Vector3 | (0, 0, 0) | yes |
| `sources.item0…15.rotationOffsetDegrees` | Vector3 | (0, 0, 0) | yes |
| `sources.more` | List&lt;ConstraintSource&gt; | empty | |
| `sources.more.Array.data[…].transform` | Transform | none | |
| `sources.more.Array.data[…].weight` | float | 0 | |
| `sources.more.Array.data[…].positionOffset` | Vector3 | (0, 0, 0) | |
| `sources.more.Array.data[…].rotationOffsetDegrees` | Vector3 | (0, 0, 0) | |
| `locked` | bool | true | |
| `activatedObjects` | List&lt;Transform&gt; | empty | |
| `objectIsAnimated` | bool | false | |
| `inLocalSpace` | bool | false | yes |
| `holdInWorld` | bool | false | yes |
| `rebakeOnRelease` | bool | false | yes |
| `smoothingSeconds` | float | 0 | yes |
| `rotationAxes.x` | bool | true | yes |
| `rotationAxes.y` | bool | true | yes |
| `rotationAxes.z` | bool | true | yes |
| `restRotationDegrees` | Vector3 | (0, 0, 0) | yes |
| `rotationOffsetDegrees` | Vector3 | (0, 0, 0) | yes |
| `rollDegrees` | float | 0 | yes |
| `useUpObject` | bool | false | yes |
| `upObject` | Transform | none | |

## YanK.Yasp.YaspAnimatorOutput, YanK.Yasp

| Path | Type | Default | Animated |
|---|---|---|---|
| `dataVersion` | int | 1 | |
| `chain` | YaspChain | none | |
| `animator` | Animator | none | |
| `angleParameter` | string | empty | |
| `stretchParameter` | string | empty | |
| `squashParameter` | string | empty | |
| `grabbedParameter` | string | empty | |
| `posedParameter` | string | empty | |

## YanK.Yasp.YaspGrabber, YanK.Yasp

| Path | Type | Default | Animated |
|---|---|---|---|
| `dataVersion` | int | 1 | |
| `radius` | float | 0.1 | yes |
| `grabbing` | bool | false | yes |

## YanK.Yasp.YaspWind, YanK.Yasp

| Path | Type | Default | Animated |
|---|---|---|---|
| `dataVersion` | int | 1 | |
| `strength` | float | 0.3 | yes |
| `turbulence` | float | 0.5 | yes |
| `gustSpeed` | float | 1 | yes |
| `range` | float | 0 | yes |

## YanK.Yasp.YaspPreset, YanK.Yasp

| Path | Type | Default |
|---|---|---|
| `settings.model` | BehaviourModel | V1 |
| `settings.motionMode` | MotionMode | Simple |
| `settings.returnStrength.value` | float | 0.5 |
| `settings.returnStrength.useCurve` | bool | false |
| `settings.returnStrength.curve` | AnimationCurve | (0, 1) (1, 1) |
| `settings.sway.value` | float | 0 |
| `settings.sway.useCurve` | bool | false |
| `settings.sway.curve` | AnimationCurve | (0, 1) (1, 1) |
| `settings.inertia.value` | float | 0 |
| `settings.inertia.useCurve` | bool | false |
| `settings.inertia.curve` | AnimationCurve | (0, 1) (1, 1) |
| `settings.stiffness.value` | float | 0 |
| `settings.stiffness.useCurve` | bool | false |
| `settings.stiffness.curve` | AnimationCurve | (0, 1) (1, 1) |
| `settings.gravity.value` | float | 0 |
| `settings.gravity.useCurve` | bool | false |
| `settings.gravity.curve` | AnimationCurve | (0, 1) (1, 1) |
| `settings.gravityFalloff.value` | float | 0 |
| `settings.gravityFalloff.useCurve` | bool | false |
| `settings.gravityFalloff.curve` | AnimationCurve | (0, 1) (1, 1) |
| `settings.steadiness.value` | float | 0 |
| `settings.steadiness.useCurve` | bool | false |
| `settings.steadiness.curve` | AnimationCurve | (0, 1) (1, 1) |
| `settings.wind.value` | float | 1 |
| `settings.wind.useCurve` | bool | false |
| `settings.wind.curve` | AnimationCurve | (0, 1) (1, 1) |
| `settings.steadyMode` | SteadyMode | All |
| `settings.limitMode` | LimitMode | None |
| `settings.angleLimitDegrees.value` | float | 180 |
| `settings.angleLimitDegrees.useCurve` | bool | false |
| `settings.angleLimitDegrees.curve` | AnimationCurve | (0, 1) (1, 1) |
| `settings.sideAngleLimitDegrees.value` | float | 180 |
| `settings.sideAngleLimitDegrees.useCurve` | bool | false |
| `settings.sideAngleLimitDegrees.curve` | AnimationCurve | (0, 1) (1, 1) |
| `settings.limitPitchDegrees.value` | float | 0 |
| `settings.limitPitchDegrees.useCurve` | bool | false |
| `settings.limitPitchDegrees.curve` | AnimationCurve | (0, 1) (1, 1) |
| `settings.limitYawDegrees.value` | float | 0 |
| `settings.limitYawDegrees.useCurve` | bool | false |
| `settings.limitYawDegrees.curve` | AnimationCurve | (0, 1) (1, 1) |
| `settings.limitRollDegrees.value` | float | 0 |
| `settings.limitRollDegrees.useCurve` | bool | false |
| `settings.limitRollDegrees.curve` | AnimationCurve | (0, 1) (1, 1) |
| `settings.stretchLimit.value` | float | 0 |
| `settings.stretchLimit.useCurve` | bool | false |
| `settings.stretchLimit.curve` | AnimationCurve | (0, 1) (1, 1) |
| `settings.squashLimit.value` | float | 0 |
| `settings.squashLimit.useCurve` | bool | false |
| `settings.squashLimit.curve` | AnimationCurve | (0, 1) (1, 1) |
| `settings.stretchResponse.value` | float | 0 |
| `settings.stretchResponse.useCurve` | bool | false |
| `settings.stretchResponse.curve` | AnimationCurve | (0, 1) (1, 1) |
| `settings.grabFollow` | float | 0.5 |

## YanK.Yasp.YaspSettings, YanK.Yasp

| Path | Type | Default |
|---|---|---|
| `dataVersion` | int | 1 |
| `timing` | SimulationTiming | AfterLateUpdate |
| `clock` | SimulationClock | Scaled |
| `maxStepsPerFrame` | int | 6 |

## YanK.Yasp.BehaviourModel

| Value | Name |
|---|---|
| 1 | V1 |

## YanK.Yasp.BranchMode

| Value | Name |
|---|---|
| 0 | Still |
| 1 | FirstChild |
| 2 | Average |

## YanK.Yasp.MotionMode

| Value | Name |
|---|---|
| 0 | Simple |
| 1 | Advanced |

## YanK.Yasp.SteadyMode

| Value | Name |
|---|---|
| 0 | All |
| 1 | Locomotion |

## YanK.Yasp.LimitMode

| Value | Name |
|---|---|
| 0 | None |
| 1 | Cone |
| 2 | Hinge |
| 3 | Polar |

## YanK.Yasp.ColliderShape

| Value | Name |
|---|---|
| 0 | Sphere |
| 1 | Capsule |
| 2 | Plane |

## YanK.Yasp.AimUpMode

| Value | Name |
|---|---|
| 0 | WorldY |
| 1 | TowardObject |
| 2 | ObjectRotation |
| 3 | Vector |
| 4 | None |

## YanK.Yasp.SimulationTiming

| Value | Name |
|---|---|
| 0 | AfterLateUpdate |
| 1 | BeforeLateUpdate |
| 2 | Manual |

## YanK.Yasp.SimulationClock

| Value | Name |
|---|---|
| 0 | Scaled |
| 1 | Unscaled |
