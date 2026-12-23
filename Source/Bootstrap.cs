using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using Bubbles.Core;
using HarmonyLib;
using UnityEngine;
using Verse;

[assembly: AssemblyVersion(IBOptimized.Hooks.PatchVersion + ".0")]

namespace IBOptimized;

public sealed class IBOptimizedMod : Mod
{
    public IBOptimizedMod(ModContentPack pack) : base(pack)
    {
#if RW16
        // Mono can initialize IB's texture fields while Harmony compiles Bubble.Draw.
        // Mod constructors run on the loader thread, before queued textures are ready.
        LongEventHandler.ExecuteWhenFinished(Enable);
#else
        Enable();
#endif
    }

    private static void Enable()
    {
        try
        {
#if RW16
            if (!UnityData.IsInMainThread)
                throw new InvalidOperationException("Cannot patch IB drawing off the Unity main thread.");
#endif
            Hooks.Install();
            Log.Message("[IB Optimized] " + Hooks.PatchVersion + " enabled for Interaction Bubbles " + Hooks.IBVersion + ".");
        }
        catch (Exception ex)
        {
            Log.Warning("[IB Optimized] Patch unavailable. " + ex);
        }
    }
}

internal static class Hooks
{
    private const string Owner = "saltgin.interactionbubbles.optimized";
#if RW16
    internal const string PatchVersion = "1.1.2";
    internal const string IBVersion = "4.2.0.0";
#else
    internal const string PatchVersion = "1.1.1";
    internal const string IBVersion = "4.3.0.0";
#endif

    internal static void Install()
    {
        if (typeof(Bubble).Assembly.GetName().Version != new Version(IBVersion))
            throw new NotSupportedException("Expected Bubbles.dll " + IBVersion + ".");
        var harmony = new Harmony(Owner);
        try
        {
            harmony.Patch(AccessTools.Method(typeof(Bubbler), nameof(Bubbler.Draw)),
                prefix: new HarmonyMethod(typeof(Hooks), nameof(ShouldDraw))
                { priority = Priority.Last, after = new[] { "cj.rimtalk.compat.bubbles" } });
            harmony.Patch(AccessTools.Method(typeof(Bubble), nameof(Bubble.Draw)),
                transpiler: new HarmonyMethod(typeof(Layout), nameof(Layout.Patch)));
            harmony.Patch(AccessTools.Method(typeof(Bubbler), "DrawBubble"),
                transpiler: new HarmonyMethod(typeof(Hooks), nameof(LocalSort)));
        }
        catch
        {
            harmony.UnpatchAll(Owner);
            throw;
        }
    }

    private static bool ShouldDraw(Dictionary<Pawn, List<Bubble>> ___Dictionary) =>
        Event.current?.type == EventType.Repaint && ___Dictionary.Count != 0;

    // IB removes entries during iteration. Keep a private snapshot, never sort the live list.
    private static Bubble[] Snapshot(IEnumerable<Bubble> items, Func<Bubble, int> tick)
    {
        if (items is List<Bubble> list)
        {
            int i = 1;
            while (i < list.Count && tick(list[i - 1]) < tick(list[i])) ++i;
            if (i >= list.Count)
            {
                var copy = list.ToArray();
                Array.Reverse(copy);
                return copy;
            }
        }
        // Retain IB's stable ordering for ties and late arrivals.
        return items.OrderByDescending(tick).ToArray();
    }

    private static IEnumerable<CodeInstruction> LocalSort(IEnumerable<CodeInstruction> instructions)
    {
        var il = instructions.ToList();
        Func<IEnumerable<Bubble>, Func<Bubble, int>, IOrderedEnumerable<Bubble>> order = Enumerable.OrderByDescending;
        Func<IEnumerable<Bubble>, Bubble[]> array = Enumerable.ToArray;
        int i = il.FindIndex(c => c.Calls(order.Method));
        if (i >= 0 && i + 1 < il.Count && il[i + 1].Calls(array.Method) && il[i + 1].labels.Count == 0)
        {
            il[i].operand = AccessTools.Method(typeof(Hooks), nameof(Snapshot));
            il[i + 1].opcode = OpCodes.Nop;
            il[i + 1].operand = null;
        }
        return il;
    }
}
