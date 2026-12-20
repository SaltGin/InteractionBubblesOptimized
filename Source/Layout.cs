using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using Bubbles.Core;
using HarmonyLib;
using UnityEngine;
using Verse;
using S = Bubbles.Settings;

namespace IBOptimized;

internal static class Layout
{
    private sealed class State
    {
        internal (string Text, float Scale, float UiScale, int Font, int Width, int X, int Y) Key;
    }

    private static readonly ConditionalWeakTable<Bubble, State> Cache = new();
    private static readonly Func<Bubble, string> TextOf =
        (Func<Bubble, string>)AccessTools.PropertyGetter(typeof(Bubble), "Text").CreateDelegate(typeof(Func<Bubble, string>));

    // ScaleFont already snapped scale to the actual integer font size.
    private static bool Changed(Bubble bubble, float scale)
    {
        var state = Cache.GetOrCreateValue(bubble);
        var key = (TextOf(bubble), scale, Prefs.UIScale, S.FontSize.Value, S.WidthMax.Value,
            S.PaddingX.Value, S.PaddingY.Value);
        if (state.Key == key) return false;
        state.Key = key;
        return true;
    }

    private static bool OnScreen(Rect r) => r.xMax >= -1 && r.yMax >= -1 &&
        r.xMin <= UI.screenWidth + 1 && r.yMin <= UI.screenHeight + 1;

    internal static IEnumerable<CodeInstruction> Patch(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
    {
        var il = instructions.ToList();
        var dimensions = AccessTools.Method(typeof(Bubble), "ScaleDimensions");
        var padding = AccessTools.Method(typeof(Bubble), "ScalePadding");
        int m = il.FindIndex(c => c.Calls(dimensions));
        if (m < 2 || m + 4 >= il.Count || !il[m + 3].Calls(padding) ||
            !il[m - 2].IsLdarg(0) || !il[m - 1].IsLdarg(3) || !il[m + 1].IsLdarg(0) || !il[m + 2].IsLdarg(3) ||
            il.GetRange(m - 2, 6).Any(c => c.labels.Count != 0 || c.blocks.Count != 0))
            throw new InvalidOperationException("Unrecognized IB sizing sequence.");

        // Keep both original calls on misses. Apply the new padding before measuring
        // so the cached dimensions match the settled size, including after zooming.
        il[m].operand = padding;
        il[m + 3].operand = dimensions;
        var ready = generator.DefineLabel();
        il[m + 4].labels.Add(ready);
        il.InsertRange(m - 2, new[] {
            new CodeInstruction(OpCodes.Ldarg_0), new CodeInstruction(OpCodes.Ldarg_3),
            CodeInstruction.Call(typeof(Layout), nameof(Changed)), new CodeInstruction(OpCodes.Brfalse, ready)
        });

        // Use IB's final rectangle only after IB's fade/Shift test and early return.
        var rounded = AccessTools.Method(typeof(GenUI), nameof(GenUI.RoundedCeil));
        var background = AccessTools.Method(typeof(Bubble), "GetBackground");
        int rect = il.FindIndex(c => c.Calls(rounded)) + 1;
        int paint = il.FindIndex(c => c.Calls(background)) - 1;
        if (rect > 0 && paint > rect && il[rect].IsStloc() && il[paint].IsLdarg(2) &&
            il[paint - 1].opcode == OpCodes.Ret && il[paint].blocks.Count == 0)
        {
            var load = CodeInstruction.LoadLocal(il[rect].LocalIndex()).MoveLabelsFrom(il[paint]);
            var visible = generator.DefineLabel();
            il[paint].labels.Add(visible);
            il.InsertRange(paint, new[] {
                load, CodeInstruction.Call(typeof(Layout), nameof(OnScreen)),
                new CodeInstruction(OpCodes.Brtrue, visible),
                new CodeInstruction(OpCodes.Ldc_I4_1), new CodeInstruction(OpCodes.Ret)
            });
        }
        return il;
    }
}
