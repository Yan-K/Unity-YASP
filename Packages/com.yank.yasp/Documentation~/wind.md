# Wind

**YASP Wind** blows on every chain in the scene, also on those of other characters. It blows along the Z axis of its object, the blue one of the Move tool.

![The scarf lifts in the wind while the tail stays still.][wind-demo]

The same wind reaches both chains. **Wind** is 1 on the scarf and 0 on the tail.

[wind-demo]: ../../../Images/wind.webp

| Setting | Default | Range | What it does |
|---|---|---|---|
| **Strength** | 0.3 | 0 to 1 | How far the wind takes the bones toward where it blows, as a part of the whole way. 1: all the way. |
| **Turbulence** | 0.5 | 0 to 1 | How much of the strength comes and goes in gusts, which also turn the wind a little. 0: always the whole strength. |
| **Gust Speed** | 1 | 0 or more | About how many gusts go by in a second. 0: they stay where they are. |
| **Range** | 0 | 0 or more | The radius of a sphere around the object, in meters, where the wind blows. It is weaker toward the edge, and gone there. 0: everywhere in the scene. |

Like Gravity, wind is a part of the way toward a direction, and not a force. So the bones never go further than along the wind, whatever Return and the other settings are.

**Wind** in the **Motion** section of a chain says how much its bones feel it. It is 1 from the start, and 0 leaves the chain out. A curve can let the ends feel more than the root. See [Chains](chains.md#motion).

## Good to know

- Winds add up.
- The Wind Zone of Unity doesn't count.
- For Range, the place of the root of a chain counts. The whole chain then gets the same strength.
- Gusts depend on the time and on where a bone is. So two characters next to each other get them one after the other.
- Posed bones feel the wind too, although gravity doesn't pull them. See [Grabbing and posing](grabbing.md#posing).
- A selected wind shows its arrow and range in the Scene view. Seen along the wind, the arrow is a ring, with a dot when the wind blows toward you and with a cross when it blows away from you.
