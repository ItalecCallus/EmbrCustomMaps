using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Muse.Platforms;
using UnityEngine;

namespace EmbrCustomMaps
{
    // Adds a custom district (default "Holiday District") to the lobby tablet's map, holding up to
    // seven custom maps. Nothing in the game's files changes; everything is added at runtime.
    //
    // How the game's level select works (decompiled):
    //  - UITabletMap has a private serialized UITabletMap.DistrictData[] districtData. Each district has a
    //    map object (art + pins), a scroll position, a name and levels (LevelMetadata + UIMapLevelMarker).
    //    UITabletMap.Awake wires every marker; Activate fills the district tab bar.
    //  - LevelMetadata is a ScriptableObject found with Resources.Load<LevelMetadata>(name).
    //  - Starting a job sets UIDataMgr.SceneName = metadata.sceneName and loads that scene by name, which
    //    for a custom map is a scene inside our bundle.
    //  - On-screen text comes from LanguageManager[key].
    internal static class District
    {
        internal const int MaxMaps = 7;

        internal static bool Enabled;
        internal static string Id = "Holiday";
        internal static string DisplayName = "Holiday District";

        // Custom scene -> stock level it borrows portrait, job types, description and audio from.
        internal static readonly List<KeyValuePair<string, string>> Maps = new List<KeyValuePair<string, string>>();
        internal static readonly Dictionary<string, string> MapNames =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        private static readonly Dictionary<string, LevelMetadata> Metadata =
            new Dictionary<string, LevelMetadata>(StringComparer.OrdinalIgnoreCase);

        internal static void Configure(bool enabled, string id, string displayName, string maps, string names)
        {
            Enabled = enabled;
            if (!string.IsNullOrWhiteSpace(id)) Id = id.Trim();
            if (!string.IsNullOrWhiteSpace(displayName)) DisplayName = displayName.Trim();

            foreach (string pair in (maps ?? "").Split(new[] { ',' }))
            {
                string[] parts = pair.Split(new[] { '=' });
                string scene = parts[0].Trim();
                if (scene.Length == 0) continue;
                string stock = parts.Length > 1 ? parts[1].Trim() : "RescueUniform";
                if (Maps.Count >= MaxMaps)
                {
                    Plugin.Log.LogWarning("District: only " + MaxMaps + " maps fit; ignoring '" + scene + "'.");
                    continue;
                }
                Maps.Add(new KeyValuePair<string, string>(scene, stock));
                Plugin.CustomToStock[scene] = stock; // audio and music come from the stock level
            }
            foreach (string pair in (names ?? "").Split(new[] { ',' }))
            {
                string[] parts = pair.Split(new[] { '=' });
                if (parts.Length == 2 && parts[0].Trim().Length > 0) MapNames[parts[0].Trim()] = parts[1].Trim();
            }
        }

        internal static bool IsDistrictMap(string scene)
        {
            return Maps.Any(p => string.Equals(p.Key, scene, StringComparison.OrdinalIgnoreCase));
        }

        // A LevelMetadata for a custom map: a copy of the stock level's (portrait, job types, danger...),
        // renamed and unlocked from the start.
        internal static LevelMetadata GetMetadata(string scene)
        {
            LevelMetadata meta;
            if (Metadata.TryGetValue(scene, out meta) && meta != null) return meta;

            string stock = Maps.First(p => string.Equals(p.Key, scene, StringComparison.OrdinalIgnoreCase)).Value;
            LevelMetadata template = Resources.Load<LevelMetadata>(stock);
            if (template == null)
                Plugin.Log.LogWarning("District: stock level '" + stock + "' not found; '" + scene + "' gets default settings.");
            meta = template != null ? UnityEngine.Object.Instantiate(template) : ScriptableObject.CreateInstance<LevelMetadata>();
            meta.name = scene;
            meta.hideFlags = HideFlags.DontUnloadUnusedAsset;
            meta.sceneName = scene;
            meta.releaseReady = true;
            meta.beatenLevelsRequired = 0;
            meta.levelsPlayedRequired = 0;
            meta.starsToUnlock = 0;
            meta.levelsToBeat = new List<string>();
            meta.levelsToPlay = new List<string>();
            meta.isCampaign = false;
            meta.nextCampaignLevel = null;
            Metadata[scene] = meta;
            return meta;
        }

        internal static string GetText(string key)
        {
            if (key == "s_DistrictData_" + Id) return DisplayName;
            foreach (var map in Maps)
            {
                if (key == "s_LevelData_LevelName_" + map.Key)
                {
                    string name;
                    return MapNames.TryGetValue(map.Key, out name) ? name : map.Key;
                }
                if (key == "s_LevelData_Description_" + map.Key)
                    return LanguageManager.Instance["s_LevelData_Description_" + map.Value];
            }
            return null;
        }

