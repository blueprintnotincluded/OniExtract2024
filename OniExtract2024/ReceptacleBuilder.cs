using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace OniExtract2024
{
    // What a SingleEntityReceptacle (farm tiles, planters, flower pots, incubators, pedestals)
    // accepts, read from the BuildingComplete prefab: its deposit tags and direction, and the
    // entities its side screen would offer, found by running the game's own filters on every
    // prefab carrying one of those tags. See docs/EXPORT_SCHEMA.md ("Receptacles").
    public static class ReceptacleBuilder
    {
        private static readonly FieldInfo CriteriaField = typeof(SingleEntityReceptacle)
            .GetField("additionalCriteria", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly HashSet<string> LoggedFailures = new HashSet<string>(StringComparer.Ordinal);

        public static OutReceptacle Build(GameObject go)
        {
            var receptacle = go.GetComponent<SingleEntityReceptacle>();
            if (receptacle == null)
                return null;
            var chain = TypeChain(receptacle.GetType()).ToList();
            ReceptacleSpawnRule rule = ReceptacleRules.For(chain);
            var o = new OutReceptacle
            {
                type = receptacle.GetType().Name,
                depositTags = receptacle.possibleDepositObjectTags.Select(t => t.Name).ToList(),
                direction = rule != null && rule.Direction != null ? rule.Direction : receptacle.Direction.ToString(),
                rotatable = go.GetComponent<Rotatable>() != null,
                requiredTag = rule != null ? rule.RequiredTag : null,
                plantedWild = go.GetComponents<Component>().Any(c => c != null && c.GetType().Name == "MakePlantedPlantWild"),
            };
            o.acceptedEntities = Accepted(go, receptacle, o, rule);
            return o;
        }

        // The prefabs the receptacle's side screen lists (ReceptacleSideScreen.Initialize): every
        // prefab with a deposit tag that implements IHasSortOrder and passes IsValidEntity. That
        // test is reproduced here rather than called, because on a prefab its direction test sees
        // no Rotatable (a [MyCmpGet], resolved only on a live object) and the spawn-time rules
        // are missing; the criteria the config added are on the prefab and are called as they are.
        // Undiscovered entities are listed too: the side screen hides those per save. So is content
        // of an installed DLC the current save does not use (Seakomb in a non-Prehistoric colony),
        // as everywhere else in the export: the DLC test is the installed one, not the save's.
        private static List<string> Accepted(GameObject go, SingleEntityReceptacle receptacle, OutReceptacle o,
            ReceptacleSpawnRule rule)
        {
            var criteria = CriteriaField == null ? null : CriteriaField.GetValue(receptacle) as List<Func<GameObject, bool>>;
            if (criteria == null)
                Debug.LogWarning("OniExtract: SingleEntityReceptacle.additionalCriteria not readable; "
                    + go.PrefabID().Name + "'s accepted entities ignore its extra filters.");
            Tag required = rule != null && rule.RequiredTag != null ? new Tag(rule.RequiredTag) : Tag.Invalid;
            var accepted = new HashSet<string>(StringComparer.Ordinal);
            foreach (Tag tag in receptacle.possibleDepositObjectTags)
                foreach (GameObject candidate in Assets.GetPrefabsWithTag(tag))
                {
                    if (candidate == null)
                        continue;
                    KPrefabID kpid = candidate.GetComponent<KPrefabID>();
                    if (kpid == null || accepted.Contains(kpid.PrefabTag.Name))
                        continue;
                    if (!DlcManager.IsCorrectDlcSubscribed(kpid) || candidate.GetComponent<IHasSortOrder>() == null)
                        continue;
                    if (required.IsValid && !kpid.HasTag(required))
                        continue;
                    var entityDirection = candidate.GetComponent<IReceptacleDirection>();
                    if (!ReceptacleRules.DirectionAccepts(o.direction, o.rotatable,
                            entityDirection == null ? null : entityDirection.Direction.ToString()))
                        continue;
                    if (criteria != null && !criteria.All(c => Passes(c, candidate, go)))
                        continue;
                    accepted.Add(kpid.PrefabTag.Name);
                }
            var list = accepted.ToList();
            list.Sort(StringComparer.Ordinal);
            return list;
        }

        private static bool Passes(Func<GameObject, bool> criterion, GameObject candidate, GameObject receptacle)
        {
            try
            {
                return criterion(candidate);
            }
            catch (Exception e)
            {
                string key = receptacle.PrefabID().Name + "/" + criterion.Method.Name;
                if (LoggedFailures.Add(key))
                    Debug.LogWarning("OniExtract: receptacle filter " + key + " threw on a prefab ("
                        + e.Message + "); treating it as rejecting.");
                return false;
            }
        }

        private static IEnumerable<string> TypeChain(Type t)
        {
            for (; t != null && t != typeof(KMonoBehaviour); t = t.BaseType)
                yield return t.Name;
        }
    }
}
