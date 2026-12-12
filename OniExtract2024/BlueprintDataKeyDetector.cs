using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace OniExtract2024
{
    // Works out which Blueprints Expanded (BlueprintsV2) settings keys a building can carry in
    // a blueprint's buildingData, by applying the carrier table in OniExtract2024.Core's
    // BlueprintDataKeys to the BuildingComplete prefab, plus the keys other mods register.
    //
    // Mod keys are discovered the way BlueprintsV2 discovers them (API_Methods.RegisterExtraData):
    // any loaded, non-nested, non-interface type with static Blueprints_GetData(GameObject) and
    // Blueprints_SetData(GameObject, JObject) registers "<AssemblyName>_<TypeName>", or the
    // string its static Blueprints_ID() returns. BlueprintsV2 itself does not have to be loaded.
    // A mod key is listed on every building whose prefab has a component of that type; a type
    // that is not a component has carriers this export cannot see, and is logged once.
    //
    // Everything here reads prefabs and reflects; nothing may throw into the export.
    public static class BlueprintDataKeyDetector
    {
        private sealed class ResolvedCarrier
        {
            public BlueprintDataCarrier Row;
            public Type Type;
        }

        private sealed class ResolvedRuntimeAdded
        {
            public Type Host;
            public Type Added;
            public FieldInfo RequiredField;
        }

        private static List<ResolvedCarrier> carriers;
        private static List<ResolvedRuntimeAdded> runtimeAdded;
        private static List<KeyValuePair<string, Type>> modKeys;
        private static HashSet<string> prefabsWithFacades;

        // Every key that matched this building, before ForExport drops the excluded ones. Null
        // when none survives.
        public static List<string> Detect(GameObject go)
        {
            if (go == null) return null;
            EnsureResolved();
            var matched = new List<string>();
            var added = RuntimeAddedTypes(go);
            foreach (var c in carriers)
            {
                try
                {
                    if (Matches(c, go, added)) matched.Add(c.Row.Key);
                }
                catch (Exception e)
                {
                    Debug.LogWarning("OniExtract: blueprint key " + c.Row.Key + " check failed on " + go.name + ": " + e.Message);
                }
            }
            foreach (var mk in modKeys)
            {
                try
                {
                    if (go.GetComponent(mk.Value) != null) matched.Add(mk.Key);
                }
                catch (Exception e)
                {
                    Debug.LogWarning("OniExtract: blueprint key " + mk.Key + " check failed on " + go.name + ": " + e.Message);
                }
            }
            return BlueprintDataKeys.ForExport(matched);
        }

        // Whether this live building would have a component of the given type: on the prefab, or
        // added at spawn by a RuntimeAdded host. Used by the settings builders for the same rule.
        public static bool HasRuntimeAdded(GameObject go, Type type)
        {
            EnsureResolved();
            return RuntimeAddedTypes(go).Contains(type);
        }

        private static bool Matches(ResolvedCarrier c, GameObject go, HashSet<Type> runtimeAddedTypes)
        {
            switch (c.Row.Kind)
            {
                case CarrierKind.Component:
                case CarrierKind.ModComponentByName:
                {
                    Component comp = FirstComponent(go, c.Type);
                    if (comp == null)
                        return runtimeAddedTypes.Contains(c.Type) && ConditionHoldsOnDefaults(c.Row.Condition);
                    return ConditionHolds(c.Row.Condition, comp, go);
                }
                case CarrierKind.Def:
                    return Defs(go).Any(d => c.Type.IsInstanceOfType(d));
                case CarrierKind.DefWithInstanceImplementing:
                    return Defs(go).Any(d => InstanceTypeOf(d.GetType()) is Type t && c.Type.IsAssignableFrom(t));
                default:
                    return false;
            }
        }

        // The first component that is (or implements) the type, as TryGetComponent<T> would find.
        private static Component FirstComponent(GameObject go, Type type)
        {
            foreach (Component comp in go.GetComponents<Component>())
                if (comp != null && type.IsInstanceOfType(comp)) return comp;
            return null;
        }

        private static bool ConditionHolds(CarrierCondition condition, Component comp, GameObject go)
        {
            switch (condition)
            {
                case CarrierCondition.None:
                    return true;
                case CarrierCondition.TurboModeAvailable:
                    return comp is ITurboModeControl turbo && turbo.IsTurboModeAvailable;
                case CarrierCondition.NotIgnoreBatteryRefillPercent:
                    return comp is EnergyGenerator gen && !gen.ignoreBatteryRefillPercent;
                case CarrierCondition.ProduceHeat:
                    return comp is SpaceHeater heater && heater.produceHeat;
                case CarrierCondition.CopySettingsEnabled:
                    return comp is TreeFilterable tf && tf.copySettingsEnabled;
                case CarrierCondition.CurrentlyUserAssignable:
                    return comp is FlatTagFilterable flat && flat.currentlyUserAssignable;
                case CarrierCondition.ControlEnabled:
                    return comp is AccessControl access && access.controlEnabled;
                case CarrierCondition.HasFacade:
                    return HasFacade(go);
                default:
                    return false;
            }
        }

        // A component added at spawn has its class defaults. The only one today is TreeFilterable,
        // whose copySettingsEnabled defaults to true.
        private static bool ConditionHoldsOnDefaults(CarrierCondition condition)
        {
            return condition == CarrierCondition.None || condition == CarrierCondition.CopySettingsEnabled;
        }

        private static bool HasFacade(GameObject go)
        {
            KPrefabID id = go.GetComponent<KPrefabID>();
            return id != null && prefabsWithFacades.Contains(id.PrefabTag.Name);
        }

        private static IEnumerable<StateMachine.BaseDef> Defs(GameObject go)
        {
            StateMachineController smc = go.GetComponent<StateMachineController>();
            if (smc == null) return Enumerable.Empty<StateMachine.BaseDef>();
            return smc.GetDefs<StateMachine.BaseDef>() ?? new List<StateMachine.BaseDef>();
        }

        // A Def is nested in its state machine, which declares the Instance the game creates for
        // it (AstronautTrainingCenter.Def -> AstronautTrainingCenter.Instance).
        private static Type InstanceTypeOf(Type defType)
        {
            for (Type sm = defType.DeclaringType; sm != null; sm = sm.BaseType)
            {
                Type instance = sm.GetNestedType("Instance", BindingFlags.Public | BindingFlags.NonPublic);
                if (instance != null) return instance;
            }
            return null;
        }

        private static HashSet<Type> RuntimeAddedTypes(GameObject go)
        {
            var result = new HashSet<Type>();
            foreach (var r in runtimeAdded)
            {
                Component host = FirstComponent(go, r.Host);
                if (host == null) continue;
                if (r.RequiredField != null && !(r.RequiredField.GetValue(host) is bool on && on)) continue;
                result.Add(r.Added);
            }
            return result;
        }

        private static void EnsureResolved()
        {
            if (carriers != null) return;
            // Assembly-CSharp. Not typeof(KMonoBehaviour): that is in Assembly-CSharp-firstpass, where
            // none of these types are, and every lookup failed in the first in-game run.
            Assembly game = typeof(Game).Assembly;

            var resolved = new List<ResolvedCarrier>();
            foreach (var row in BlueprintDataKeys.Carriers)
            {
                Type t = row.Kind == CarrierKind.ModComponentByName
                    ? FindModComponentType(row.TypeName)
                    : game.GetType(row.TypeName, false);
                if (t == null)
                {
                    // Expected for the mod rows when that mod is not loaded; for a game row it
                    // means a game update renamed the type and the table needs a look.
                    if (row.Kind != CarrierKind.ModComponentByName)
                        Debug.LogWarning("OniExtract: blueprint key " + row.Key + ": type " + row.TypeName + " not found in Assembly-CSharp");
                    continue;
                }
                resolved.Add(new ResolvedCarrier { Row = row, Type = t });
            }

            var added = new List<ResolvedRuntimeAdded>();
            foreach (var row in BlueprintDataKeys.RuntimeAdded)
            {
                Type host = game.GetType(row.HostTypeName, false);
                Type addedType = game.GetType(row.AddedTypeName, false);
                FieldInfo field = row.RequiredHostBoolField == null || host == null ? null
                    : host.GetField(row.RequiredHostBoolField, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                if (host == null || addedType == null || (row.RequiredHostBoolField != null && field == null))
                {
                    Debug.LogWarning("OniExtract: runtime-added " + row.AddedTypeName + " on " + row.HostTypeName + " not resolvable; skipped");
                    continue;
                }
                added.Add(new ResolvedRuntimeAdded { Host = host, Added = addedType, RequiredField = field });
            }

            var facades = new HashSet<string>(StringComparer.Ordinal);
            try
            {
                foreach (var facade in Db.GetBuildingFacades().resources)
                    if (facade != null && !string.IsNullOrEmpty(facade.PrefabID)) facades.Add(facade.PrefabID);
            }
            catch (Exception e)
            {
                Debug.LogWarning("OniExtract: building facades unreadable, BuildingFacade key omitted: " + e.Message);
            }

            runtimeAdded = added;
            prefabsWithFacades = facades;
            modKeys = DiscoverModKeys(resolved.Select(r => r.Row.Key));
            carriers = resolved;
        }

        // UtilLibs ReflectionHelper.CacheTypeWithName: the first type in load order with that
        // simple name that derives from Component.
        private static Type FindModComponentType(string simpleName)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
                foreach (Type t in LoadableTypes(a))
                    if (t.Name == simpleName && typeof(Component).IsAssignableFrom(t)) return t;
            return null;
        }

        private static List<KeyValuePair<string, Type>> DiscoverModKeys(IEnumerable<string> builtInKeys)
        {
            var result = new List<KeyValuePair<string, Type>>();
            var taken = new HashSet<string>(builtInKeys, StringComparer.Ordinal);
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (a.IsDynamic) continue;
                foreach (Type t in LoadableTypes(a))
                {
                    string key;
                    try
                    {
                        if (t.IsInterface || t.IsNested) continue;
                        if (FindStatic(t, "Blueprints_GetData", "UnityEngine.GameObject") == null) continue;
                        if (FindStatic(t, "Blueprints_SetData", "UnityEngine.GameObject", "Newtonsoft.Json.Linq.JObject") == null) continue;
                        MethodInfo id = FindStatic(t, "Blueprints_ID");
                        string idOverride = id == null ? null : id.Invoke(null, null) as string;
                        key = BlueprintDataKeys.ModKey(a.GetName().Name, t.Name, idOverride);
                    }
                    catch (Exception e)
                    {
                        Debug.LogWarning("OniExtract: could not read blueprint data methods on " + t.FullName + ": " + e.Message);
                        continue;
                    }
                    if (!typeof(Component).IsAssignableFrom(t))
                    {
                        Debug.LogWarning("OniExtract: blueprint key " + key + " is registered by " + t.FullName
                            + ", which is not a component; buildings that carry it cannot be read from prefabs");
                        continue;
                    }
                    if (!taken.Add(key))
                    {
                        Debug.LogWarning("OniExtract: blueprint key " + key + " from " + t.FullName + " is already taken; skipped");
                        continue;
                    }
                    Debug.Log("OniExtract: blueprint key " + key + " registered by mod type " + t.FullName);
                    result.Add(new KeyValuePair<string, Type>(key, t));
                }
            }
            return result;
        }

        // A static method with exactly these parameter types (by full name, so a mod built
        // against its own copy of a library still matches), on the type or a base type, any
        // visibility, as Harmony's AccessTools.Method finds it.
        private static MethodInfo FindStatic(Type type, string name, params string[] parameterTypes)
        {
            const BindingFlags flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            for (Type t = type; t != null; t = t.BaseType)
            {
                foreach (MethodInfo m in t.GetMethods(flags))
                {
                    if (m.Name != name) continue;
                    ParameterInfo[] ps = m.GetParameters();
                    if (ps.Length != parameterTypes.Length) continue;
                    bool same = true;
                    for (int i = 0; i < ps.Length && same; i++)
                        same = ps[i].ParameterType.FullName == parameterTypes[i];
                    if (same) return m;
                }
            }
            return null;
        }

        private static IEnumerable<Type> LoadableTypes(Assembly a)
        {
            try
            {
                return a.GetTypes();
            }
            catch (ReflectionTypeLoadException e)
            {
                return e.Types.Where(t => t != null);
            }
            catch (Exception)
            {
                return Enumerable.Empty<Type>();
            }
        }
    }
}