        // Called just before UITabletMap.Awake: append our district so Awake wires its markers like the others.
        internal static void AddToTabletMap(UITabletMap tablet)
        {
            if (!Enabled || Maps.Count == 0) return;
            var field = AccessTools.Field(typeof(UITabletMap), "districtData");
            var districts = (UITabletMap.DistrictData[])field.GetValue(tablet);
            if (districts == null || districts.Length == 0) return;
            if (districts.Any(d => d.districtName == Id)) return;

            // Borrow the art of the district that holds the first map's stock level.
            string firstStock = Maps[0].Value;
            UITabletMap.DistrictData template = districts.FirstOrDefault(d => d.levels != null &&
                d.levels.Any(l => l.metadata != null && l.metadata.sceneName == firstStock)) ?? districts[0];

            Transform templateRoot = template.districtMap.transform;
            GameObject mapObject = UnityEngine.Object.Instantiate(template.districtMap, templateRoot.parent);
            mapObject.name = "District_" + Id;

            // The copy carries the template's level pins and locked pins; remove them.
            foreach (UIMapLevelMarker m in mapObject.GetComponentsInChildren<UIMapLevelMarker>(true))
                UnityEngine.Object.DestroyImmediate(m.gameObject);
            if (template.lockedPins != null)
                foreach (GameObject pin in template.lockedPins)
                {
                    if (pin == null) continue;
                    Transform copy = FindCopy(templateRoot, mapObject.transform, pin.transform);
                    if (copy != null) UnityEngine.Object.DestroyImmediate(copy.gameObject);
                }

            // One pin per custom map, at the positions of the template's pins (slots 1-7).
            var templateMarkers = template.levels.Where(l => l.levelMarker != null).Select(l => l.levelMarker).ToList();
            var levels = new List<UITabletMap.LevelData>();
            for (int i = 0; i < Maps.Count && i < MaxMaps && templateMarkers.Count > 0; i++)
            {
                UIMapLevelMarker source = templateMarkers[i % templateMarkers.Count];
                Transform parent = FindCopy(templateRoot, mapObject.transform, source.transform.parent) ?? source.transform.parent;
                GameObject pinObject = UnityEngine.Object.Instantiate(source.gameObject, parent);
                pinObject.transform.localPosition = source.transform.localPosition;
                pinObject.name = Maps[i].Key;
                levels.Add(new UITabletMap.LevelData
                {
                    metadata = GetMetadata(Maps[i].Key),
                    levelMarker = pinObject.GetComponent<UIMapLevelMarker>()
                });
            }

            mapObject.SetActive(false);
            var district = new UITabletMap.DistrictData
            {
                districtMap = mapObject,
                mapContainerPosition = template.mapContainerPosition,
                districtName = Id,
                levels = levels.ToArray(),
                lockedPins = new GameObject[0]
            };
            field.SetValue(tablet, districts.Concat(new[] { district }).ToArray());
            Plugin.Log.LogInfo("District: added '" + DisplayName + "' with " + levels.Count + " map(s), art from '" +
                               template.districtName + "'.");
        }

        // The object in `copyRoot` at the same path that `original` has under `originalRoot`, or null.
        private static Transform FindCopy(Transform originalRoot, Transform copyRoot, Transform original)
        {
            if (original == originalRoot) return copyRoot;
            var path = new List<string>();
            for (Transform t = original; t != null && t != originalRoot; t = t.parent)
            {
                path.Insert(0, t.name);
                if (t.parent == null) return null; // not under the template district at all
            }
            return copyRoot.Find(string.Join("/", path.ToArray()));
        }
    }

    [HarmonyPatch(typeof(UITabletMap), "Awake")]
    internal static class TabletMapAwakePatch
    {
        private static void Prefix(UITabletMap __instance)
        {
            try { District.AddToTabletMap(__instance); }
            catch (Exception e) { Plugin.Log.LogError("District: adding to the tablet map failed: " + e); }
        }
    }

    [HarmonyPatch(typeof(LevelMetadata), "FindByLevelName")]
    internal static class FindByLevelNamePatch
    {
        private static bool Prefix(string level, ref LevelMetadata __result)
        {
            if (!District.Enabled || level == null || !District.IsDistrictMap(level)) return true;
            __result = District.GetMetadata(level);
            return false;
        }
    }

    [HarmonyPatch]
    internal static class LanguagePatch
    {
        private static System.Reflection.MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(LanguageManager), "get_Item", new[] { typeof(string) });
        }

        private static bool Prefix(string __0, ref string __result)
        {
            if (!District.Enabled || __0 == null) return true;
            string text = District.GetText(__0);
            if (text == null) return true;
            __result = text;
            return false;
        }
    }
}
