# Interaction Bubbles Performance Patch

This lightweight Harmony patch requires Jaxe’s [Interaction Bubbles](https://steamcommunity.com/sharedfiles/filedetails/?id=1516158345). It reduces the time RimWorld spends processing speech bubbles while preserving their appearance, settings and controls.

# How It Works

Interaction Bubbles (IB) still controls which bubbles appear, where they go and when they expire. The examples below count the work the patch can skip at each step. Actual frame time depends on the scene.

| Step | Original IB | With the patch |
| --- | --- | --- |
| [Start drawing](https://github.com/Jaxe-Dev/Bubbles/blob/9945a12ca8a82030c89cb725cefd960599d17a41/source/Core/Bubbler.cs#L61-L72) | GUI event → camera checks → pawn ordering | Check for a repaint and active bubbles first |
| [Order one pawn’s messages](https://github.com/Jaxe-Dev/Bubbles/blob/9945a12ca8a82030c89cb725cefd960599d17a41/source/Core/Bubbler.cs#L74-L90) | Sort by tick → copy to array | Check tick order → copy and reverse if strictly increasing |
| [Size a bubble](https://github.com/Jaxe-Dev/Bubbles/blob/9945a12ca8a82030c89cb725cefd960599d17a41/source/Core/Bubble.cs#L56-L60) | Scale font → measure text → set padding | Scale font → reuse dimensions or set padding and measure |
| [Paint a bubble](https://github.com/Jaxe-Dev/Bubbles/blob/9945a12ca8a82030c89cb725cefd960599d17a41/source/Core/Bubble.cs#L66-L88) | Check opacity → draw background and text | Check opacity → check screen bounds → draw if visible |

### 1. Skip bubble processing outside repaints

RimWorld can call IB several times per frame. Even a single mouse click or keypress can make unpatched IB process the same bubbles again. Only `Repaint` draws bubbles on screen, yet IB can check the camera zoom, sort pawns and messages, and measure text on each call.

In a frame with just `Layout` and `Repaint`, [ShouldDraw](Source/Bootstrap.cs#L79-L80) cuts two passes down to one. Skipping the `Layout` pass saves CPU time and avoids allocating temporary arrays for sorting. If IB has no bubbles, both calls stop before the camera check.

```csharp
private static bool ShouldDraw(Dictionary<Pawn, List<Bubble>> ___Dictionary) =>
    Event.current?.type == EventType.Repaint && ___Dictionary.Count != 0;
```

### 2. Skip sorting when messages arrive in order

To draw the newest message first, IB uses LINQ’s [`OrderByDescending`](https://github.com/Jaxe-Dev/Bubbles/blob/9945a12ca8a82030c89cb725cefd960599d17a41/source/Core/Bubbler.cs#L74-L90) on every repaint. Even if a pawn’s messages stay the same, each sort repeats the comparisons and allocates temporary buffers.

For messages from ticks `100, 120, 140`, [Snapshot](Source/Bootstrap.cs#L83-L98) checks that `100 < 120 < 140`, then reverses a copy to get `140, 120, 100`. This skips the sort and its temporary buffers.

```csharp
var copy = list.ToArray();
Array.Reverse(copy);
return copy;
```

The copy lets IB safely remove expired messages from the original list while drawing. If two messages share a tick or arrive out of order, the patch uses IB’s original sort. This keeps `120A` before `120B` when both arrive at tick `120`.

### 3. Measure the same text once

IB [measures the same bubble](https://github.com/Jaxe-Dev/Bubbles/blob/9945a12ca8a82030c89cb725cefd960599d17a41/source/Core/Bubble.cs#L104-L109) on every repaint, typically once per frame. At 200 FPS, that’s 200 measurements per second from repaints alone. The patch measures it once and reuses the result until the text, settings or scale change.

[Changed](Source/Layout.cs#L25-L34) remembers the last layout for each bubble using seven inputs.

```csharp
var key = (TextOf(bubble), scale, Prefs.UIScale, S.FontSize.Value, S.WidthMax.Value,
    S.PaddingX.Value, S.PaddingY.Value);
if (state.Key == key) return false;
```

A small zoom change can round to the same font size and keep the same effective scale. When an input changes, the patch [applies the new padding before measuring](Source/Layout.cs#L48-L59) so the saved dimensions include the correct padding.

### 4. Skip drawing off-screen bubbles

When you pan away from a conversation, IB can still try to draw bubbles you can no longer see. [IB 4.3](https://github.com/Jaxe-Dev/Bubbles/blob/9945a12ca8a82030c89cb725cefd960599d17a41/source/Core/Bubble.cs#L30-L84) draws two background layers with nine pieces each, then adds the text. That’s 18 calls to `DrawTexturePart` and one to `GUI.Label` per bubble on every repaint.

[OnScreen](Source/Layout.cs#L36-L37) checks the bubble’s edges, so a bubble can remain visible even after the pawn leaves the screen. Once the entire bubble moves beyond a one-unit margin around the screen, the patch [skips all 19 calls](Source/Layout.cs#L61-L77).

```csharp
private static bool OnScreen(Rect r) => r.xMax >= -1 && r.yMax >= -1 &&
    r.xMin <= UI.screenWidth + 1 && r.yMin <= UI.screenHeight + 1;
```

IB handles fading and Shift-hover first, so off-screen bubbles still expire normally.

# Compatibility

Supports **RimWorld 1.6 and 1.7**. You can safely add or remove the patch mid-save.

### Load Order

Harmony → Interaction Bubbles → Interaction Bubbles Performance Patch

# Building

Compile both files in `Source/` together as `IBOptimized.dll` once per game version. Use the matching `Bubbles.dll` and `0Harmony.dll` from the Workshop mods. These are the references and compiler settings used for the release.

| RimWorld | Game references | Interaction Bubbles | Harmony | Compiler symbol |
| --- | --- | --- | --- | --- |
| 1.6 | `Krafs.Rimworld.Ref` 1.6.4871 (`net472`) | 4.2 | 2.4.3 | Define `RW16` |
| 1.7 | RimWorld 1.7.5041 game directory, including `UnityStubs.dll` | 4.3 | 3.0.0 | Leave `RW16` undefined |

Place each DLL in the patch’s corresponding `1.6/Assemblies/` or `1.7/Assemblies/` folder.

# License

SaltGin’s original code and documentation for this patch are available under the [MIT License](LICENSE).

[Interaction Bubbles](https://github.com/Jaxe-Dev/Bubbles) is the work of Jaxe. Its code and assets remain the property of their respective rights holders and are outside the scope of this license.
