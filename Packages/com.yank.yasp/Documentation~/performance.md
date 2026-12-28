# Performance

[繁體中文](zh-TW/performance.md) | [日本語](ja/performance.md)

With 10 characters and 380 chains, the median frame took **0.803 ms** with YASP. About 0.17 ms of it was the physics.

All tables show the median in milliseconds. Lower is faster.

## Whole frame

The character is a humanoid with 354 bones, 17 skinned meshes, 38 chains and 9 capsule colliders. The time includes the Animator, two blend shapes, skinning, rendering and the physics. The VRM rows load complete VRM characters, so they also include expressions and gaze. Physics Converter converted the settings from the same character, and the systems don’t move exactly alike.

| System | 1 character | 10 characters | 50 characters |
| --- | ---: | ---: | ---: |
| No physics | 0.307 | 0.623 | 2.401 |
| **YASP** | 0.384 | 0.803 | 3.204 |
| Dynamic Bone | 0.552 | 2.929 | 15.347 |
| Jiggle Physics | 0.417 | 1.044 | 3.730 |
| MagicaCloth2 | 0.410 | 1.013 | 4.096 |
| Imitated Physics | 0.896 | 6.657 | 41.175 |
| VRM 1.0 Spring Bone | 0.400 | 0.907 | 3.294 |
| VRM 0.x Spring Bone | 0.899 | 6.315 | 33.639 |

## Physics only

The whole frame minus the same character without physics. VRM is compared with the VRM character without springs.

| System | 1 character | 10 characters | 50 characters |
| --- | ---: | ---: | ---: |
| **YASP** | 0.091 | 0.171 | 0.813 |
| Dynamic Bone | 0.265 | 2.291 | 12.674 |
| Jiggle Physics | 0.116 | 0.408 | 1.358 |
| MagicaCloth2 | 0.093 | 0.368 | 1.755 |
| Imitated Physics | 0.564 | 6.053 | 38.410 |
| VRM 1.0 Spring Bone | 0.093 | 0.153 | 0.807 |
| VRM 0.x Spring Bone | 0.585 | 5.660 | 31.115 |

## Parent constraints

Each target follows one source’s world position and rotation on all axes with a weight of 1 and zero offset. This scene has 40 targets for each of one or ten rigs, without characters or bone physics.

| System | 40 targets | 400 targets |
| --- | ---: | ---: |
| No constraint | 0.175 | 0.185 |
| **YASP** | 0.191 | 0.271 |
| Unity Parent Constraint | 0.198 | 0.702 |
| Imitated Constraint | 0.278 | 13.076 |

## Method

- Recorded on 2026-12-29 on a Windows 11 PC with an AMD Ryzen 7 9800X3D (8 cores, 16 threads), 128 GB of memory and an NVIDIA GeForce RTX 4080 SUPER. Unity 6000.0.67f1 Windows Player, Mono, Burst, Direct3D 11 and 15 Unity job workers.
- Every frame advanced the scene by 1/60 s, with VSync off and no frame cap.
- Each run started a fresh Player, warmed up for 180 frames, collected garbage, waited 10 frames and timed 600 frames. Each of eight rounds shuffled the run order. The tables show the median of the rounds. The physics-only figures were subtracted within each round first.
- After the timing, 60 more frames checked that every chain moved, that every mesh was visible and skinned, that the Animator pose was the same for all systems, and that each Parent target followed its source within 0.1 mm and 0.15°. All 304 runs passed.

### Solver settings

- Every system used the values that Physics Converter (Avatar Toolbox 2.2.0) wrote. No physics value was changed by hand. Every system ran at 60 Hz. The four constraints of the original character were removed for all systems.
- VRM 1.0 used UniVRM 0.131.0 with `Vrm10FastSpringboneRuntime` and no Control Rig. VRM 0.x used `VRM.VRMSpringBone` of the same version.
- The version of Jiggle Physics was 16.2.2, and that of Imitated Physics 0.1.4.

[All eight rounds (CSV)][runs] · [Environment (JSON)][host]

[runs]: data/windows-player.csv
[host]: data/windows-environment.json
