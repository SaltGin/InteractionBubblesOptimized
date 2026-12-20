# Interaction Bubbles Optimized

This repository contains the source code for Interaction Bubbles Optimized, a lightweight Harmony patch for Jaxe’s [Interaction Bubbles](https://steamcommunity.com/sharedfiles/filedetails/?id=1516158345). It reduces the time RimWorld spends processing speech bubbles while preserving their appearance, settings and controls.

# How It Works

Interaction Bubbles (IB) still controls which bubbles appear, where they go and when they expire. The examples below count the work the patch can skip at each step. Actual frame time depends on the scene.

| Step | Original IB | With the patch |
| --- | --- | --- |
| [Start drawing](https://github.com/Jaxe-Dev/Bubbles/blob/9945a12ca8a82030c89cb725cefd960599d17a41/source/Core/Bubbler.cs#L61-L72) | GUI event → camera checks → pawn ordering | Check for a repaint and active bubbles first |
| [Order one pawn’s messages](https://github.com/Jaxe-Dev/Bubbles/blob/9945a12ca8a82030c89cb725cefd960599d17a41/source/Core/Bubbler.cs#L74-L90) | Sort by tick → copy to array | Check tick order → copy and reverse if strictly increasing |
| [Size a bubble](https://github.com/Jaxe-Dev/Bubbles/blob/9945a12ca8a82030c89cb725cefd960599d17a41/source/Core/Bubble.cs#L56-L60) | Scale font → measure text → set padding | Scale font → reuse dimensions or set padding and measure |
| [Paint a bubble](https://github.com/Jaxe-Dev/Bubbles/blob/9945a12ca8a82030c89cb725cefd960599d17a41/source/Core/Bubble.cs#L66-L88) | Check opacity → draw background and text | Check opacity → check screen bounds → draw if visible |

### 1. Skip unnecessary GUI events

Suppose a frame has a `Layout` event followed by a `Repaint`. Both still reach IB’s GUI callback. With bubbles on screen, [ShouldDraw](Source/Bootstrap.cs#L62-L63) reduces two passes through the drawing logic to one. With an empty bubble dictionary, both events stop before the camera check.

```csharp
private static bool ShouldDraw(Dictionary<Pawn, List<Bubble>> ___Dictionary) =>
    Event.current?.type == EventType.Repaint && ___Dictionary.Count != 0;
```

### 2. Put the newest message first

A pawn has three messages from ticks `100, 120, 140`. [Snapshot](Source/Bootstrap.cs#L66-L81) verifies their order with two comparisons, then reverses a copy to produce `140, 120, 100`. Each repaint still needs one array for this pawn, but skips LINQ’s temporary sorting buffers.

```csharp
var copy = list.ToArray();
Array.Reverse(copy);
return copy;
```

The copy lets IB remove expired bubbles from the live list during traversal. For `100, 120A, 120B`, reversing would swap A and B. The patch keeps IB’s stable sort for ties and out-of-order messages, yielding `120A, 120B, 100`.

### 3. Measure the same text once

Imagine a pawn walking across the screen with the same bubble for 120 repaints. With unchanged settings and scale, IB calls [`CalcSize` and `CalcHeight`](https://github.com/Jaxe-Dev/Bubbles/blob/9945a12ca8a82030c89cb725cefd960599d17a41/source/Core/Bubble.cs#L104-L109) 120 times each. The patch calls each once, reuses the dimensions for the next 119 repaints and still updates the position every time.

[Changed](Source/Layout.cs#L25-L34) remembers the last layout for each bubble using seven inputs.

```csharp
var key = (TextOf(bubble), scale, Prefs.UIScale, S.FontSize.Value, S.WidthMax.Value,
    S.PaddingX.Value, S.PaddingY.Value);
if (state.Key == key) return false;
```

A small zoom change can round to the same font size and keep the same effective scale. When an input changes, the patch [applies the new padding before measuring](Source/Layout.cs#L48-L59) so the saved dimensions include the correct padding.

### 4. Skip drawing beyond the screen edge

Pan the camera until a pawn leaves the screen but part of its bubble remains visible. [OnScreen](Source/Layout.cs#L36-L37) checks the bubble’s final rectangle, so the visible portion still draws.

```csharp
private static bool OnScreen(Rect r) => r.xMax >= -1 && r.yMax >= -1 &&
    r.xMin <= UI.screenWidth + 1 && r.yMin <= UI.screenHeight + 1;
```

Once the bubble clears the one-unit margin, the patch [skips both background layers and the text](Source/Layout.cs#L61-L77). In [IB 4.3](https://github.com/Jaxe-Dev/Bubbles/blob/9945a12ca8a82030c89cb725cefd960599d17a41/source/Core/Bubble.cs#L30-L84), each layer has nine pieces. That saves 18 calls to `DrawTexturePart` and one to `GUI.Label` per off-screen bubble that would otherwise be drawn on each repaint. IB still checks fading and Shift-hover first, so expired bubbles can be removed off screen.

# Compatibility

Supports **RimWorld 1.6 and 1.7**. You can safely add or remove the patch mid-save.

### Load Order

Harmony → Interaction Bubbles → Interaction Bubbles Optimized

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
