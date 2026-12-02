using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using HarmonyLib;
using Sandbox.Definitions;
using VRage.Collections;
using VRage.Game;

namespace ProtogenHullView;

/// <summary>
/// A guard for a race in the game's own world loading. While grids load on several threads, each LCD asks for the LCD
/// texture list (MyDefinitionManager.GetLCDTexturesDefinitions), which copies the whole definition table. When something
/// adds a definition on another thread at that moment the copy throws "Collection was modified" and the world fails to
/// load ("ERROR Entity init ... GetLCDTexturesDefinitions", 2026-11-12). This retries the copy a few times instead of
/// failing. It changes nothing else: same list, same definitions, only on this PC.
/// </summary>
internal static class LcdTextureGuard
{
    private static readonly Harmony harmony = new Harmony("ProtogenSystemsDamageControl.LcdTextureGuard");
    private static FieldInfo setField, byIdField;
    private static int saved;

    public static void Apply()
    {
        try
        {
            var target = AccessTools.Method(typeof(MyDefinitionManager), nameof(MyDefinitionManager.GetLCDTexturesDefinitions));
            setField = AccessTools.Field(typeof(MyDefinitionManagerBase), "m_definitions");
            if (target == null || setField == null) { Plugin.Log.Write("LCD texture guard: game method not found, not applied"); return; }
            harmony.Patch(target, finalizer: new HarmonyMethod(typeof(LcdTextureGuard), nameof(Finalizer)));
        }
        catch (Exception e) { Plugin.Log.Write("LCD texture guard not applied: " + e.Message); }
    }

    public static void Remove()
    {
        try { harmony.UnpatchAll(harmony.Id); } catch { }
    }

    private static Exception Finalizer(Exception __exception, MyDefinitionManager __instance, ref ListReader<MyLCDTextureDefinition> __result)
    {
        if (!(__exception is InvalidOperationException)) return __exception;
        for (int i = 0; i < 50; i++)
        {
            try
            {
                __result = new ListReader<MyLCDTextureDefinition>(Copy(__instance));
                if (Interlocked.Increment(ref saved) <= 5)
                    Plugin.Log.Write("LCD texture guard: the game's LCD texture list changed while being read (world loading); read it again (try " + (i + 1) + ")");
                return null;
            }
            catch (InvalidOperationException) { Thread.Sleep(i < 10 ? 0 : 1); }
            catch (Exception e) { Plugin.Log.Throttled("LCD texture guard failed: " + e.Message); break; }
        }
        return __exception;
    }

    private static List<MyLCDTextureDefinition> Copy(MyDefinitionManager mgr)
    {
        var set = setField.GetValue(mgr);
        byIdField ??= AccessTools.Field(set.GetType(), "m_definitionsById");
        var byId = (IDictionary)byIdField.GetValue(set);
        return byId.Values.OfType<MyLCDTextureDefinition>().ToList();
    }
}
