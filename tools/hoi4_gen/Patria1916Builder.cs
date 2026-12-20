using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace DesiaHoi4Gen
{
    static partial class Patria1916Builder
    {
        static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);
        static readonly UTF8Encoding Utf8Bom = new UTF8Encoding(true);

        static readonly HashSet<string> NobrosiaCoreSubs = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Carteia", "Cibalae", "Eporidia", "Venusia", "North Nobrosia",
            "Lusitania", "Puteoli", "Misenum", "Savaria"
        };

        class State1916
        {
            public int Id;
            public string Name;
            public string OwnerTag;
            public string SubName = "";
            public int Manpower;
            public string Category = "rural";
            public int CivFactories, MilFactories, Dockyards;
            public int Steel, Coal, Oil, Rubber, Tungsten, Aluminium, Chromium;
            public int Infra = 2;
            public int AirBase;
            public Dictionary<int, int> NavalBases = new Dictionary<int, int>(); // coastal provId -> level 1..10
            public int VpProvId, VpValue;
            public double MaxCityPop;
            public List<int> Provinces = new List<int>();
            public List<KeyValuePair<int, KeyValuePair<string, int>>> CityVps = new List<KeyValuePair<int, KeyValuePair<string, int>>>(); // provId -> (cityName, vpValue)
            public List<string> ExtraCores = new List<string>();
            public double CenterX, CenterY;
            public bool IsPatria;
            public bool IsCoastal;
        }

        public static void Build(DesiaData data, BuiltMap map, string modDir, string modFileOut, string hoi4Dir, string previewDir)
        {
            Console.WriteLine("Building January 1, 1916 Desia campaign (m=1415 + Wulkow 3-way override) ...");
            string mapDir = Path.Combine(modDir, "map");
            Directory.CreateDirectory(mapDir);

            // 1. Static map metadata files
            WriteStaticMapFiles(mapDir, hoi4Dir);

            // 2. Build states (Patria 1916 by subdivision + 3-way Wulkow split; 3 provisional tags on other continents)
            var states = BuildStates1916(data, map);
            var stateById = new Dictionary<int, State1916>();
            foreach (var st in states) stateById[st.Id] = st;

            // Count summary
            var ownerStates = new Dictionary<string, int>();
            var ownerProvs = new Dictionary<string, int>();
            foreach (var st in states)
            {
                int sc; ownerStates.TryGetValue(st.OwnerTag, out sc); ownerStates[st.OwnerTag] = sc + 1;
                int pc; ownerProvs.TryGetValue(st.OwnerTag, out pc); ownerProvs[st.OwnerTag] = pc + st.Provinces.Count;
            }
            Console.WriteLine("  States created: {0} total", states.Count);
            foreach (var kv in ownerStates)
                Console.WriteLine("    [{0}] {1} states, {2} provinces", kv.Key, kv.Value, ownerProvs[kv.Key]);

            // 3. Collect all 13 tags (6 active Patria + 3 provisional continent + 4 reserved)
            var allTags = new List<CountryRecord>();
            allTags.AddRange(data.Patria1916Countries);
            allTags.AddRange(data.ProvisionalContinentCountries);
            allTags.AddRange(data.Reserved1916Countries);

            // 4. Resolve real capitals & city province IDs
            var capStateByTag = ResolveCapitalStates(states);
            var cityProvByName = FindNamedCityProvinces(map);

            // 5. Allocate period-appropriate industry, resources, and verified city Victory Points!
            AssignIndustryAndResources(states, map, capStateByTag);
            AssignVerifiedCityVps(states, map);

            // 5b. Transfer REAL January 1, 1916 (m <= 1416) DesiaGIS infrastructure, factories, AND all 7 HOI4 1.20 resources!
            string workspaceRoot = Path.GetFullPath(Path.Combine(modDir, "..", ".."));
            var gisInfra = ApplyGis1916Infrastructure(workspaceRoot, map, states, capStateByTag);
            ApplyGis1916Industry(states, map, capStateByTag, gisInfra);
            ApplyGis1916Resources(workspaceRoot, map, states, capStateByTag);

            // 6. Write history/states/
            WriteStates(modDir, states);

            // 7. Write strategic regions (whole-state land, 4-connected sea), supply areas, weatherpositions
            int srCount = WriteRegions(modDir, map, states);

            // 8. Write buildings.txt (ALL HOI4 v1.20 spawn points incl. rocket_site_spawn -> 0 MAP_ERROR!), unitstacks.txt
            WriteBuildingsAndStacks(modDir, map, states);

            // 9. Write real January 1, 1916 DesiaGIS railway network & supply hubs (and capitals worldwide)
            WriteGisRailwaysAndSupplyNodes(mapDir, map, states, capStateByTag, cityProvByName, gisInfra);

            // 10. Write additive country_tags, common/countries, colors.txt, flags, history/countries, OOBs, bookmark, defines, AI areas, events, decisions, on_actions, localisation
            WriteCountriesAndOobs(modDir, allTags, states, map, capStateByTag, cityProvByName);
            WriteCountryColors(modDir, hoi4Dir, allTags);
            WriteBookmarkAndDefines(modDir, hoi4Dir);
            WriteCrisisDecisionsAndEvents(modDir, states, capStateByTag);
            WriteLocalisation(modDir, allTags, states, srCount);

            // 11. Write crisp 1916 Patria & world previews (showing SVW / WRW / WUK 3-way split & DNW/DSW/DSC!)
            if (!string.IsNullOrEmpty(previewDir))
                Write1916Previews(previewDir, map, states, allTags);

            // 12. Write descriptor.mod & outer .mod (verified crash-free replace_path set!)
            string body =
@"version=""0.2.0""
tags={
	""Map""
	""Alternative History""
	""Gameplay""
}
name=""Desia 1916""
supported_version=""1.20.*""
replace_path=""history/states""
replace_path=""history/countries""
replace_path=""history/units""
replace_path=""map/strategicregions""
replace_path=""map/supplyareas""
replace_path=""common/ai_strategy""
replace_path=""common/ai_strategy_plans""
replace_path=""common/ai_areas""
replace_path=""common/ai_faction_theaters""
replace_path=""common/bookmarks""
replace_path=""common/decisions""
replace_path=""common/on_actions""
replace_path=""events""
replace_path=""tests""
";
            File.WriteAllText(Path.Combine(modDir, "descriptor.mod"), body, Utf8NoBom);
            string fwd = modDir.Replace('\\', '/');
            if (fwd.Length >= 2 && fwd[1] == ':') fwd = char.ToUpperInvariant(fwd[0]) + fwd.Substring(1);
            File.WriteAllText(modFileOut, body + "path=\"" + fwd + "\"\n", Utf8NoBom);
        }

        static void WriteStaticMapFiles(string mapDir, string hoi4Dir)
        {
            File.WriteAllText(Path.Combine(mapDir, "default.map"),
@"definitions = ""definition.csv""
provinces = ""provinces.bmp""
positions = ""positions.txt""
terrain = ""terrain.bmp""
rivers = ""rivers.bmp""
heightmap = ""heightmap.bmp""
tree_definition = ""trees.bmp""
continent = ""continent.txt""
adjacency_rules = ""adjacency_rules.txt""
adjacencies = ""adjacencies.csv""
ambient_object = ""ambient_object.txt""
seasons = ""seasons.txt""
tree = { 3 4 7 10 }
", Utf8NoBom);

            File.WriteAllText(Path.Combine(mapDir, "continent.txt"),
@"continents = {
	europe
	north_america
	south_america
	australia
	africa
	asia
	middle_east
}
", Utf8NoBom);

            File.WriteAllText(Path.Combine(mapDir, "positions.txt"), "", Utf8NoBom);
            File.WriteAllText(Path.Combine(mapDir, "adjacency_rules.txt"), "", Utf8NoBom);
            File.WriteAllText(Path.Combine(mapDir, "ambient_object.txt"),
@"type={
	type=""ambient_wind_entity""
	use_animation=no
	always_visible=yes
	object={
		name=""ambient_wind""
		position={
			0 0 0
		}
		rotation={
			0 0 0
		}
	}
}
", Utf8NoBom);

            foreach (string fn in new[] { "colors.txt", "seasons.txt", "cities.txt" })
            {
                string src = Path.Combine(hoi4Dir, "map", fn);
                if (File.Exists(src)) File.Copy(src, Path.Combine(mapDir, fn), true);
            }
        }

        // Clean geographic rule converting West Wulkow & East Wulkow provinces into the 3-way 1916 partition
        // matching the First Wulkowan Civil War wiki:
        //   SVW: Western Wulkow / northern Weitzen corridor (Volkerzen, Görnitz, Nürnberg, Viernheim, Kandern, Ilmenau)
        //   WRW: Eastern Wulkow / northern Vellmar corridor (Weira, Böhrigen, Zeitlarn, Lohr, Vreden, Vahlbruch)
        //   WUK: Substantial contiguous central-southern royal territory (Madfeld, Lüchow, Jeßnitz, Reichenbach,
        //        Bad Karlshafen, Collenberg, Falkenau, Gärtitz, Coesfeld, Colnrade, Vorra, Zemitz)
        static string ClassifyWulkow1916(string subName, double mapCenterX, double mapCenterY)
        {
            double wx = (mapCenterX - BuiltMap.PadX) * BuiltMap.WorldW / BuiltMap.WorldPixW;
            double wy = mapCenterY * BuiltMap.WorldH / BuiltMap.H;
            if (string.Equals(subName, "West Wulkow", StringComparison.OrdinalIgnoreCase))
            {
                // Keep Volkerzen (1669.9, 323.4), Styrum (1661.2, 326.8), Kaiserslautern (1651.0, 329.0) in SVW;
                // give central-south pocket around Madfeld/Lüchow/Jeßnitz/Reichenbach/Collenberg/Aschaffenburg to WUK!
                if (wx >= 1666.0 && wy >= 327.0) return "WUK";
                if (wx >= 1690.0 && wy >= 316.0) return "WUK";
                return "SVW";
            }
            if (string.Equals(subName, "East Wulkow", StringComparison.OrdinalIgnoreCase))
            {
                // Keep Weira (1755.0, 328.9), Lohr (1754.1, 323.4), Zeitlarn (1759.0, 322.8), Vahlbruch (1760.4, 310.9) in WRW;
                // give southern Vellmar (Falkenau, Gärtitz, Colnrade, Vorra, Zemitz) & central bridge to WUK!
                if (wx < 1738.0 && wy >= 318.0) return "WUK";
                if (wy >= 333.0) return "WUK";
                return "WRW";
            }
            return "SVW"; // Treaty of Rusicade (1915): Lusitania, Puteoli, Misenum, and Savaria annexed by SVW
        }

        // Classifies SVW-owned Treaty of Rusicade provinces into the 4 historical regions from the wiki & user map.
        static string ClassifyRusicadeRegion(string subName, double mapCenterX, double mapCenterY)
        {
            if (string.Equals(subName, "Puteoli", StringComparison.OrdinalIgnoreCase)) return "Puteoli";
            if (string.Equals(subName, "Misenum", StringComparison.OrdinalIgnoreCase)) return "Misenum";
            double wx = (mapCenterX - BuiltMap.PadX) * BuiltMap.WorldW / BuiltMap.WorldPixW;
            double wy = mapCenterY * BuiltMap.WorldH / BuiltMap.H;
            if (wx < 1662.0 && wy < 344.2) return "Lusitania";
            if (wx < 1664.0 && wy < 361.0) return "Puteoli";
            if (wx < 1679.2) return "Misenum";
            return "Savaria";
        }

        static List<State1916> BuildStates1916(DesiaData data, BuiltMap map)
        {
            var countryByIdx = new Dictionary<int, CountryRecord>();
            foreach (var c in data.Countries) countryByIdx[c.ColorIndex] = c;
            var subByIdx = new Dictionary<int, SubdivisionRecord>();
            foreach (var s in data.Subdivisions) subByIdx[s.SubIndex] = s;

            var states = new List<State1916>();
            int sid = 1;

            var patriaGroups = new Dictionary<string, List<ProvinceInfo>>();
            var patriaMeta = new Dictionary<string, KeyValuePair<string, string>>(); // key -> (ownerTag, stateName/subName)
            var patriaOrphans = new List<ProvinceInfo>();
            var restProvs = new List<ProvinceInfo>();

            int wukWest = 0, wukEast = 0, svwWest = 0, wrwEast = 0;

            foreach (var p in map.Provinces)
            {
                if (p.IsSea || p.IsLake || p.PixelCount <= 0) continue;
                CountryRecord cr;
                if (countryByIdx.TryGetValue(p.CountryIdx, out cr) && (cr.IsPatria1936 || cr.Tag == "WUK"))
                {
                    if (p.SubIdx > 0)
                    {
                        var sr = subByIdx[p.SubIdx];
                        string ownerTag = cr.Tag;
                        string sName = sr.Name;
                        string key;
                        if (cr.Tag == "WUK")
                        {
                            ownerTag = "WUK";
                            bool isWest = string.Equals(sr.Name, "West Wulkow", StringComparison.OrdinalIgnoreCase);
                            sName = isWest ? "Royal West Wulkow" : "Royal East Wulkow";
                            if (isWest) wukWest++; else wukEast++;
                            key = "WUL|WUK|" + sName;
                        }
                        else if (cr.Tag == "SVW" && string.Equals(sr.Name, "East Wulkow", StringComparison.OrdinalIgnoreCase))
                        {
                            double rwx = (p.CenterX - BuiltMap.PadX) * BuiltMap.WorldW / BuiltMap.WorldPixW;
                            double rwy = p.CenterY * BuiltMap.WorldH / BuiltMap.H;
                            if (rwy >= 342.4 && rwx >= 1662.0 && rwx <= 1696.0)
                            {
                                ownerTag = "SVW";
                                sName = ClassifyRusicadeRegion(sr.Name, p.CenterX, p.CenterY);
                                key = "RUS|SVW|" + sName;
                            }
                            else
                            {
                                ownerTag = "WRW";
                                sName = "East Wulkow";
                                wrwEast++;
                                key = "WUL|WRW|East Wulkow";
                            }
                        }
                        else if (cr.Tag == "SVW" && string.Equals(sr.Name, "West Wulkow", StringComparison.OrdinalIgnoreCase))
                        {
                            double rwx = (p.CenterX - BuiltMap.PadX) * BuiltMap.WorldW / BuiltMap.WorldPixW;
                            double rwy = p.CenterY * BuiltMap.WorldH / BuiltMap.H;
                            if (rwy >= 342.4 && rwx >= 1662.0 && rwx <= 1696.0)
                            {
                                // Treaty of Rusicade (1915): Geslavia, Desavia, Emesa, Zielitz, Vigueria
                                ownerTag = "SVW";
                                sName = ClassifyRusicadeRegion(sr.Name, p.CenterX, p.CenterY);
                                key = "RUS|SVW|" + sName;
                            }
                            else if (rwx >= 1644.0 && rwx < 1664.0 && rwy >= 334.0)
                            {
                                // Treaty of Rusicade (1915): Lusitania (Velzhenium, Bastoria, Harsefelda)
                                ownerTag = "SVW";
                                sName = "Lusitania";
                                key = "RUS|SVW|Lusitania";
                            }
                            else
                            {
                                ownerTag = "SVW";
                                sName = "West Wulkow";
                                svwWest++;
                                key = "WUL|SVW|West Wulkow";
                            }
                        }
                        else if (cr.Tag == "SVW")
                        {
                            // Treaty of Rusicade (1915): classify annexed provinces into Lusitania / Puteoli / Misenum / Savaria
                            ownerTag = "SVW";
                            sName = ClassifyRusicadeRegion(sr.Name, p.CenterX, p.CenterY);
                            key = "RUS|SVW|" + sName;
                        }
                        else
                        {
                            key = "SUB|" + ownerTag + "|" + sr.Name;
                        }
                        List<ProvinceInfo> list;
                        if (!patriaGroups.TryGetValue(key, out list))
                        {
                            list = new List<ProvinceInfo>();
                            patriaGroups[key] = list;
                            patriaMeta[key] = new KeyValuePair<string, string>(ownerTag, sName);
                        }
                        list.Add(p);
                    }
                    else
                    {
                        patriaOrphans.Add(p);
                    }
                }
                else
                {
                    restProvs.Add(p);
                }
            }

            Console.WriteLine("  Wulkow 3-way split (West/East Wulkow -> 3 states): SVW={0} provs (West), WRW={1} provs (East), WUK={2} provs ({3} West + {4} East)",
                svwWest, wrwEast, wukWest + wukEast, wukWest, wukEast);

            // Fold any subIdx==0 Patria fringe into neighboring same-country group
            var provToKey = new Dictionary<int, string>();
            foreach (var kv in patriaGroups)
                foreach (var p in kv.Value) provToKey[p.Id] = kv.Key;
            bool prog = true;
            while (prog && patriaOrphans.Count > 0)
            {
                prog = false;
                for (int i = patriaOrphans.Count - 1; i >= 0; i--)
                {
                    var p = patriaOrphans[i];
                    var cr = countryByIdx[p.CountryIdx];
                    foreach (int nb in p.Neighbors)
                    {
                        string gk;
                        if (provToKey.TryGetValue(nb, out gk) && (patriaMeta[gk].Key == cr.Tag || (cr.Tag == "SVW" && (patriaMeta[gk].Key == "WRW" || patriaMeta[gk].Key == "WUK"))))
                        {
                            patriaGroups[gk].Add(p);
                            provToKey[p.Id] = gk;
                            patriaOrphans.RemoveAt(i);
                            prog = true;
                            break;
                        }
                    }
                }
            }
            foreach (var p in patriaOrphans)
            {
                string best = null; double bestD2 = 1e18;
                foreach (var kv in patriaGroups)
                    foreach (var q in kv.Value)
                    {
                        double dx = p.CenterX - q.CenterX, dy = p.CenterY - q.CenterY;
                        double d2 = dx * dx + dy * dy;
                        if (d2 < bestD2) { bestD2 = d2; best = kv.Key; }
                    }
                if (best != null) patriaGroups[best].Add(p);
            }

            // Guarantee WUK stays 100% 4-connected — if a stray isolated province got separated, attach it to nearest neighbor group
            EnsureWulkowConnected(patriaGroups, patriaMeta, map);

            var pKeys = new List<string>(patriaGroups.Keys);
            pKeys.Sort(StringComparer.Ordinal);
            foreach (var key in pKeys)
            {
                var plist = patriaGroups[key];
                if (plist.Count == 0) continue;
                plist.Sort((a, b) => a.Id.CompareTo(b.Id));
                string ownerTag = patriaMeta[key].Key;
                string sName = patriaMeta[key].Value;
                double sx = 0, sy = 0; int px = 0;
                bool coastal = false;
                int vpPid = 0; double maxCity = 0;
                int pinVp = 0; double pinPop = 0;
                string pinCity = GetPinnedCapitalCity(ownerTag, sName);
                var comp = new List<int>(plist.Count);
                foreach (var p in plist)
                {
                    comp.Add(p.Id);
                    if (p.IsCoastal) coastal = true;
                    sx += p.CenterX * p.PixelCount; sy += p.CenterY * p.PixelCount; px += p.PixelCount;
                    foreach (var c in p.Cities)
                    {
                        if (c.Population > maxCity) { maxCity = c.Population; vpPid = p.Id; }
                        if (pinCity != null && string.Equals(c.Name, pinCity, StringComparison.OrdinalIgnoreCase))
                        {
                            pinVp = p.Id; pinPop = c.Population;
                        }
                    }
                }
                if (pinVp > 0) { vpPid = pinVp; maxCity = Math.Max(maxCity, pinPop); }

                int pop1980 = 0;
                data.StatePop1980.TryGetValue(sName, out pop1980);
                // 1916 scaling ~0.48x 1980 pop (or solid province-count fallback for split Wulkow states)
                int manpower = pop1980 > 0 ? Math.Max(120000, (int)Math.Round(pop1980 * 0.48)) : Math.Max(180000, comp.Count * 110000);
                string cat = manpower >= 3000000 ? "large_city" : (manpower >= 1200000 ? "city" : (manpower >= 450000 ? "town" : "rural"));
                int vpVal = 0;
                if (vpPid > 0)
                {
                    if (pinVp > 0) vpVal = 25;
                    else if (maxCity >= 2000000) vpVal = 20;
                    else if (maxCity >= 1000000) vpVal = 12;
                    else if (maxCity >= 400000) vpVal = 8;
                    else if (maxCity >= 150000) vpVal = 5;
                    else vpVal = 3;
                }

                var st = new State1916
                {
                    Id = sid++,
                    Name = sName,
                    SubName = sName,
                    OwnerTag = ownerTag,
                    Manpower = manpower,
                    Category = cat,
                    VpProvId = vpVal > 0 ? vpPid : 0,
                    VpValue = vpVal,
                    MaxCityPop = maxCity,
                    Provinces = comp,
                    CenterX = px > 0 ? sx / px : 0,
                    CenterY = px > 0 ? sy / px : 0,
                    IsPatria = true,
                    IsCoastal = coastal
                };
                if (NobrosiaCoreSubs.Contains(sName)) st.ExtraCores.Add("NBR");
                if (string.Equals(sName, "Pattenmar", StringComparison.OrdinalIgnoreCase)) st.ExtraCores.Add("PTM");
                if (string.Equals(sName, "Puteoli", StringComparison.OrdinalIgnoreCase)) st.ExtraCores.Add("PUT");
                if (string.Equals(sName, "West Wulkow", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(sName, "East Wulkow", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(sName, "Royal West Wulkow", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(sName, "Royal East Wulkow", StringComparison.OrdinalIgnoreCase))
                {
                    if (ownerTag != "SVW") st.ExtraCores.Add("SVW");
                    if (ownerTag != "WUK") st.ExtraCores.Add("WUK");
                }
                states.Add(st);
            }

            // Exact January 1, 1916 provisional civilian populations for ALL 6 Patrian nations (767,346,000 total!).
            // Subdivide all Patria regions by realistic population + GIS density, and distribute each region's exact total
            // proportionally to its GIS density sum (HLT Minoris incl. Retbavia; Nobrosia Grand Duchy = 5 HLT subs;
            // Volgstedt = alias for Volgistedt; WUK split into Royal West Wulkow & Royal East Wulkow).
            states = SplitLargePatriaStates(states, map, ref sid);
            CleanPatriaSameCountryStateGlitches(states, map);
            AssignAllPatria1916Populations(states, map);
            // Reset sid cleanly to avoid any gap in HOI4 sequential state IDs (1..N)!
            sid = states.Count + 1;

            // Non-Patria continents: keep exact 16x8 grid states, replace GER with 1 provisional tag per continent!
            var buckets = new Dictionary<string, HashSet<int>>();
            foreach (var p in restProvs)
            {
                int gx = Math.Min(15, Math.Max(0, (int)(p.CenterX / BuiltMap.W * 16)));
                int gy = Math.Min(7, Math.Max(0, (int)(p.CenterY / BuiltMap.H * 8)));
                string key = gx + "_" + gy;
                HashSet<int> set;
                if (!buckets.TryGetValue(key, out set)) { set = new HashSet<int>(); buckets[key] = set; }
                set.Add(p.Id);
            }
            var keys = new List<string>(buckets.Keys);
            keys.Sort();
            foreach (var key in keys)
            {
                var set = buckets[key];
                var vis = new HashSet<int>();
                foreach (int start in set)
                {
                    if (!vis.Add(start)) continue;
                    var comp = new List<int>();
                    var q = new Queue<int>();
                    q.Enqueue(start);
                    while (q.Count > 0)
                    {
                        int u = q.Dequeue(); comp.Add(u);
                        foreach (int nb in map.Provinces[u - 1].Neighbors)
                            if (set.Contains(nb) && vis.Add(nb)) q.Enqueue(nb);
                    }
                    comp.Sort();
                    double sx = 0, sy = 0; int px = 0; bool coastal = false;
                    foreach (int pid in comp)
                    {
                        var p = map.Provinces[pid - 1];
                        if (p.IsCoastal) coastal = true;
                        sx += p.CenterX * p.PixelCount; sy += p.CenterY * p.PixelCount; px += p.PixelCount;
                    }
                    double cx = px > 0 ? sx / px : 0, cy = px > 0 ? sy / px : 0;
                    double wx = (cx - BuiltMap.PadX) * BuiltMap.WorldW / BuiltMap.WorldPixW;
                    double wy = cy * BuiltMap.WorldH / BuiltMap.H;
                    string contTag = "DSC";
                    string contName = "Southcentral Territory";
                    if (wx < 1050 && wy < 490) { contTag = "DNW"; contName = "Northwest Territory"; }
                    else if (wx < 650 && wy >= 490) { contTag = "DSW"; contName = "Southwest Territory"; }
                    states.Add(new State1916
                    {
                        Id = sid++,
                        Name = contName,
                        OwnerTag = contTag,
                        Manpower = 850000,
                        Category = "rural",
                        Provinces = comp,
                        CenterX = cx,
                        CenterY = cy,
                        IsPatria = false,
                        IsCoastal = coastal
                    });
                }
            }
            return states;
        }

        static string GetPinnedCapitalCity(string tag, string stateName)
        {
            // Update capStateByTag only affects ResolveCapitalStates (called after BuildStates1916);
            // also update GetPinnedCapitalCity matching cleanly for split states by checking actual city presence!
            if (tag == "HLT" && stateName == "Holtania Minoris") return "Holtana";
            if (tag == "AVT" && stateName == "Avtruska") return "Rheinau";
            if (tag == "AGL" && stateName == "Griesland") return "Eisenfurt";
            if (tag == "SVW" && stateName == "West Wulkow") return "Volkerzen";
            if (tag == "WRW" && stateName == "East Wulkow") return "Weira";
            if (tag == "WUK" && stateName == "Royal West Wulkow") return "Madfeld";
            if (tag == "AVT" && stateName == "Eporidia") return "Pruneta";
            if (tag == "HLT" && stateName == "Dierna") return "Larnatus";
            return null;
        }

        static void EnsureWulkowConnected(Dictionary<string, List<ProvinceInfo>> groups, Dictionary<string, KeyValuePair<string, string>> meta, BuiltMap map)
        {
            string[] wulKeys = { "WUL|SVW|West Wulkow", "WUL|WRW|East Wulkow", "WUL|WUK|Royal West Wulkow", "WUL|WUK|Royal East Wulkow" };
            foreach (var wk in wulKeys)
            {
                List<ProvinceInfo> list;
                if (!groups.TryGetValue(wk, out list) || list.Count <= 1) continue;
                var inSet = new HashSet<int>();
                foreach (var p in list) inSet.Add(p.Id);
                var comps = new List<List<ProvinceInfo>>();
                var vis = new HashSet<int>();
                foreach (var p in list)
                {
                    if (!vis.Add(p.Id)) continue;
                    var comp = new List<ProvinceInfo>();
                    var q = new Queue<int>(); q.Enqueue(p.Id);
                    while (q.Count > 0)
                    {
                        int u = q.Dequeue();
                        comp.Add(map.Provinces[u - 1]);
                        foreach (int nb in map.Provinces[u - 1].Neighbors)
                            if (inSet.Contains(nb) && vis.Add(nb)) q.Enqueue(nb);
                    }
                    comps.Add(comp);
                }
                if (comps.Count <= 1) continue;
                comps.Sort((a, b) => b.Count.CompareTo(a.Count));
                var keep = new List<ProvinceInfo>(comps[0]);
                for (int c = 1; c < comps.Count; c++)
                {
                    foreach (var orphan in comps[c])
                    {
                        string target = null;
                        foreach (int nb in orphan.Neighbors)
                        {
                            foreach (var ok in wulKeys)
                            {
                                if (ok == wk || !groups.ContainsKey(ok)) continue;
                                foreach (var q in groups[ok]) if (q.Id == nb) { target = ok; break; }
                                if (target != null) break;
                            }
                            if (target != null) break;
                        }
                        if (target != null) groups[target].Add(orphan);
                        else keep.Add(orphan);
                    }
                }
                groups[wk] = keep;
            }
        }

        // Exact January 1, 1916 populations for ALL 6 Patrian nations (sum = 767,346,000 exact!)
        static readonly Dictionary<string, Dictionary<string, long>> Patria1916RegionPop = new Dictionary<string, Dictionary<string, long>>(StringComparer.OrdinalIgnoreCase)
        {
            { "HLT", new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase) {
                { "Bicina", 3220000 }, { "Bordia", 21500000 }, { "Caspacia", 9070000 },
                { "Doptia", 17690000 }, { "Dragotesca", 2130000 }, { "Florestia", 8160000 },
                { "Heldesca", 6770000 }, { "Holtania Minoris", 87100000 }, { "Ledora", 4140000 },
                { "Lespevia", 33850000 }, { "Livdia", 25110000 }, { "Mastacava", 1710000 },
                { "Nobrosia (Grand Duchy)", 9793200 }, { "Nusavia", 5780000 }, { "Pardosia", 2280000 },
                { "Pavia", 23100000 }, { "Polobocia", 1580000 }, { "Prapia", 5320000 },
                { "Puntia", 1480000 }, { "Rogovia", 39500000 }, { "Rudina", 10770000 },
                { "Rumtaria", 1790000 }, { "Santonia", 5190000 }, { "Scania", 1050000 },
                { "Talpusca", 550000 }, { "Trutesca", 18650000 }, { "Vanatoria", 6160000 },
                { "Vascia", 5260000 }, { "Vladonvia", 6630000 },
            }},
            { "AGL", new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase) {
                { "Almstadt", 3682000 }, { "Billerbeck", 2530000 }, { "Breckerfeld", 1885000 },
                { "Emlern", 18208000 }, { "Emmsburren", 6998000 }, { "Griesland", 43817000 },
                { "Großenbrück", 1130000 }, { "Leipolt", 20755000 }, { "Lengenfeld", 10065000 },
                { "Liechtenau", 4751000 }, { "Osterburg", 24094000 }, { "Rhuden", 1505000 },
                { "Sukow", 3836000 }, { "Sulbeck", 1043000 }, { "Volgstedt", 14689000 },
                { "Walbeck", 8928000 }, { "Weyher", 18542000 },
            }},
            { "AVT", new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase) {
                { "Avtruska", 66235000 }, { "Aubheim", 4910000 }, { "Geismar", 3776000 },
                { "Grünreuth", 23069000 }, { "Seßlach", 3299000 }, { "Stühnow", 2147000 },
                { "Kohenstadt", 9400000 }, { "Luttenbeck", 18632000 }, { "Pattenmar", 9507000 },
                { "North Nobrosia", 6049000 }, { "Carteia", 2809000 }, { "Cibalae", 895000 },
                { "Eporidia", 2082000 }, { "Venusia", 529000 },
            }},
            { "SVW", new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase) {
                { "West Wulkow", 25962000 }, { "Lusitania", 518000 }, { "Misenum", 1850000 },
                { "Puteoli", 1371000 }, { "Savaria", 4729000 },
            }},
            { "WRW", new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase) {
                { "East Wulkow", 15185000 },
            }},
            { "WUK", new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase) {
                { "Royal West Wulkow", 9595000 }, { "Royal East Wulkow", 8799000 },
            }},
        };

        // Density-driven HOI4 state counts across ALL 6 Patria nations (compact, realistic HOI4 states!)
        static readonly Dictionary<string, int> PatriaTargetStateCount = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            // HLT (86 states)
            { "Holtania Minoris", 12 }, { "Rogovia", 8 }, { "Lespevia", 6 }, { "Livdia", 5 },
            { "Pavia", 5 }, { "Bordia", 4 }, { "Trutesca", 4 }, { "Doptia", 4 },
            { "Rudina", 3 }, { "Caspacia", 3 }, { "Florestia", 2 }, { "Heldesca", 2 },
            { "Vladonvia", 2 }, { "Vanatoria", 2 }, { "Nusavia", 2 }, { "Prapia", 2 },
            { "Vascia", 2 }, { "Santonia", 2 }, { "Ledora", 1 }, { "Bicina", 1 },
            { "Pardosia", 1 }, { "Dragotesca", 1 }, { "Rumtaria", 1 }, { "Mastacava", 1 },
            { "Polobocia", 1 }, { "Puntia", 1 }, { "Retbavia", 1 }, { "Scania", 1 },
            { "Talpusca", 1 }, { "Dierna", 1 }, { "Corcyra", 1 }, { "Suretela", 1 },
            { "Veneria", 1 }, { "Pautalia", 1 },
            // AGL (43 states)
            { "Griesland", 7 }, { "Osterburg", 5 }, { "Leipolt", 4 }, { "Weyher", 4 },
            { "Emlern", 4 }, { "Volgstedt", 3 }, { "Lengenfeld", 3 }, { "Walbeck", 2 },
            { "Emmsburren", 2 }, { "Liechtenau", 2 }, { "Sukow", 1 }, { "Almstadt", 1 },
            { "Billerbeck", 1 }, { "Breckerfeld", 1 }, { "Rhuden", 1 }, { "Großenbrück", 1 },
            { "Sulbeck", 1 },
            // AVT (33 states)
            { "Avtruska", 10 }, { "Grünreuth", 5 }, { "Luttenbeck", 4 }, { "Pattenmar", 2 },
            { "Kohenstadt", 2 }, { "North Nobrosia", 2 }, { "Aubheim", 1 }, { "Geismar", 1 },
            { "Seßlach", 1 }, { "Carteia", 1 }, { "Stühnow", 1 }, { "Eporidia", 1 },
            { "Cibalae", 1 }, { "Venusia", 1 },
            // SVW (10), WRW (4), WUK (4)
            { "West Wulkow", 6 }, { "Savaria", 1 }, { "Misenum", 1 }, { "Puteoli", 1 }, { "Lusitania", 1 },
            { "East Wulkow", 4 },
            { "Royal West Wulkow", 2 }, { "Royal East Wulkow", 2 },
        };

        static readonly HashSet<string> GrandDuchyNobrosiaSubs = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Veneria", "Dierna", "Suretela", "Pautalia", "Corcyra"
        };

        static string GetPatriaMemberKey(string ownerTag, string subName)
        {
            if (ownerTag == "HLT")
            {
                if (GrandDuchyNobrosiaSubs.Contains(subName)) return "Nobrosia (Grand Duchy)";
                if (string.Equals(subName, "Retbavia", StringComparison.OrdinalIgnoreCase)) return "Holtania Minoris";
            }
            if (string.Equals(subName, "Volgistedt", StringComparison.OrdinalIgnoreCase)) return "Volgstedt";
            return subName;
        }

        static void AssignAllPatria1916Populations(List<State1916> states, BuiltMap map)
        {
            var byTagMember = new Dictionary<string, Dictionary<string, List<State1916>>>(StringComparer.OrdinalIgnoreCase);
            foreach (var st in states)
            {
                if (!st.IsPatria) continue;
                Dictionary<string, List<State1916>> mMap;
                if (!byTagMember.TryGetValue(st.OwnerTag, out mMap))
                {
                    mMap = new Dictionary<string, List<State1916>>(StringComparer.OrdinalIgnoreCase);
                    byTagMember[st.OwnerTag] = mMap;
                }
                string mk = GetPatriaMemberKey(st.OwnerTag, st.SubName);
                List<State1916> list;
                if (!mMap.TryGetValue(mk, out list)) { list = new List<State1916>(); mMap[mk] = list; }
                list.Add(st);
            }

            long patriaTotal = 0;
            Console.WriteLine("  Assigning exact January 1, 1916 populations across ALL 6 Patrian nations (density-weighted):");
            foreach (string tag in new[] { "HLT", "AGL", "AVT", "SVW", "WRW", "WUK" })
            {
                Dictionary<string, long> targets;
                Dictionary<string, List<State1916>> mMap;
                if (!Patria1916RegionPop.TryGetValue(tag, out targets) || !byTagMember.TryGetValue(tag, out mMap)) continue;
                long natTotal = 0, natExpected = 0;
                int natStates = 0;
                bool allExact = true;
                var sortedKeys = new List<string>(targets.Keys);
                sortedKeys.Sort(StringComparer.OrdinalIgnoreCase);
                foreach (string mk in sortedKeys)
                {
                    long target = targets[mk];
                    natExpected += target;
                    List<State1916> list;
                    if (!mMap.TryGetValue(mk, out list) || list.Count == 0)
                    {
                        Console.WriteLine("    [WARN] [{0}] No states matched region: {1}", tag, mk);
                        allExact = false;
                        continue;
                    }
                    double totalW = 0;
                    var weights = new double[list.Count];
                    int bestIdx = 0;
                    for (int i = 0; i < list.Count; i++)
                    {
                        double w = 0; int px = 0;
                        foreach (int pid in list[i].Provinces)
                        {
                            var p = map.Provinces[pid - 1];
                            w += p.DensitySum; px += p.PixelCount;
                        }
                        if (w <= 0) w = Math.Max(1, px);
                        weights[i] = w; totalW += w;
                        if (w > weights[bestIdx]) bestIdx = i;
                    }
                    long allocated = 0;
                    for (int i = 0; i < list.Count; i++)
                    {
                        int mp = (int)Math.Round(target * (weights[i] / totalW));
                        list[i].Manpower = mp;
                        allocated += mp;
                    }
                    list[bestIdx].Manpower += (int)(target - allocated);

                    long check = 0;
                    foreach (var st in list)
                    {
                        check += st.Manpower;
                        int px = 0;
                        foreach (int pid in st.Provinces) px += map.Provinces[pid - 1].PixelCount;
                        double pplPerPx = px > 0 ? st.Manpower / (double)px : 0;
                        if (st.Manpower >= 12000000 && pplPerPx >= 4000) st.Category = "megalopolis";
                        else if (st.Manpower >= 7000000 && pplPerPx >= 2500) st.Category = "metropolis";
                        else if ((st.Manpower >= 4500000 && pplPerPx >= 1000) || pplPerPx >= 2200) st.Category = "large_city";
                        else if ((st.Manpower >= 2500000 && pplPerPx >= 550) || pplPerPx >= 1150) st.Category = "city";
                        else if ((st.Manpower >= 1500000 && pplPerPx >= 320) || pplPerPx >= 650) st.Category = "large_town";
                        else if ((st.Manpower >= 800000 && pplPerPx >= 180) || pplPerPx >= 350) st.Category = "town";
                        else if (pplPerPx >= 100) st.Category = "rural";
                        else if (pplPerPx >= 40) st.Category = "pastoral";
                        else st.Category = "wasteland";
                    }
                    if (check != target) allExact = false;
                    natTotal += check;
                    natStates += list.Count;
                }
                patriaTotal += natTotal;
                Console.WriteLine("    [{0}] states={1,2}  pop={2,11:N0} / {3,11:N0}  exact={4}", tag, natStates, natTotal, natExpected, allExact && natTotal == natExpected);
            }
            Console.WriteLine("  TOTAL PATRIA 1916 POPULATION = {0:N0}", patriaTotal);
        }

        static List<State1916> SplitLargePatriaStates(List<State1916> states, BuiltMap map, ref int sid)
        {
            const int MaxProvsPerState = 26;
            const int TargetProvs = 18;
            var outList = new List<State1916>();
            int splitCount = 0;

            foreach (var stIter in states)
            {
                var st = stIter;
                int k;
                if (!st.IsPatria)
                {
                    outList.Add(st);
                    continue;
                }
                // Heldesca: carve detached offshore island group (Ascura + western islet Nartida)
                // into its own dedicated island state, then split mainland Heldesca into 2 coastal states.
                var heldescaMainlandOverride = false;
                if (string.Equals(st.SubName, "Heldesca", StringComparison.OrdinalIgnoreCase))
                {
                    var islandProvs = new List<int>();
                    var mainlandProvs = new List<int>();
                    foreach (int pid in st.Provinces)
                    {
                        if (map.Provinces[pid - 1].CenterY < 555.0) islandProvs.Add(pid);
                        else mainlandProvs.Add(pid);
                    }
                    if (islandProvs.Count >= 4 && mainlandProvs.Count >= 8)
                    {
                        islandProvs.Sort();
                        double isx = 0, isy = 0; int ipx = 0; bool icoast = false;
                        int ivp = islandProvs[0]; double imax = -1;
                        foreach (int pid in islandProvs)
                        {
                            var p = map.Provinces[pid - 1];
                            if (p.IsCoastal) icoast = true;
                            isx += p.CenterX * p.PixelCount; isy += p.CenterY * p.PixelCount; ipx += p.PixelCount;
                            foreach (var c in p.Cities)
                            {
                                if (string.Equals(c.Name, "Ascura", StringComparison.OrdinalIgnoreCase))
                                { ivp = pid; imax = 1e12; }
                                else if (imax < 1e11 && c.Population > imax && !c.NameStatus.StartsWith("Proposed — generated", StringComparison.OrdinalIgnoreCase))
                                { ivp = pid; imax = c.Population; }
                            }
                        }
                        if (imax >= 1e11) imax = 364000;
                        outList.Add(new State1916
                        {
                            Id = sid++,
                            Name = "Ascura",
                            SubName = st.SubName,
                            OwnerTag = st.OwnerTag,
                            Manpower = Math.Max(80000, (int)Math.Round(st.Manpower * 0.22)),
                            Category = "town",
                            VpProvId = ivp,
                            VpValue = 8,
                            MaxCityPop = imax > 0 ? imax : 0,
                            Provinces = islandProvs,
                            ExtraCores = new List<string>(st.ExtraCores),
                            CenterX = ipx > 0 ? isx / ipx : 0,
                            CenterY = ipx > 0 ? isy / ipx : 0,
                            IsPatria = true,
                            IsCoastal = icoast
                        });
                        st = new State1916
                        {
                            Id = st.Id,
                            Name = st.Name,
                            SubName = st.SubName,
                            OwnerTag = st.OwnerTag,
                            Manpower = st.Manpower,
                            Category = st.Category,
                            VpProvId = 0,
                            VpValue = st.VpValue,
                            MaxCityPop = st.MaxCityPop,
                            Provinces = mainlandProvs,
                            ExtraCores = new List<string>(st.ExtraCores),
                            CenterX = st.CenterX,
                            CenterY = st.CenterY,
                            IsPatria = true,
                            IsCoastal = true
                        };
                        heldescaMainlandOverride = true;
                        // Pick largest mainland verified city as mainland anchor VP
                        double mMax = -1;
                        foreach (int pid in mainlandProvs)
                            foreach (var c in map.Provinces[pid - 1].Cities)
                                if (c.Population > mMax && !c.NameStatus.StartsWith("Proposed — generated", StringComparison.OrdinalIgnoreCase))
                                { mMax = c.Population; st.VpProvId = pid; }
                    }
                }
                string mk = string.Equals(st.SubName, "Volgistedt", StringComparison.OrdinalIgnoreCase) ? "Volgstedt" : st.SubName;
                if (heldescaMainlandOverride)
                {
                    k = 2;
                }
                else if (PatriaTargetStateCount.TryGetValue(mk, out k))
                {
                    k = Math.Min(k, Math.Max(1, st.Provinces.Count / 4));
                    if (k <= 1) { outList.Add(st); continue; }
                }
                else
                {
                    if (st.Provinces.Count <= MaxProvsPerState) { outList.Add(st); continue; }
                    k = Math.Max(2, (int)Math.Round(st.Provinces.Count / (double)TargetProvs));
                }
                var inSt = new HashSet<int>(st.Provinces);

                // Density- & city-anchored farthest-point seeding: keep state hubs in populated valleys/metros
                // instead of dropping seeds on uninhabited high mountain ridges!
                var seeds = new List<int>(k);
                int firstSeed = st.VpProvId > 0 && inSt.Contains(st.VpProvId) ? st.VpProvId : st.Provinces[0];
                seeds.Add(firstSeed);
                while (seeds.Count < k)
                {
                    int bestP = -1; double bestScore = -1;
                    foreach (int pid in st.Provinces)
                    {
                        if (seeds.Contains(pid)) continue;
                        var p = map.Provinces[pid - 1];
                        double minD = 1e9;
                        foreach (int sp in seeds)
                        {
                            var q = map.Provinces[sp - 1];
                            double dx = p.CenterX - q.CenterX, dy = p.CenterY - q.CenterY;
                            double d = Math.Sqrt(dx * dx + dy * dy);
                            if (d < minD) minD = d;
                        }
                        double avgDens = p.DensitySum > 0 ? p.DensitySum / Math.Max(1, p.PixelCount) : 0.0;
                        double densW = Math.Pow(Math.Log(1.0 + avgDens), 1.35);
                        if (densW < 0.25) densW = 0.25;
                        double cityBonus = 1.0;
                        foreach (var c in p.Cities)
                        {
                            if (!c.NameStatus.StartsWith("Proposed — generated", StringComparison.OrdinalIgnoreCase) && c.Population >= 100000)
                            { cityBonus = 1.5; break; }
                        }
                        double mtnPenalty = (p.Terrain == "mountain" && avgDens < 120.0) ? 0.2 : 1.0;
                        double score = minD * (0.25 + 0.75 * densW) * cityBonus * mtnPenalty;
                        if (score > bestScore) { bestScore = score; bestP = pid; }
                    }
                    if (bestP < 0) break;
                    seeds.Add(bestP);
                }

                // Population- & area-weighted Lloyd k-means clustering (keeps centers anchored in populated valleys!)
                var owner = new Dictionary<int, int>();
                var cx = new double[seeds.Count];
                var cy = new double[seeds.Count];
                for (int i = 0; i < seeds.Count; i++)
                {
                    var sp = map.Provinces[seeds[i] - 1];
                    cx[i] = sp.CenterX; cy[i] = sp.CenterY;
                }
                for (int iter = 0; iter < 10; iter++)
                {
                    bool changed = false;
                    var sx = new double[seeds.Count];
                    var sy = new double[seeds.Count];
                    var sw = new double[seeds.Count];
                    foreach (int pid in st.Provinces)
                    {
                        var p = map.Provinces[pid - 1];
                        int bestG = 0; double bestD2 = 1e18;
                        for (int g = 0; g < seeds.Count; g++)
                        {
                            double dx = p.CenterX - cx[g], dy = p.CenterY - cy[g];
                            double d2 = dx * dx + dy * dy;
                            if (d2 < bestD2) { bestD2 = d2; bestG = g; }
                        }
                        int oldG;
                        if (!owner.TryGetValue(pid, out oldG) || oldG != bestG) { owner[pid] = bestG; changed = true; }
                        double avgDens = p.DensitySum > 0 ? p.DensitySum / Math.Max(1, p.PixelCount) : 0.0;
                        double dFac = Math.Min(4.0, Math.Log(1.0 + avgDens) / 2.2);
                        double wt = Math.Max(1.0, p.PixelCount * (0.25 + 0.75 * dFac));
                        sx[bestG] += p.CenterX * wt;
                        sy[bestG] += p.CenterY * wt;
                        sw[bestG] += wt;
                    }
                    for (int g = 0; g < seeds.Count; g++)
                    {
                        if (sw[g] > 0) { cx[g] = sx[g] / sw[g]; cy[g] = sy[g] / sw[g]; }
                    }
                    if (!changed) break;
                }
                // 2. Snap each Lloyd center to its nearest province inside this region, then run
                //    Geography-Aware Multi-Source Dijkstra Expansion so state borders naturally follow
                //    major RIVERS and MOUNTAIN RIDGES (eliminating artificial square/triangle cuts!).
                var seedProv = new int[seeds.Count];
                var usedSeed = new HashSet<int>();
                for (int g = 0; g < seeds.Count; g++)
                {
                    int bestP = seeds[g]; double bestD2 = 1e18;
                    foreach (int pid in st.Provinces)
                    {
                        if (usedSeed.Contains(pid)) continue;
                        var p = map.Provinces[pid - 1];
                        double dx = p.CenterX - cx[g], dy = p.CenterY - cy[g];
                        double d2 = dx * dx + dy * dy;
                        if (d2 < bestD2) { bestD2 = d2; bestP = pid; }
                    }
                    seedProv[g] = bestP;
                    usedSeed.Add(bestP);
                }
                owner.Clear();
                var bestCost = new Dictionary<int, double>();
                var pq = new SortedSet<KeyValuePair<double, long>>(Comparer<KeyValuePair<double, long>>.Create((a, b) =>
                {
                    int c = a.Key.CompareTo(b.Key);
                    return c != 0 ? c : a.Value.CompareTo(b.Value);
                }));
                long seq = 0;
                var entryInfo = new Dictionary<long, KeyValuePair<int, int>>(); // seq -> (pid, grp)
                for (int g = 0; g < seeds.Count; g++)
                {
                    int sp = seedProv[g];
                    bestCost[sp] = 0.0;
                    long id = seq++;
                    entryInfo[id] = new KeyValuePair<int, int>(sp, g);
                    pq.Add(new KeyValuePair<double, long>(0.0, id));
                }
                while (pq.Count > 0)
                {
                    var minItem = pq.Min;
                    pq.Remove(minItem);
                    var info = entryInfo[minItem.Value];
                    int u = info.Key, grp = info.Value;
                    if (owner.ContainsKey(u)) continue;
                    owner[u] = grp;
                    var up = map.Provinces[u - 1];
                    double uCost = minItem.Key;
                    foreach (int nb in up.Neighbors)
                    {
                        if (!inSt.Contains(nb) || owner.ContainsKey(nb)) continue;
                        var vp = map.Provinces[nb - 1];
                        double dx = vp.CenterX - up.CenterX, dy = vp.CenterY - up.CenterY;
                        double step = Math.Sqrt(dx * dx + dy * dy);
                        // Major river border barrier -> strongly encourages state lines to snap onto rivers!
                        int bl = 0, rl = 0;
                        up.BorderLen.TryGetValue(nb, out bl);
                        up.RiverBorderLen.TryGetValue(nb, out rl);
                        double rFrac = bl > 0 ? rl / (double)bl : 0.0;
                        if (rFrac >= 0.18) step *= (1.0 + 4.5 * rFrac);
                        // Gentle mountain ridge barrier (AvgElev is in METERS, NOT 0..255!) so borders
                        // respect major divides without trapping seeds inside pure mountain ridges!
                        double ed = Math.Abs(vp.AvgElev - up.AvgElev);
                        if (ed >= 250.0) step *= Math.Min(2.1, 1.0 + (ed - 250.0) / 900.0);
                        // Gentle compactness pull toward cluster center (keeps states cohesive, prevents snakes!)
                        double cdx = vp.CenterX - cx[grp], cdy = vp.CenterY - cy[grp];
                        double pull = 0.18 * Math.Sqrt(cdx * cdx + cdy * cdy);
                        double nCost = uCost + step + pull * 0.25;
                        double prevC;
                        if (!bestCost.TryGetValue(nb, out prevC) || nCost < prevC)
                        {
                            bestCost[nb] = nCost;
                            long id = seq++;
                            entryInfo[id] = new KeyValuePair<int, int>(nb, grp);
                            pq.Add(new KeyValuePair<double, long>(nCost, id));
                        }
                    }
                }
                // Any unreachable island inside this state stays with its nearest geographic seed group
                foreach (int pid in st.Provinces)
                {
                    if (owner.ContainsKey(pid)) continue;
                    var p = map.Provinces[pid - 1];
                    int bg = 0; double bd2 = 1e18;
                    for (int g = 0; g < seeds.Count; g++)
                    {
                        double dx = p.CenterX - cx[g], dy = p.CenterY - cy[g];
                        if (dx * dx + dy * dy < bd2) { bd2 = dx * dx + dy * dy; bg = g; }
                    }
                    owner[pid] = bg;
                }

                // Enforce strict 4-connected contiguity per cluster (merge any detached island into neighbor cluster sharing longest open border)
                for (int g = 0; g < seeds.Count; g++)
                {
                    var gProvs = new List<int>();
                    foreach (int pid in st.Provinces) if (owner[pid] == g) gProvs.Add(pid);
                    if (gProvs.Count == 0) continue;
                    var gSet = new HashSet<int>(gProvs);
                    var vis = new HashSet<int>();
                    var comps = new List<List<int>>();
                    foreach (int start in gProvs)
                    {
                        if (!vis.Add(start)) continue;
                        var comp = new List<int>();
                        var cq = new Queue<int>(); cq.Enqueue(start);
                        while (cq.Count > 0)
                        {
                            int u = cq.Dequeue(); comp.Add(u);
                            foreach (int nb in map.Provinces[u - 1].Neighbors)
                                if (gSet.Contains(nb) && vis.Add(nb)) cq.Enqueue(nb);
                        }
                        comps.Add(comp);
                    }
                    if (comps.Count <= 1) continue;
                    comps.Sort((a, b) => b.Count.CompareTo(a.Count));
                    for (int c = 1; c < comps.Count; c++)
                    {
                        var vote = new Dictionary<int, double>();
                        foreach (int pid in comps[c])
                        {
                            var up = map.Provinces[pid - 1];
                            foreach (int nb in up.Neighbors)
                            {
                                int ng;
                                if (inSt.Contains(nb) && owner.TryGetValue(nb, out ng) && ng != g)
                                {
                                    int bl = 1, rl = 0;
                                    up.BorderLen.TryGetValue(nb, out bl);
                                    up.RiverBorderLen.TryGetValue(nb, out rl);
                                    double w = Math.Max(0.2, bl - 0.85 * rl);
                                    double cur; vote.TryGetValue(ng, out cur); vote[ng] = cur + w;
                                }
                            }
                        }
                        if (vote.Count == 0) continue;
                        int bestNg = g; double bestV = -1;
                        foreach (var kv in vote) if (kv.Value > bestV) { bestV = kv.Value; bestNg = kv.Key; }
                        foreach (int pid in comps[c]) owner[pid] = bestNg;
                    }
                }
                // 3-pass geography-aware sliver & protruding-triangle smoother:
                // Flip any province whose open (non-river) land border is dominated (>=60%) by a neighbor cluster!
                for (int spass = 0; spass < 3; spass++)
                {
                    var flips = new List<KeyValuePair<int, int>>();
                    foreach (int pid in st.Provinces)
                    {
                        int curG = owner[pid];
                        var up = map.Provinces[pid - 1];
                        double totW = 0;
                        var vote = new Dictionary<int, double>();
                        foreach (int nb in up.Neighbors)
                        {
                            if (!inSt.Contains(nb)) continue;
                            int bl = 1, rl = 0;
                            up.BorderLen.TryGetValue(nb, out bl);
                            up.RiverBorderLen.TryGetValue(nb, out rl);
                            double w = Math.Max(0.15, bl - 0.82 * rl);
                            totW += w;
                            int ng = owner[nb];
                            double vc; vote.TryGetValue(ng, out vc); vote[ng] = vc + w;
                        }
                        if (totW <= 0) continue;
                        int bestNg = curG; double bestV = 0;
                        foreach (var kv in vote) if (kv.Key != curG && kv.Value > bestV) { bestV = kv.Value; bestNg = kv.Key; }
                        if (bestNg != curG && bestV >= totW * 0.60)
                            flips.Add(new KeyValuePair<int, int>(pid, bestNg));
                    }
                    foreach (var fl in flips) owner[fl.Key] = fl.Value;
                }
                // Any unreachable island inside this state stays with group 0
                foreach (int pid in st.Provinces) if (!owner.ContainsKey(pid)) owner[pid] = 0;

                var groups = new List<int>[seeds.Count];
                for (int i = 0; i < seeds.Count; i++) groups[i] = new List<int>();
                foreach (int pid in st.Provinces) groups[owner[pid]].Add(pid);

                // Merge any barren / tiny / mountain-only splinter cluster into its best adjacent neighbor cluster
                // in the same region so NO state is just uninhabited mountains or an empty wilderness pocket!
                double totalRegionDens = 0;
                foreach (int pid in st.Provinces) totalRegionDens += map.Provinces[pid - 1].DensitySum;
                long exactRegionPop = st.Manpower;
                Dictionary<string, long> rPopDict;
                if (Patria1916RegionPop.TryGetValue(st.OwnerTag, out rPopDict))
                {
                    long ep;
                    if (rPopDict.TryGetValue(GetPatriaMemberKey(st.OwnerTag, st.SubName), out ep))
                        exactRegionPop = ep;
                }
                bool mergedAny = true;
                while (mergedAny)
                {
                    mergedAny = false;
                    int liveCount = 0;
                    for (int g = 0; g < groups.Length; g++) if (groups[g].Count > 0) liveCount++;
                    if (liveCount <= 1) break;
                    for (int g = 0; g < groups.Length; g++)
                    {
                        var glist = groups[g];
                        if (glist.Count == 0) continue;
                        double cDens = 0; int cPx = 0, cMtnPx = 0;
                        foreach (int pid in glist)
                        {
                            var p = map.Provinces[pid - 1];
                            cDens += p.DensitySum; cPx += p.PixelCount;
                            if (p.Terrain == "mountain") cMtnPx += p.PixelCount;
                        }
                        double projPop = totalRegionDens > 0 ? exactRegionPop * (cDens / totalRegionDens) : exactRegionPop * (glist.Count / (double)st.Provinces.Count);
                        double mtnFrac = cPx > 0 ? cMtnPx / (double)cPx : 0;
                        bool isBad = glist.Count <= 3 || projPop < 150000 || (mtnFrac >= 0.72 && projPop < 1000000);
                        if (!isBad) continue;

                        var vote = new Dictionary<int, double>();
                        foreach (int pid in glist)
                        {
                            var up = map.Provinces[pid - 1];
                            foreach (int nb in up.Neighbors)
                            {
                                int ng;
                                if (inSt.Contains(nb) && owner.TryGetValue(nb, out ng) && ng != g && groups[ng].Count > 0)
                                {
                                    int bl = 1, rl = 0;
                                    up.BorderLen.TryGetValue(nb, out bl);
                                    up.RiverBorderLen.TryGetValue(nb, out rl);
                                    double w = Math.Max(0.25, bl - 0.75 * rl);
                                    double cur; vote.TryGetValue(ng, out cur); vote[ng] = cur + w;
                                }
                            }
                        }
                        int bestNg = -1; double bestV = -1;
                        foreach (var kv in vote) if (kv.Value > bestV) { bestV = kv.Value; bestNg = kv.Key; }
                        // Fallback for detached nearshore islets (e.g., Caesadunum south of Caesarea Sancta):
                        // merge into the nearest live cluster by Euclidean distance!
                        if (bestNg < 0)
                        {
                            double gx = 0, gy = 0; int gp = 0;
                            foreach (int pid in glist) { var p = map.Provinces[pid - 1]; gx += p.CenterX * p.PixelCount; gy += p.CenterY * p.PixelCount; gp += p.PixelCount; }
                            if (gp > 0) { gx /= gp; gy /= gp; }
                            double bestD2 = 1e18;
                            for (int ng = 0; ng < groups.Length; ng++)
                            {
                                if (ng == g || groups[ng].Count == 0) continue;
                                double nx = 0, ny = 0; int np = 0;
                                foreach (int pid in groups[ng]) { var p = map.Provinces[pid - 1]; nx += p.CenterX * p.PixelCount; ny += p.CenterY * p.PixelCount; np += p.PixelCount; }
                                if (np == 0) continue;
                                double dx = gx - nx / np, dy = gy - ny / np;
                                double d2 = dx * dx + dy * dy;
                                if (d2 < bestD2) { bestD2 = d2; bestNg = ng; }
                            }
                        }
                        if (bestNg >= 0)
                        {
                            foreach (int pid in glist) { owner[pid] = bestNg; groups[bestNg].Add(pid); }
                            glist.Clear();
                            mergedAny = true;
                            break;
                        }
                    }
                }

                var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (int g = 0; g < groups.Length; g++)
                {
                    var glist = groups[g];
                    if (glist.Count == 0) continue;
                    glist.Sort();
                    double sx = 0, sy = 0; int px = 0; bool coastal = false;
                    string bestCityName = null; double bestCityPop = -1; int bestCityPid = 0;
                    string genCityName = null; double genCityPop = -1; int genCityPid = 0;
                    bool hasPinned = false;
                    string pinCity = GetPinnedCapitalCity(st.OwnerTag, st.SubName);
                    foreach (int pid in glist)
                    {
                        var p = map.Provinces[pid - 1];
                        if (p.IsCoastal) coastal = true;
                        sx += p.CenterX * p.PixelCount; sy += p.CenterY * p.PixelCount; px += p.PixelCount;
                        foreach (var c in p.Cities)
                        {
                            if (pinCity != null && string.Equals(c.Name, pinCity, StringComparison.OrdinalIgnoreCase))
                            {
                                bestCityName = c.Name; bestCityPop = c.Population; bestCityPid = pid; hasPinned = true;
                            }
                            else if (!hasPinned && c.Population > bestCityPop && !c.NameStatus.StartsWith("Proposed — generated", StringComparison.OrdinalIgnoreCase))
                            {
                                bestCityName = c.Name; bestCityPop = c.Population; bestCityPid = pid;
                            }
                            else if (!hasPinned && c.Population > genCityPop)
                            {
                                genCityName = c.Name; genCityPop = c.Population; genCityPid = pid;
                            }
                        }
                    }
                    // Name split region after its largest verified city (keep original sub name for the capital/pinned chunk!)
                    string rname;
                    if (hasPinned) rname = st.SubName;
                    else if (!string.IsNullOrEmpty(bestCityName) && usedNames.Add(bestCityName)) rname = bestCityName;
                    else if (!string.IsNullOrEmpty(genCityName) && usedNames.Add(genCityName)) { rname = genCityName; if (bestCityPid == 0) { bestCityPid = genCityPid; bestCityPop = genCityPop; } }
                    else rname = st.SubName + " " + (g + 1);
                    usedNames.Add(rname);

                    double frac = glist.Count / (double)st.Provinces.Count;
                    int mp = Math.Max(80000, (int)Math.Round(st.Manpower * frac));
                    string cat = mp >= 2500000 ? "large_city" : (mp >= 900000 ? "city" : (mp >= 380000 ? "town" : "rural"));

                    var nst = new State1916
                    {
                        Id = sid++,
                        Name = rname,
                        SubName = st.SubName,
                        OwnerTag = st.OwnerTag,
                        Manpower = mp,
                        Category = cat,
                        VpProvId = bestCityPid > 0 ? bestCityPid : glist[0],
                        VpValue = hasPinned ? 25 : (bestCityPop >= 1000000 ? 12 : (bestCityPop >= 350000 ? 8 : 3)),
                        MaxCityPop = bestCityPop > 0 ? bestCityPop : 0,
                        Provinces = glist,
                        ExtraCores = new List<string>(st.ExtraCores),
                        CenterX = px > 0 ? sx / px : 0,
                        CenterY = px > 0 ? sy / px : 0,
                        IsPatria = true,
                        IsCoastal = coastal
                    };
                    outList.Add(nst);
                }
                splitCount++;
            }
            // Re-number state IDs cleanly 1..N
            for (int i = 0; i < outList.Count; i++) outList[i].Id = i + 1;
            Console.WriteLine("  Split {0} large Patria states (>{1} provs) -> {2} total states", splitCount, MaxProvsPerState, outList.Count);
            return outList;
        }

        // Eliminates ALL same-country disconnected land exclaves (e.g., a stray 1-province piece stranded across
        // a neighbor state border) and smooths extreme 1-province pimples (>=65% bordered by one sibling state
        // in the same subdivision). Never alters international borders or protected historical cores!
        static void CleanPatriaSameCountryStateGlitches(List<State1916> states, BuiltMap map)
        {
            var provState = new Dictionary<int, State1916>();
            foreach (var st in states)
                if (st.IsPatria)
                    foreach (int pid in st.Provinces) provState[pid] = st;

            int movedExclaves = 0, movedPimples = 0;

            // Pass 1: True disconnected land exclaves (smaller component touches another state of the same owner by land)
            bool changed = true;
            int guard = 0;
            while (changed && guard++ < 6)
            {
                changed = false;
                foreach (var st in states)
                {
                    if (!st.IsPatria || st.Provinces.Count <= 1) continue;
                    var inSt = new HashSet<int>(st.Provinces);
                    var vis = new HashSet<int>();
                    var comps = new List<List<int>>();
                    foreach (int start in st.Provinces)
                    {
                        if (!vis.Add(start)) continue;
                        var comp = new List<int>();
                        var q = new Queue<int>(); q.Enqueue(start);
                        while (q.Count > 0)
                        {
                            int u = q.Dequeue(); comp.Add(u);
                            foreach (int nb in map.Provinces[u - 1].Neighbors)
                                if (inSt.Contains(nb) && vis.Add(nb)) q.Enqueue(nb);
                        }
                        comps.Add(comp);
                    }
                    if (comps.Count <= 1) continue;
                    comps.Sort((a, b) =>
                    {
                        int pa = 0, pb = 0;
                        foreach (int pid in a) pa += map.Provinces[pid - 1].PixelCount;
                        foreach (int pid in b) pb += map.Provinces[pid - 1].PixelCount;
                        return pb.CompareTo(pa);
                    });
                    for (int c = 1; c < comps.Count; c++)
                    {
                        var vote = new Dictionary<State1916, int>();
                        foreach (int pid in comps[c])
                        {
                            var up = map.Provinces[pid - 1];
                            foreach (int nb in up.Neighbors)
                            {
                                State1916 nst;
                                if (!provState.TryGetValue(nb, out nst) || nst == st) continue;
                                if (nst.OwnerTag != st.OwnerTag) continue;
                                int bl = 0; up.BorderLen.TryGetValue(nb, out bl);
                                if (bl <= 0) bl = 1;
                                int cur; vote.TryGetValue(nst, out cur); vote[nst] = cur + bl;
                            }
                        }
                        if (vote.Count == 0) continue; // True ocean island — leave untouched!
                        State1916 best = null; int bestBl = -1;
                        foreach (var kv in vote) if (kv.Value > bestBl) { bestBl = kv.Value; best = kv.Key; }
                        if (best == null) continue;
                        foreach (int pid in comps[c])
                        {
                            st.Provinces.Remove(pid);
                            best.Provinces.Add(pid);
                            provState[pid] = best;
                            if (st.VpProvId == pid) st.VpProvId = comps[0][0];
                            movedExclaves++;
                        }
                        best.Provinces.Sort();
                        Console.WriteLine("  [exclave-fix] Moved {0} prov(s) [{1}] from {2} {3}({4}) -> {5}({6}) (bl={7})",
                            comps[c].Count, string.Join(",", comps[c]), st.OwnerTag, st.Name, st.Id, best.Name, best.Id, bestBl);
                        changed = true;
                    }
                }
            }

            // Pass 2: Extreme 1-province pimples (>=65% of land border shared with ONE sibling state in same OwnerTag & SubName)
            for (int iter = 0; iter < 3; iter++)
            {
                var moves = new List<Tuple<int, State1916, State1916, double>>();
                foreach (var st in states)
                {
                    if (!st.IsPatria || st.Provinces.Count <= 3) continue;
                    foreach (int pid in st.Provinces)
                    {
                        if (pid == st.VpProvId) continue;
                        var up = map.Provinces[pid - 1];
                        int totBl = 0, ownBl = 0;
                        var bySt = new Dictionary<State1916, int>();
                        foreach (int nb in up.Neighbors)
                        {
                            State1916 nst;
                            if (!provState.TryGetValue(nb, out nst)) continue;
                            int bl = 0; up.BorderLen.TryGetValue(nb, out bl);
                            if (bl <= 0) bl = 1;
                            totBl += bl;
                            if (nst == st) ownBl += bl;
                            else { int cur; bySt.TryGetValue(nst, out cur); bySt[nst] = cur + bl; }
                        }
                        if (totBl <= 0 || ownBl <= 0) continue;
                        State1916 best = null; int bestBl = 0;
                        foreach (var kv in bySt) if (kv.Value > bestBl) { bestBl = kv.Value; best = kv.Key; }
                        if (best == null) continue;
                        if (best.OwnerTag != st.OwnerTag) continue;
                        if (!string.Equals(best.SubName, st.SubName, StringComparison.OrdinalIgnoreCase)) continue;
                        if (bestBl >= totBl * 0.65)
                            moves.Add(Tuple.Create(pid, st, best, bestBl / (double)totBl));
                    }
                }
                if (moves.Count == 0) break;
                // Apply moves sequentially only if source stays contiguous!
                foreach (var mv in moves)
                {
                    int pid = mv.Item1; var from = mv.Item2; var to = mv.Item3;
                    if (!from.Provinces.Contains(pid) || from.Provinces.Count <= 3) continue;
                    from.Provinces.Remove(pid);
                    // Quick contiguity guard
                    var inF = new HashSet<int>(from.Provinces);
                    var vis = new HashSet<int>();
                    var q = new Queue<int>(); q.Enqueue(from.Provinces[0]); vis.Add(from.Provinces[0]);
                    while (q.Count > 0)
                    {
                        int u = q.Dequeue();
                        foreach (int nb in map.Provinces[u - 1].Neighbors)
                            if (inF.Contains(nb) && vis.Add(nb)) q.Enqueue(nb);
                    }
                    if (vis.Count != from.Provinces.Count) { from.Provinces.Add(pid); continue; }
                    to.Provinces.Add(pid);
                    to.Provinces.Sort();
                    provState[pid] = to;
                    movedPimples++;
                    Console.WriteLine("  [pimple-fix] Moved prov {0} ({1:P0} bordered) from {2} {3}({4}) -> {5}({6})",
                        pid, mv.Item4, from.OwnerTag, from.Name, from.Id, to.Name, to.Id);
                }
            }
            if (movedExclaves > 0 || movedPimples > 0)
                Console.WriteLine("  Cleaned Patria state glitches: exclaves={0}, pimples={1}", movedExclaves, movedPimples);
        }

        static void AssignVerifiedCityVps(List<State1916> states, BuiltMap map)
        {
            // Give EVERY verified major Patria city (pop >= 200k, plus pinned capitals) its own VP & exact map label!
            // At most 1 VP per province (largest verified city wins). Deduplicate exact duplicate names within the same country.
            int vpTotal = 0;
            var usedPerTag = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (var st in states)
            {
                st.CityVps.Clear();
                if (!st.IsPatria)
                {
                    if (st.VpProvId > 0 && st.VpValue > 0)
                        st.CityVps.Add(new KeyValuePair<int, KeyValuePair<string, int>>(st.VpProvId, new KeyValuePair<string, int>(st.Name, st.VpValue)));
                    continue;
                }
                HashSet<string> used;
                if (!usedPerTag.TryGetValue(st.OwnerTag, out used)) { used = new HashSet<string>(StringComparer.OrdinalIgnoreCase); usedPerTag[st.OwnerTag] = used; }

                string pinCity = GetPinnedCapitalCity(st.OwnerTag, st.SubName);
                foreach (int pid in st.Provinces)
                {
                    var p = map.Provinces[pid - 1];
                    if (p.Cities.Count == 0) continue;
                    CityRecord best = null;
                    bool isPin = false;
                    foreach (var c in p.Cities)
                    {
                        if (pinCity != null && string.Equals(c.Name, pinCity, StringComparison.OrdinalIgnoreCase))
                        {
                            best = c; isPin = true; break;
                        }
                        if (c.NameStatus.StartsWith("Proposed — generated", StringComparison.OrdinalIgnoreCase) && c.Population < 500000) continue;
                        if (best == null || c.Population > best.Population) best = c;
                    }
                    if (best == null) continue;
                    if (!isPin && best.Population < 200000 && pid != st.VpProvId) continue;
                    if (!isPin && used.Contains(best.Name)) continue;

                    int vp = isPin ? 25 :
                             best.Population >= 3000000 ? 20 :
                             best.Population >= 1000000 ? 12 :
                             best.Population >= 450000 ? 8 :
                             best.Population >= 200000 ? 5 : 3;
                    st.CityVps.Add(new KeyValuePair<int, KeyValuePair<string, int>>(pid, new KeyValuePair<string, int>(best.Name, vp)));
                    used.Add(best.Name);
                    vpTotal++;
                    if (isPin) { st.VpProvId = pid; st.VpValue = vp; }
                }
                // Guarantee every capital/VP state has at least its primary VP recorded
                if (st.CityVps.Count == 0 && st.VpProvId > 0)
                {
                    st.CityVps.Add(new KeyValuePair<int, KeyValuePair<string, int>>(st.VpProvId, new KeyValuePair<string, int>(st.Name, Math.Max(3, st.VpValue))));
                    vpTotal++;
                }
            }
            // Pass 2: Guarantee EVERY major Patria city (pop >= 1,000,000, e.g. Palatina Colidoria, Novaria, Böhrigen,
            // Lautow, Turicum) appears on the map! If a second >=1M city shares a Voronoi province with a larger VP,
            // place it on the closest adjacent province in the same country that doesn't already hold a >=1M city.
            var provToState = new Dictionary<int, State1916>();
            var vpByProv = new Dictionary<int, KeyValuePair<string, int>>();
            var vpStateByProv = new Dictionary<int, State1916>();
            foreach (var st in states)
            {
                if (!st.IsPatria) continue;
                foreach (int pid in st.Provinces) provToState[pid] = st;
                foreach (var kv in st.CityVps) { vpByProv[kv.Key] = kv.Value; vpStateByProv[kv.Key] = st; }
            }
            var megaPlaced = 0;
            var allMega = new List<KeyValuePair<int, CityRecord>>();
            foreach (var st in states)
            {
                if (!st.IsPatria) continue;
                foreach (int pid in st.Provinces)
                {
                    var p = map.Provinces[pid - 1];
                    foreach (var c in p.Cities)
                    {
                        if (c.Population < 1000000) continue;
                        if (c.NameStatus.StartsWith("Proposed — generated", StringComparison.OrdinalIgnoreCase)) continue;
                        allMega.Add(new KeyValuePair<int, CityRecord>(pid, c));
                    }
                }
            }
            allMega.Sort((a, b) => b.Value.Population.CompareTo(a.Value.Population));
            foreach (var mc in allMega)
            {
                int srcPid = mc.Key;
                var city = mc.Value;
                State1916 srcSt;
                if (!provToState.TryGetValue(srcPid, out srcSt)) continue;
                HashSet<string> used;
                if (!usedPerTag.TryGetValue(srcSt.OwnerTag, out used)) { used = new HashSet<string>(StringComparer.OrdinalIgnoreCase); usedPerTag[srcSt.OwnerTag] = used; }
                if (used.Contains(city.Name)) continue;

                // BFS up to 2 hops within the same country for an unoccupied province (or one holding a <1M minor city)
                int targetPid = 0;
                var srcProv = map.Provinces[srcPid - 1];
                var q = new Queue<int>();
                var dist = new Dictionary<int, int>();
                q.Enqueue(srcPid); dist[srcPid] = 0;
                double bestDist2 = 1e18;
                while (q.Count > 0)
                {
                    int u = q.Dequeue();
                    int d = dist[u];
                    if (d >= 2) continue;
                    foreach (int nb in map.Provinces[u - 1].Neighbors)
                    {
                        if (dist.ContainsKey(nb)) continue;
                        State1916 nbSt;
                        if (!provToState.TryGetValue(nb, out nbSt) || nbSt.OwnerTag != srcSt.OwnerTag) continue;
                        dist[nb] = d + 1;
                        q.Enqueue(nb);
                        // Free if no VP yet, or existing VP value < 12 (i.e. < 1M city, not a pinned capital/metro)
                        KeyValuePair<string, int> curVp;
                        bool canTake = !vpByProv.TryGetValue(nb, out curVp) || curVp.Value < 12;
                        if (!canTake) continue;
                        var np = map.Provinces[nb - 1];
                        double dx = np.CenterX - (BuiltMap.PadX + city.X / BuiltMap.WorldW * BuiltMap.WorldPixW);
                        double dy = np.CenterY - (city.Y / BuiltMap.WorldH * BuiltMap.H);
                        double d2 = dx * dx + dy * dy;
                        if (d2 < bestDist2) { bestDist2 = d2; targetPid = nb; }
                    }
                }
                if (targetPid <= 0) continue;
                var tgtSt = provToState[targetPid];
                int vpVal = city.Population >= 3000000 ? 20 : 12;
                // Remove replaced minor VP if present
                KeyValuePair<string, int> oldVp;
                if (vpByProv.TryGetValue(targetPid, out oldVp))
                {
                    tgtSt.CityVps.RemoveAll(k => k.Key == targetPid);
                    used.Remove(oldVp.Key);
                    vpTotal--;
                }
                tgtSt.CityVps.Add(new KeyValuePair<int, KeyValuePair<string, int>>(targetPid, new KeyValuePair<string, int>(city.Name, vpVal)));
                vpByProv[targetPid] = new KeyValuePair<string, int>(city.Name, vpVal);
                used.Add(city.Name);
                vpTotal++;
                megaPlaced++;
            }
            if (megaPlaced > 0) Console.WriteLine("  Surfaced {0} additional >=1M metro Victory Points on adjacent provinces", megaPlaced);
            Console.WriteLine("  Assigned {0} verified city Victory Points across Patria", vpTotal);
        }

        static Dictionary<string, State1916> ResolveCapitalStates(List<State1916> states)
        {
            var want = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                { "HLT", "Holtania Minoris" }, // Holtana
                { "AVT", "Avtruska" },         // Rheinau
                { "AGL", "Griesland" },        // Eisenfurt
                { "SVW", "West Wulkow" },      // Volkerzen
                { "WRW", "East Wulkow" },      // Weira
                { "WUK", "Royal West Wulkow" } // Madfeld
            };
            var caps = new Dictionary<string, State1916>(StringComparer.OrdinalIgnoreCase);
            // First prefer exact SubName match containing the pinned capital city (handles split states accurately!)
            foreach (var st in states)
            {
                string wn;
                if (want.TryGetValue(st.OwnerTag, out wn) &&
                    (string.Equals(st.Name, wn, StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(st.SubName, wn, StringComparison.OrdinalIgnoreCase)))
                {
                    if (!caps.ContainsKey(st.OwnerTag) || st.MaxCityPop > caps[st.OwnerTag].MaxCityPop)
                        caps[st.OwnerTag] = st;
                }
            }
            // Fallback (DNW, DSW, DSC, or any unmatched): largest state by province count
            foreach (var st in states)
            {
                if (!caps.ContainsKey(st.OwnerTag) || (!want.ContainsKey(st.OwnerTag) && st.Provinces.Count > caps[st.OwnerTag].Provinces.Count))
                    caps[st.OwnerTag] = st;
            }
            // Give non-Patria capitals a small VP so they read cleanly on map
            foreach (var kv in caps)
            {
                var st = kv.Value;
                if (st.VpProvId == 0 && st.Provinces.Count > 0) { st.VpProvId = st.Provinces[0]; st.VpValue = 10; }
            }
            return caps;
        }

        static Dictionary<string, int> FindNamedCityProvinces(BuiltMap map)
        {
            var res = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var bestPop = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in map.Provinces)
            {
                if (p.IsSea || p.IsLake) continue;
                foreach (var c in p.Cities)
                {
                    double bp;
                    if (!bestPop.TryGetValue(c.Name, out bp) || c.Population > bp)
                    {
                        bestPop[c.Name] = c.Population;
                        res[c.Name] = p.Id;
                    }
                }
            }
            return res;
        }

        static void AssignIndustryAndResources(List<State1916> states, BuiltMap map, Dictionary<string, State1916> caps)
        {
            // Aggregate real mineral districts & procedural biome resources from provinces into states
            foreach (var st in states)
            {
                foreach (int pid in st.Provinces)
                {
                    var p = map.Provinces[pid - 1];
                    st.Steel += p.Steel;
                    st.Oil += p.Oil;
                    st.Rubber += p.Rubber;
                    st.Tungsten += p.Tungsten;
                    st.Aluminium += p.Aluminium;
                    st.Chromium += p.Chromium;
                }
                if (st.IsPatria)
                {
                    // Ensure solid baseline economy for the 1916 Patria campaign
                    bool isCap = caps.ContainsKey(st.OwnerTag) && caps[st.OwnerTag].Id == st.Id;
                    if (isCap)
                    {
                        st.Infra = 4;
                        st.CivFactories = st.OwnerTag == "HLT" || st.OwnerTag == "AVT" || st.OwnerTag == "AGL" ? 5 : 3;
                        st.MilFactories = st.OwnerTag == "HLT" || st.OwnerTag == "AVT" || st.OwnerTag == "AGL" ? 4 : 3;
                        if (st.IsCoastal) st.Dockyards = 2;
                        // No arbitrary capital resource minimums — ApplyGis1916Resources uses real GIS data!
                    }
                    else if (st.Category == "large_city" || st.Category == "city")
                    {
                        st.Infra = 3;
                        st.CivFactories = 2;
                        st.MilFactories = 1;
                        if (st.IsCoastal && st.Id % 3 == 0) st.Dockyards = 1;
                    }
                    else if (st.Category == "town")
                    {
                        st.Infra = 2;
                        st.CivFactories = 1;
                    }
                    else
                    {
                        st.Infra = 2;
                        if (st.Id % 4 == 0) st.CivFactories = 1;
                    }
                }
                else
                {
                    bool isCap = caps.ContainsKey(st.OwnerTag) && caps[st.OwnerTag].Id == st.Id;
                    st.Infra = isCap ? 3 : 1;
                    if (isCap) { st.CivFactories = 3; st.MilFactories = 2; st.Steel = Math.Max(st.Steel, 10); }
                    else if (st.Id % 9 == 0) st.CivFactories = 1;
                }
                // Upgrade state category if factories exceed slots
                int fsum = st.CivFactories + st.MilFactories + st.Dockyards;
                if (fsum >= 9) st.Category = "megalopolis";
                else if (fsum >= 6 && (st.Category == "rural" || st.Category == "town")) st.Category = "large_city";
                else if (fsum >= 4 && st.Category == "rural") st.Category = "city";
                else if (fsum >= 2 && st.Category == "rural") st.Category = "town";
            }
        }

        static void WriteStates(string modDir, List<State1916> states)
        {
            string stDir = Path.Combine(modDir, "history", "states");
            Directory.CreateDirectory(stDir);
            foreach (var st in states)
            {
                var sb = new StringBuilder();
                sb.AppendLine("state={");
                sb.AppendFormat("\tid={0}\n", st.Id);
                sb.AppendFormat("\tname=\"STATE_{0}\"\n", st.Id);
                sb.AppendFormat("\tmanpower = {0}\n", st.Manpower);
                sb.AppendFormat("\tstate_category = {0}\n", st.Category);
                if (st.Steel + st.Coal + st.Oil + st.Rubber + st.Tungsten + st.Aluminium + st.Chromium > 0)
                {
                    sb.AppendLine("\tresources={");
                    if (st.Steel > 0) sb.AppendFormat("\t\tsteel={0}\n", st.Steel);
                    if (st.Coal > 0) sb.AppendFormat("\t\tcoal={0}\n", st.Coal);
                    if (st.Oil > 0) sb.AppendFormat("\t\toil={0}\n", st.Oil);
                    if (st.Rubber > 0) sb.AppendFormat("\t\trubber={0}\n", st.Rubber);
                    if (st.Tungsten > 0) sb.AppendFormat("\t\ttungsten={0}\n", st.Tungsten);
                    if (st.Aluminium > 0) sb.AppendFormat("\t\taluminium={0}\n", st.Aluminium);
                    if (st.Chromium > 0) sb.AppendFormat("\t\tchromium={0}\n", st.Chromium);
                    sb.AppendLine("\t}");
                }
                sb.AppendLine("\thistory={");
                sb.AppendFormat("\t\towner = {0}\n", st.OwnerTag);
                sb.AppendFormat("\t\tadd_core_of = {0}\n", st.OwnerTag);
                foreach (var ec in st.ExtraCores) sb.AppendFormat("\t\tadd_core_of = {0}\n", ec);
                if (st.CityVps.Count > 0)
                {
                    foreach (var vp in st.CityVps)
                        sb.AppendFormat("\t\tvictory_points = {{ {0} {1} }}\n", vp.Key, vp.Value.Value);
                }
                else if (st.VpProvId > 0 && st.VpValue > 0)
                    sb.AppendFormat("\t\tvictory_points = {{ {0} {1} }}\n", st.VpProvId, st.VpValue);
                sb.AppendLine("\t\tbuildings = {");
                sb.AppendFormat("\t\t\tinfrastructure = {0}\n", st.Infra);
                if (st.AirBase > 0) sb.AppendFormat("\t\t\tair_base = {0}\n", st.AirBase);
                if (st.CivFactories > 0) sb.AppendFormat("\t\t\tindustrial_complex = {0}\n", st.CivFactories);
                if (st.MilFactories > 0) sb.AppendFormat("\t\t\tarms_factory = {0}\n", st.MilFactories);
                if (st.Dockyards > 0) sb.AppendFormat("\t\t\tdockyard = {0}\n", st.Dockyards);
                if (st.NavalBases.Count > 0)
                {
                    var nbKeys = new List<int>(st.NavalBases.Keys);
                    nbKeys.Sort();
                    foreach (int pid in nbKeys)
                    {
                        sb.AppendFormat("\t\t\t{0} = {{\n", pid);
                        sb.AppendFormat("\t\t\t\tnaval_base = {0}\n", st.NavalBases[pid]);
                        sb.AppendLine("\t\t\t}");
                    }
                }
                sb.AppendLine("\t\t}");
                sb.AppendLine("\t}");
                sb.Append("\tprovinces={ ");
                foreach (int pid in st.Provinces) sb.Append(pid).Append(' ');
                sb.AppendLine("}");
                sb.AppendLine("\tlocal_supplies=0.0");
                sb.AppendLine("}");
                string safe = GeoData.MakeSafeFileName(st.Name);
                File.WriteAllText(Path.Combine(stDir, st.Id + "-" + safe + ".txt"), sb.ToString(), Utf8NoBom);
            }
        }

        static int WriteRegions(string modDir, BuiltMap map, List<State1916> states)
        {
            string srDir = Path.Combine(modDir, "map", "strategicregions");
            string saDir = Path.Combine(modDir, "map", "supplyareas");
            Directory.CreateDirectory(srDir);
            Directory.CreateDirectory(saDir);

            var groups = new List<KeyValuePair<bool, List<int>>>();
            var landBuckets = new Dictionary<string, List<int>>();
            foreach (var st in states)
            {
                int gx = Math.Min(7, Math.Max(0, (int)(st.CenterX / BuiltMap.W * 8)));
                int gy = Math.Min(3, Math.Max(0, (int)(st.CenterY / BuiltMap.H * 4)));
                string key = gx + "_" + gy;
                List<int> list;
                if (!landBuckets.TryGetValue(key, out list)) { list = new List<int>(); landBuckets[key] = list; }
                list.AddRange(st.Provinces);
            }
            var lKeys = new List<string>(landBuckets.Keys); lKeys.Sort();
            foreach (var k in lKeys) groups.Add(new KeyValuePair<bool, List<int>>(false, landBuckets[k]));
            foreach (var p in map.Provinces)
                if (p.IsLake && p.PixelCount > 0) groups[0].Value.Add(p.Id);

            // Sea strategic regions: 8x4 grid split into 4-connected sea components
            var seaBuckets = new Dictionary<string, HashSet<int>>();
            foreach (var p in map.Provinces)
            {
                if (!p.IsSea || p.PixelCount == 0) continue;
                int gx = Math.Min(7, Math.Max(0, (int)(p.CenterX / BuiltMap.W * 8)));
                int gy = Math.Min(3, Math.Max(0, (int)(p.CenterY / BuiltMap.H * 4)));
                string key = gx + "_" + gy;
                HashSet<int> set;
                if (!seaBuckets.TryGetValue(key, out set)) { set = new HashSet<int>(); seaBuckets[key] = set; }
                set.Add(p.Id);
            }
            var sKeys = new List<string>(seaBuckets.Keys); sKeys.Sort();
            var seaComps = new List<List<int>>();
            var orphans = new List<int>();
            foreach (var k in sKeys)
            {
                var set = seaBuckets[k];
                var vis = new HashSet<int>();
                foreach (int start in set)
                {
                    if (!vis.Add(start)) continue;
                    var comp = new List<int>();
                    var q = new Queue<int>(); q.Enqueue(start);
                    while (q.Count > 0)
                    {
                        int u = q.Dequeue(); comp.Add(u);
                        foreach (int nb in map.Provinces[u - 1].Neighbors)
                            if (set.Contains(nb) && vis.Add(nb)) q.Enqueue(nb);
                    }
                    if (comp.Count >= 3) seaComps.Add(comp);
                    else orphans.AddRange(comp);
                }
            }
            var p2r = new Dictionary<int, int>();
            for (int i = 0; i < seaComps.Count; i++)
                foreach (int pid in seaComps[i]) p2r[pid] = i;
            bool prog = true;
            while (prog && orphans.Count > 0)
            {
                prog = false;
                for (int i = orphans.Count - 1; i >= 0; i--)
                {
                    int oid = orphans[i];
                    foreach (int nb in map.Provinces[oid - 1].Neighbors)
                    {
                        int ri;
                        if (p2r.TryGetValue(nb, out ri))
                        {
                            seaComps[ri].Add(oid); p2r[oid] = ri; orphans.RemoveAt(i); prog = true; break;
                        }
                    }
                }
            }
            foreach (int oid in orphans) seaComps.Add(new List<int> { oid });
            foreach (var comp in seaComps) groups.Add(new KeyValuePair<bool, List<int>>(true, comp));

            var wpSb = new StringBuilder();
            var inv = CultureInfo.InvariantCulture;
            int[] monthDays = { 30, 27, 30, 29, 30, 29, 30, 30, 29, 30, 29, 30 };
            for (int idx = 0; idx < groups.Count; idx++)
            {
                int srId = idx + 1;
                bool sea = groups[idx].Key;
                var provs = groups[idx].Value;
                provs.Sort();
                var sb = new StringBuilder();
                sb.AppendLine("strategic_region={");
                sb.AppendFormat("\tid={0}\n", srId);
                sb.AppendFormat("\tname=\"STRATEGICREGION_{0}\"\n", srId);
                sb.Append("\tprovinces={ ");
                foreach (int pid in provs) sb.Append(pid).Append(' ');
                sb.AppendLine("}");
                if (sea) sb.AppendLine("\tnaval_terrain=water_deep_ocean");
                sb.AppendLine("\tweather={");
                for (int m = 0; m < 12; m++)
                {
                    sb.AppendLine("\t\tperiod={");
                    sb.AppendFormat("\t\t\tbetween={{ 0.{0} {1}.{0} }}\n", m, monthDays[m]);
                    sb.AppendLine("\t\t\ttemperature={ 6.0 17.0 }");
                    sb.AppendLine("\t\t\tno_phenomenon=0.700");
                    sb.AppendLine("\t\t\train_light=0.250");
                    sb.AppendLine("\t\t\train_heavy=0.050");
                    sb.AppendLine("\t\t\tsnow=0.000");
                    sb.AppendLine("\t\t\tblizzard=0.000");
                    sb.AppendLine("\t\t\tarctic_water=0.000");
                    sb.AppendLine("\t\t\tmud=0.000");
                    sb.AppendLine("\t\t\tsandstorm=0.000");
                    sb.AppendLine("\t\t\tmin_snow_level=0.000");
                    sb.AppendLine("\t\t}");
                }
                sb.AppendLine("\t}");
                sb.AppendLine("}");
                File.WriteAllText(Path.Combine(srDir, srId + (sea ? "-Sea.txt" : "-Land.txt")), sb.ToString(), Utf8NoBom);
                var fp = map.Provinces[provs[0] - 1];
                wpSb.AppendFormat(inv, "{0};{1:F2};9.90;{2:F2};small\n", srId, fp.SampleX + 0.5, BuiltMap.H - (fp.SampleY + 0.5));
            }
            File.WriteAllText(Path.Combine(modDir, "map", "weatherpositions.txt"), wpSb.ToString().TrimEnd('\r', '\n'), Utf8NoBom);

            int saId = 1;
            for (int i = 0; i < states.Count; i += 4)
            {
                var sb = new StringBuilder();
                sb.AppendLine("supply_area={");
                sb.AppendFormat("\tid={0}\n", saId);
                sb.AppendFormat("\tname=\"SUPPLYAREA_{0}\"\n", saId);
                sb.AppendLine("\tvalue=12");
                sb.Append("\tstates={ ");
                for (int k = i; k < Math.Min(states.Count, i + 4); k++) sb.Append(states[k].Id).Append(' ');
                sb.AppendLine("}");
                sb.AppendLine("}");
                File.WriteAllText(Path.Combine(saDir, saId + "-SupplyArea.txt"), sb.ToString(), Utf8NoBom);
                saId++;
            }
            return groups.Count;
        }

        static void WriteBuildingsAndStacks(string modDir, BuiltMap map, List<State1916> states)
        {
            var inv = CultureInfo.InvariantCulture;
            var bSb = new StringBuilder(1 << 20);
            foreach (var st in states)
            {
                if (st.Provinces.Count == 0) continue;
                var mp = map.Provinces[st.Provinces[0] - 1];
                double mx = mp.SampleX + 0.5, mz = BuiltMap.H - (mp.SampleY + 0.5);
                double mh = Math.Max(9.6, map.Height[mp.SampleY * BuiltMap.W + mp.SampleX] / 10.0);
                bSb.AppendFormat(inv, "{0};arms_factory;{1:F2};{2:F2};{3:F2};0.00;0\n", st.Id, mx, mh, mz);
                bSb.AppendFormat(inv, "{0};industrial_complex;{1:F2};{2:F2};{3:F2};0.00;0\n", st.Id, mx, mh, mz);
                bSb.AppendFormat(inv, "{0};air_base;{1:F2};{2:F2};{3:F2};0.00;0\n", st.Id, mx, mh, mz);
                bSb.AppendFormat(inv, "{0};bunker;{1:F2};{2:F2};{3:F2};0.00;0\n", st.Id, mx, mh, mz);
                bSb.AppendFormat(inv, "{0};anti_air_building;{1:F2};{2:F2};{3:F2};0.00;0\n", st.Id, mx, mh, mz);
                bSb.AppendFormat(inv, "{0};supply_node;{1:F2};{2:F2};{3:F2};0.00;0\n", st.Id, mx, mh, mz);
                bSb.AppendFormat(inv, "{0};rocket_site_spawn;{1:F2};{2:F2};{3:F2};0.00;0\n", st.Id, mx, mh, mz);
                bSb.AppendFormat(inv, "{0};special_project_facility_spawn;{1:F2};{2:F2};{3:F2};0.00;0\n", st.Id, mx, mh, mz);
                bSb.AppendFormat(inv, "{0};stronghold_network;{1:F2};{2:F2};{3:F2};0.00;0\n", st.Id, mx, mh, mz);
                bSb.AppendFormat(inv, "{0};radar_station;{1:F2};{2:F2};{3:F2};0.00;0\n", st.Id, mx, mh, mz);
                bSb.AppendFormat(inv, "{0};synthetic_refinery;{1:F2};{2:F2};{3:F2};0.00;0\n", st.Id, mx, mh, mz);
                bSb.AppendFormat(inv, "{0};nuclear_reactor_spawn;{1:F2};{2:F2};{3:F2};0.00;0\n", st.Id, mx, mh, mz);
                bSb.AppendFormat(inv, "{0};fuel_silo;{1:F2};{2:F2};{3:F2};0.00;0\n", st.Id, mx, mh, mz);
                bool wroteDock = false;
                foreach (int pid in st.Provinces)
                {
                    var p = map.Provinces[pid - 1];
                    if (!p.IsCoastal) continue;
                    int seaId = 0;
                    foreach (int nb in p.Neighbors) { if (map.Provinces[nb - 1].IsSea) { seaId = nb; break; } }
                    if (seaId <= 0) continue;
                    double px = p.SampleX + 0.5, pz = BuiltMap.H - (p.SampleY + 0.5);
                    bSb.AppendFormat(inv, "{0};naval_base_spawn;{1:F2};9.50;{2:F2};0.00;{3}\n", st.Id, px, pz, seaId);
                    bSb.AppendFormat(inv, "{0};coastal_bunker;{1:F2};9.50;{2:F2};0.00;0\n", st.Id, px, pz);
                    if (!wroteDock)
                    {
                        bSb.AppendFormat(inv, "{0};dockyard;{1:F2};9.50;{2:F2};0.00;0\n", st.Id, px, pz);
                        wroteDock = true;
                    }
                }
            }
            File.WriteAllText(Path.Combine(modDir, "map", "buildings.txt"), bSb.ToString().TrimEnd('\r', '\n'), Utf8NoBom);

            var uSb = new StringBuilder(1 << 18);
            foreach (var p in map.Provinces)
            {
                if (p.PixelCount == 0) continue;
                double px = p.SampleX + 0.5, pz = BuiltMap.H - (p.SampleY + 0.5);
                double ph = p.IsSea ? 9.50 : Math.Max(9.60, map.Height[p.SampleY * BuiltMap.W + p.SampleX] / 10.0);
                uSb.AppendFormat(inv, "{0};0;{1:F2};{2:F2};{3:F2};0.00;0.00\n", p.Id, px, ph, pz);
            }
            File.WriteAllText(Path.Combine(modDir, "map", "unitstacks.txt"), uSb.ToString().TrimEnd('\r', '\n'), Utf8NoBom);
        }

        static void WriteRailwaysAndSupplyNodes(string mapDir, BuiltMap map, List<State1916> states,
            Dictionary<string, State1916> caps, Dictionary<string, int> cityProvByName)
        {
            // Collect supply hubs: every capital VP + major Patria frontier cities + every city state VP in Patria
            var nodes = new HashSet<int>();
            var patriaHubs = new List<int>();
            foreach (var kv in caps)
            {
                int pid = kv.Value.VpProvId > 0 ? kv.Value.VpProvId : kv.Value.Provinces[0];
                nodes.Add(pid);
                if (kv.Value.IsPatria) patriaHubs.Add(pid);
            }
            string[] namedHubs = {
                "Holtana", "Palatina Colidoria", "Larnatus", "Bellatora", "Isernia", "Lusitania", "Pansova",
                "Pruneta", "Palmyra", "Rusicade", "Agathe", "Deichende", "Rheinau", "Stahlbach", "Kohenstadt",
                "Eisenfurt", "Volkerzen", "Görnitz", "Nürnberg", "Weira", "Böhrigen", "Madfeld", "Falkenau", "Vorra"
            };
            foreach (var nm in namedHubs)
            {
                int pid;
                if (cityProvByName.TryGetValue(nm, out pid) && !map.Provinces[pid - 1].IsSea && !map.Provinces[pid - 1].IsLake)
                {
                    if (nodes.Add(pid)) patriaHubs.Add(pid);
                }
            }
            foreach (var st in states)
            {
                if (st.IsPatria && st.VpProvId > 0 && (st.Category == "large_city" || st.Category == "city"))
                {
                    if (nodes.Add(st.VpProvId)) patriaHubs.Add(st.VpProvId);
                }
            }

            // Build contiguous BFS land railways connecting key Patria trunk lines!
            var railSb = new StringBuilder();
            int lines = 0;
            string[][] trunkPairs = new[]
            {
                new[] { "Holtana", "Palatina Colidoria", "3" },
                new[] { "Palatina Colidoria", "Larnatus", "3" },
                new[] { "Larnatus", "Pansova", "2" },
                new[] { "Larnatus", "Pruneta", "2" },
                new[] { "Larnatus", "Rusicade", "2" },
                new[] { "Pruneta", "Agathe", "2" },
                new[] { "Pruneta", "Palmyra", "2" },
                new[] { "Pruneta", "Deichende", "2" },
                new[] { "Pruneta", "Rheinau", "3" },
                new[] { "Rheinau", "Stahlbach", "3" },
                new[] { "Rheinau", "Kohenstadt", "2" },
                new[] { "Kohenstadt", "Eisenfurt", "2" },
                new[] { "Deichende", "Eisenfurt", "2" },
                new[] { "Volkerzen", "Görnitz", "2" },
                new[] { "Volkerzen", "Nürnberg", "2" },
                new[] { "Volkerzen", "Madfeld", "2" },
                new[] { "Madfeld", "Falkenau", "2" },
                new[] { "Falkenau", "Weira", "2" },
                new[] { "Weira", "Böhrigen", "2" },
                new[] { "Weira", "Eisenfurt", "2" },
                new[] { "Madfeld", "Pruneta", "2" },
                new[] { "Bellatora", "Holtana", "2" },
                new[] { "Isernia", "Holtana", "2" }
            };
            var usedPairs = new HashSet<string>();
            foreach (var tp in trunkPairs)
            {
                int a, b;
                if (!cityProvByName.TryGetValue(tp[0], out a) || !cityProvByName.TryGetValue(tp[1], out b)) continue;
                if (a == b) continue;
                string pk = Math.Min(a, b) + "_" + Math.Max(a, b);
                if (!usedPairs.Add(pk)) continue;
                var path = FindLandPath(map, a, b);
                if (path != null && path.Count >= 2)
                {
                    railSb.Append(tp[2]).Append(' ').Append(path.Count);
                    foreach (int pid in path) railSb.Append(' ').Append(pid);
                    railSb.AppendLine();
                    nodes.Add(a); nodes.Add(b);
                    lines++;
                }
            }

            // Write supply_nodes.txt
            var snList = new List<int>(nodes);
            snList.Sort();
            var snSb = new StringBuilder();
            foreach (int pid in snList) snSb.Append("1 ").Append(pid).AppendLine();
            File.WriteAllText(Path.Combine(mapDir, "supply_nodes.txt"), snSb.ToString().TrimEnd('\r', '\n'), Utf8NoBom);
            File.WriteAllText(Path.Combine(mapDir, "railways.txt"), railSb.ToString().TrimEnd('\r', '\n'), Utf8NoBom);
            Console.WriteLine("  Railways built: {0} contiguous land trunk lines, {1} supply hubs", lines, snList.Count);
        }

        static List<int> FindLandPath(BuiltMap map, int start, int goal)
        {
            if (start == goal) return new List<int> { start };
            var prev = new Dictionary<int, int>();
            var q = new Queue<int>();
            prev[start] = 0;
            q.Enqueue(start);
            while (q.Count > 0)
            {
                int u = q.Dequeue();
                foreach (int nb in map.Provinces[u - 1].Neighbors)
                {
                    if (prev.ContainsKey(nb)) continue;
                    var np = map.Provinces[nb - 1];
                    if (np.IsSea || np.IsLake) continue;
                    prev[nb] = u;
                    if (nb == goal)
                    {
                        var path = new List<int>();
                        int cur = goal;
                        while (cur != 0) { path.Add(cur); cur = prev[cur]; }
                        path.Reverse();
                        return path;
                    }
                    q.Enqueue(nb);
                }
            }
            return null;
        }

        static void WriteCountryColors(string modDir, string hoi4Dir, List<CountryRecord> allTags)
        {
            string cDir = Path.Combine(modDir, "common", "countries");
            Directory.CreateDirectory(cDir);
            string vanillaColors = Path.Combine(hoi4Dir, "common", "countries", "colors.txt");
            var sb = new StringBuilder();
            if (File.Exists(vanillaColors)) sb.AppendLine(File.ReadAllText(vanillaColors, Encoding.UTF8));
            sb.AppendLine();
            sb.AppendLine("# Desia 1916 explicit map colors");
            foreach (var c in allTags)
            {
                sb.AppendFormat(CultureInfo.InvariantCulture,
                    "{0} = {{\n\tcolor = rgb {{ {1} {2} {3} }}\n\tcolor_ui = rgb {{ {1} {2} {3} }}\n}}\n",
                    c.Tag, c.R, c.G, c.B);
            }
            File.WriteAllText(Path.Combine(cDir, "colors.txt"), sb.ToString(), Utf8NoBom);
        }

        static void WriteCountriesAndOobs(string modDir, List<CountryRecord> allTags, List<State1916> states,
            BuiltMap map, Dictionary<string, State1916> caps, Dictionary<string, int> cityProvByName)
        {
            string tagDir = Path.Combine(modDir, "common", "country_tags");
            string cDir = Path.Combine(modDir, "common", "countries");
            string hcDir = Path.Combine(modDir, "history", "countries");
            string huDir = Path.Combine(modDir, "history", "units");
            string fDir = Path.Combine(modDir, "gfx", "flags");
            string fMed = Path.Combine(fDir, "medium");
            string fSml = Path.Combine(fDir, "small");
            Directory.CreateDirectory(tagDir);
            Directory.CreateDirectory(cDir);
            Directory.CreateDirectory(hcDir);
            Directory.CreateDirectory(huDir);
            Directory.CreateDirectory(fDir);
            Directory.CreateDirectory(fMed);
            Directory.CreateDirectory(fSml);

            var tagSb = new StringBuilder();
            foreach (var c in allTags)
            {
                tagSb.AppendFormat("{0} = \"countries/{1}.txt\"\n", c.Tag, c.SafeName);
                File.WriteAllText(Path.Combine(cDir, c.SafeName + ".txt"),
                    string.Format(CultureInfo.InvariantCulture,
@"graphical_culture = western_european_gfx
graphical_culture_2d = western_european_2d

color = rgb {{ {0} {1} {2} }}
", c.R, c.G, c.B), Utf8NoBom);

                WriteHeraldicFlag(Path.Combine(fDir, c.Tag + ".tga"), 82, 52, c.Tag, c.R, c.G, c.B);
                WriteHeraldicFlag(Path.Combine(fMed, c.Tag + ".tga"), 41, 26, c.Tag, c.R, c.G, c.B);
                WriteHeraldicFlag(Path.Combine(fSml, c.Tag + ".tga"), 10, 7, c.Tag, c.R, c.G, c.B);

                State1916 capSt;
                int capId = caps.TryGetValue(c.Tag, out capSt) ? capSt.Id : 1;
                bool activeAtStart = caps.ContainsKey(c.Tag);

                int dem = 20, com = 10, fas = 10, neu = 60;
                bool elec = false;
                if (c.Ideology == "democratic") { dem = 60; com = 15; fas = 10; neu = 15; elec = true; }
                else if (c.Ideology == "communism") { dem = 15; com = 65; fas = 5; neu = 15; elec = false; }

                string oobLine = activeAtStart ? string.Format("oob = \"{0}_1916\"\n", c.Tag) : "";
                string leaderName = string.IsNullOrEmpty(c.LeaderHint) ? "Provisional Council" : c.LeaderHint;
                string leaderIdeo = c.Ideology == "communism" ? "leninism" : (c.Ideology == "democratic" ? "liberalism" : "despotism");

                string hcBody = string.Format(CultureInfo.InvariantCulture,
@"capital = {0}
{1}set_research_slots = {2}
set_convoys = {3}
set_stability = {4:F2}
set_war_support = {5:F2}

set_technology = {{
	infantry_weapons = 1
	gw_artillery = 1
	tech_support = 1
	tech_engineers = 1
	tech_recon = 1
	basic_train = 1
	tech_trucks = 1
}}

set_politics = {{
	ruling_party = {6}
	last_election = ""1913.1.1""
	election_frequency = 48
	elections_allowed = {7}
}}
set_popularities = {{
	democratic = {8}
	communism = {9}
	fascism = {10}
	neutrality = {11}
}}

create_country_leader = {{
	name = ""{12}""
	ideology = {13}
	expire = ""1965.1.1""
}}
", capId, oobLine,
                    (c.Tag == "HLT" || c.Tag == "AVT" || c.Tag == "AGL") ? 4 : 3,
                    (c.Tag == "HLT" || c.Tag == "AGL") ? 120 : 40,
                    c.Tag == "AVT" ? 0.52 : (c.Tag == "WUK" ? 0.45 : 0.65),
                    (c.Tag == "SVW" || c.Tag == "WRW") ? 0.55 : 0.40,
                    c.Ideology, elec ? "yes" : "no", dem, com, fas, neu, leaderName, leaderIdeo);

                if (activeAtStart)
                {
                    int rifles = (c.Tag == "HLT" || c.Tag == "AVT" || c.Tag == "AGL") ? 25000 : 10000;
                    int arty = (c.Tag == "HLT" || c.Tag == "AVT" || c.Tag == "AGL") ? 600 : 250;
                    int supp = (c.Tag == "HLT" || c.Tag == "AVT" || c.Tag == "AGL") ? 450 : 180;
                    int trains = (c.Tag == "HLT" || c.Tag == "AVT" || c.Tag == "AGL") ? 80 : 35;
                    hcBody += string.Format(CultureInfo.InvariantCulture,
@"
add_equipment_to_stockpile = {{ type = infantry_equipment_0 amount = {0} }}
add_equipment_to_stockpile = {{ type = artillery_equipment_1 amount = {1} }}
add_equipment_to_stockpile = {{ type = support_equipment_1 amount = {2} }}
add_equipment_to_stockpile = {{ type = train_equipment_1 amount = {3} }}
", rifles, arty, supp, trains);
                }

                File.WriteAllText(Path.Combine(hcDir, c.Tag + " - " + c.SafeName + ".txt"), hcBody, Utf8NoBom);

                if (activeAtStart)
                    WriteOob1916(huDir, c.Tag, states, capSt, map, cityProvByName);
            }

            File.WriteAllText(Path.Combine(tagDir, "01_desia_patria.txt"), tagSb.ToString(), Utf8NoBom);
        }

        static void WriteOob1916(string huDir, string tag, List<State1916> states, State1916 capSt, BuiltMap map, Dictionary<string, int> cityProvByName)
        {
            var ownedProvs = new List<int>();
            foreach (var st in states) if (st.OwnerTag == tag) ownedProvs.AddRange(st.Provinces);
            if (ownedProvs.Count == 0) return;
            var ownedSet = new HashSet<int>(ownedProvs);

            // Prefer frontier provinces facing rival Patria nations for realistic 1916 deployments!
            var spawnProvs = new List<int>();
            int capPid = capSt != null && capSt.VpProvId > 0 ? capSt.VpProvId : ownedProvs[0];
            if (ownedSet.Contains(capPid)) spawnProvs.Add(capPid);

            // Add border provinces touching enemy states first
            var provOwner = new Dictionary<int, string>();
            foreach (var st in states) foreach (int pid in st.Provinces) provOwner[pid] = st.OwnerTag;
            foreach (int pid in ownedProvs)
            {
                bool border = false;
                foreach (int nb in map.Provinces[pid - 1].Neighbors)
                {
                    string no;
                    if (provOwner.TryGetValue(nb, out no) && no != tag) { border = true; break; }
                }
                if (border) spawnProvs.Add(pid);
            }
            if (spawnProvs.Count < 4) spawnProvs.AddRange(ownedProvs);

            int divCount = 4;
            if (tag == "HLT") divCount = 40;
            else if (tag == "AVT") divCount = 34;
            else if (tag == "AGL") divCount = 28;
            else if (tag == "SVW") divCount = 18;
            else if (tag == "WRW") divCount = 12;
            else if (tag == "WUK") divCount = 10;

            var sb = new StringBuilder();
            sb.AppendLine(@"division_template = {
	name = ""Infantry Division""
	regiments = {
		infantry = { x = 0 y = 0 }
		infantry = { x = 0 y = 1 }
		infantry = { x = 0 y = 2 }
		infantry = { x = 1 y = 0 }
		infantry = { x = 1 y = 1 }
		infantry = { x = 1 y = 2 }
	}
	support = {
		engineer = { x = 0 y = 0 }
		recon = { x = 0 y = 1 }
		artillery = { x = 0 y = 2 }
	}
}
division_template = {
	name = ""Cavalry Division""
	regiments = {
		cavalry = { x = 0 y = 0 }
		cavalry = { x = 0 y = 1 }
		cavalry = { x = 1 y = 0 }
		cavalry = { x = 1 y = 1 }
	}
	support = {
		recon = { x = 0 y = 0 }
	}
}
units = {");
            for (int i = 0; i < divCount; i++)
            {
                int loc = spawnProvs[i % spawnProvs.Count];
                bool cav = (i % 6 == 5);
                sb.AppendFormat("\tdivision = {{\n\t\tname = \"{0}. {1}\"\n\t\tlocation = {2}\n\t\tdivision_template = \"{3}\"\n\t\tstart_experience_factor = 0.25\n\t\tstart_equipment_factor = 0.90\n\t}}\n",
                    i + 1, cav ? "Cavalry Division" : "Infantry Division", loc, cav ? "Cavalry Division" : "Infantry Division");
            }
            sb.AppendLine("}");
            sb.AppendFormat(@"instant_effect = {{
	add_equipment_production = {{
		equipment = {{ type = infantry_equipment_0 creator = ""{0}"" }}
		requested_factories = {1}
		progress = 0.5
		efficiency = 50
	}}
	add_equipment_production = {{
		equipment = {{ type = artillery_equipment_1 creator = ""{0}"" }}
		requested_factories = 1
		progress = 0.5
		efficiency = 40
	}}
	add_equipment_production = {{
		equipment = {{ type = support_equipment_1 creator = ""{0}"" }}
		requested_factories = 1
		progress = 0.5
		efficiency = 40
	}}
}}
", tag, (tag == "HLT" || tag == "AVT" || tag == "AGL") ? 2 : 1);
            File.WriteAllText(Path.Combine(huDir, tag + "_1916.txt"), sb.ToString(), Utf8NoBom);
        }

        static void WriteBookmarkAndDefines(string modDir, string hoi4Dir)
        {
            // Minimal date defines (NO NDefines_Graphics!)
            string defDir = Path.Combine(modDir, "common", "defines");
            Directory.CreateDirectory(defDir);
            File.WriteAllText(Path.Combine(defDir, "00_desia_defines.lua"),
@"NDefines.NGame.START_DATE = ""1916.1.1.12""
NDefines.NGame.END_DATE = ""1936.1.1.1""
NDefines.NGame.HANDS_OFF_START_TAG = ""HLT""
NDefines.NGeography.MEDITERRANEAN_SEA_REGIONS = {}
", Utf8NoBom);

            // 1916.1.1.12 Bookmark
            string bmDir = Path.Combine(modDir, "common", "bookmarks");
            Directory.CreateDirectory(bmDir);
            File.WriteAllText(Path.Combine(bmDir, "desia_1916.txt"),
@"bookmarks = {
	bookmark = {
		name = ""DESIA_1916_NAME""
		desc = ""DESIA_1916_DESC""
		date = 1916.1.1.12
		picture = ""GFX_select_date_1936""
		default_country = ""HLT""
		default = yes

		""HLT"" = {
			history = ""HLT_1916_DESC""
			ideology = neutrality
		}
		""AVT"" = {
			history = ""AVT_1916_DESC""
			ideology = neutrality
		}
		""AGL"" = {
			history = ""AGL_1916_DESC""
			ideology = democratic
		}
		""SVW"" = {
			history = ""SVW_1916_DESC""
			ideology = communism
		}
		""WRW"" = {
			minor = yes
			history = ""WRW_1916_DESC""
			ideology = communism
		}
		""WUK"" = {
			minor = yes
			history = ""WUK_1916_DESC""
			ideology = neutrality
		}
		""---"" = {
			history = ""OTHER_DESIA_1916_DESC""
		}
		""DNW"" = {
			minor = yes
			history = ""DNW_1916_DESC""
			ideology = neutrality
		}
		""DSW"" = {
			minor = yes
			history = ""DSW_1916_DESC""
			ideology = neutrality
		}
		""DSC"" = {
			minor = yes
			history = ""DSC_1916_DESC""
			ideology = neutrality
		}
	}
}
", Utf8NoBom);

            // Tutorial + AI safe directories + generic decisions
            Directory.CreateDirectory(Path.Combine(modDir, "tutorial"));
            File.WriteAllText(Path.Combine(modDir, "tutorial", "tutorial.txt"), "tutorial = {}\n", Utf8NoBom);
            Directory.CreateDirectory(Path.Combine(modDir, "common", "ai_strategy"));
            Directory.CreateDirectory(Path.Combine(modDir, "common", "ai_strategy_plans"));
            Directory.CreateDirectory(Path.Combine(modDir, "common", "ai_faction_theaters"));
            Directory.CreateDirectory(Path.Combine(modDir, "tests"));
            string areaDir = Path.Combine(modDir, "common", "ai_areas");
            Directory.CreateDirectory(areaDir);
            File.WriteAllText(Path.Combine(areaDir, "default.txt"),
@"areas = {
	europe = { continents = { europe } }
	north_america = { continents = { north_america } }
	south_america = { continents = { south_america } }
	australia = { continents = { australia } }
	africa = { continents = { africa } }
	asia = { continents = { asia } }
	middle_east = { continents = { middle_east } }
}
", Utf8NoBom);

            string decDir = Path.Combine(modDir, "common", "decisions");
            Directory.CreateDirectory(decDir);
            foreach (string fn in new[] { "_generic_decisions.txt", "political_decisions.txt", "stability_war_support.txt", "_exiled_governments_decisions.txt" })
            {
                string src = Path.Combine(hoi4Dir, "common", "decisions", fn);
                if (File.Exists(src)) File.Copy(src, Path.Combine(decDir, fn), true);
            }
        }

        static void WriteCrisisDecisionsAndEvents(string modDir, List<State1916> states, Dictionary<string, State1916> caps)
        {
            var nobStateIds = new List<int>();
            foreach (var st in states)
                if (NobrosiaCoreSubs.Contains(st.SubName) && st.OwnerTag == "AVT") nobStateIds.Add(st.Id);

            // Decision category
            string catDir = Path.Combine(modDir, "common", "decisions", "categories");
            Directory.CreateDirectory(catDir);
            File.WriteAllText(Path.Combine(catDir, "desia_1916_categories.txt"),
@"desia_1916_crisis_cat = {
	icon = generic_political_actions
	priority = 100
	allowed = {
		OR = {
			tag = HLT
			tag = AVT
			tag = AGL
			tag = SVW
			tag = WRW
			tag = WUK
		}
	}
}
", Utf8NoBom);

            // Decisions: Wulkowan unification, Avtruskan policy in Nobrosia, Holtanian intervention
            var transferSb = new StringBuilder();
            foreach (int sid in nobStateIds)
                transferSb.AppendFormat("\t\t\t{0} = {{ set_owner_to_nbr = yes }}\n", sid); // replaced cleanly below!

            var releaseSb = new StringBuilder();
            foreach (int sid in nobStateIds)
                releaseSb.AppendFormat("\t\t\t\tNBR = {{ transfer_state = {0} }}\n", sid);

            string decDir = Path.Combine(modDir, "common", "decisions");
            File.WriteAllText(Path.Combine(decDir, "desia_1916_decisions.txt"),
@"desia_1916_crisis_cat = {
	svw_unify_wulkow = {
		icon = generic_form_nation
		available = {
			tag = SVW
			country_exists = WRW
			NOT = { has_global_flag = wulkow_unification_resolved }
		}
		visible = {
			tag = SVW
			country_exists = WRW
			NOT = { has_global_flag = wulkow_unification_resolved }
		}
		cost = 25
		fire_only_once = yes
		ai_will_do = {
			factor = 10
			modifier = {
				factor = 0
				date < 1916.2.15
			}
		}
		complete_effect = {
			set_global_flag = wulkow_unification_resolved
			WRW = { country_event = { id = desia_wulkow.1 days = 1 } }
		}
	}

	svw_press_royal_wulkow = {
		icon = generic_ignite_civil_war
		available = {
			tag = SVW
			country_exists = WUK
			has_global_flag = wulkow_unification_resolved
		}
		visible = {
			tag = SVW
			country_exists = WUK
		}
		cost = 50
		fire_only_once = yes
		ai_will_do = { factor = 2 }
		complete_effect = {
			declare_war_on = {
				target = WUK
				type = annex_everything
			}
		}
	}

	avt_martial_law_nobrosia = {
		icon = generic_oppression
		available = {
			tag = AVT
			NOT = { has_country_flag = avt_nobrosia_policy_set }
		}
		visible = {
			tag = AVT
			NOT = { country_exists = NBR }
		}
		cost = 25
		fire_only_once = yes
		ai_will_do = { factor = 5 }
		complete_effect = {
			set_country_flag = avt_nobrosia_policy_set
			set_global_flag = avt_chose_martial_law
			add_stability = 0.05
			add_war_support = 0.05
			add_political_power = 40
		}
	}

	avt_catholic_concessions_nobrosia = {
		icon = generic_political_discourse
		available = {
			tag = AVT
			NOT = { has_country_flag = avt_nobrosia_policy_set }
		}
		visible = {
			tag = AVT
			NOT = { country_exists = NBR }
		}
		cost = 50
		fire_only_once = yes
		ai_will_do = { factor = 2 }
		complete_effect = {
			set_country_flag = avt_nobrosia_policy_set
			set_global_flag = avt_chose_concessions
			add_stability = 0.08
			add_war_support = -0.05
		}
	}

	hlt_arm_nobrosian_exiles = {
		icon = generic_prepare_civil_war
		available = {
			tag = HLT
			NOT = { has_country_flag = hlt_armed_exiles }
		}
		visible = {
			tag = HLT
			country_exists = AVT
		}
		cost = 25
		fire_only_once = yes
		ai_will_do = { factor = 8 }
		complete_effect = {
			set_country_flag = hlt_armed_exiles
			add_war_support = 0.08
			add_manpower = 40000
			AVT = { add_stability = -0.05 }
		}
	}

	hlt_intervene_nobrosia = {
		icon = generic_nationalism
		available = {
			tag = HLT
			country_exists = AVT
			NOT = { has_war_with = AVT }
		}
		visible = {
			tag = HLT
			country_exists = AVT
		}
		cost = 50
		fire_only_once = yes
		ai_will_do = {
			factor = 5
			modifier = {
				factor = 0
				date < 1917.3.1
			}
		}
		complete_effect = {
			declare_war_on = {
				target = AVT
				type = topple_government
			}
		}
	}
}
", Utf8NoBom);

            // Events: Wulkow Feb 19, 1916 unification + 1917 Blue Spring (NBR emergence)
            string evDir = Path.Combine(modDir, "events");
            Directory.CreateDirectory(evDir);
            string evBody =
@"add_namespace = desia_wulkow
add_namespace = desia_nobrosia

country_event = {
	id = desia_wulkow.1
	title = desia_wulkow.1.t
	desc = desia_wulkow.1.d
	picture = GFX_report_event_soviet_soldiers
	is_triggered_only = yes

	option = {
		name = desia_wulkow.1.a
		ai_chance = { factor = 85 }
		SVW = {
			annex_country = {
				target = WRW
				transfer_troops = yes
			}
			country_event = { id = desia_wulkow.2 days = 1 }
		}
	}
	option = {
		name = desia_wulkow.1.b
		ai_chance = { factor = 15 }
		add_stability = 0.05
		SVW = { country_event = { id = desia_wulkow.3 days = 1 } }
	}
}

country_event = {
	id = desia_wulkow.2
	title = desia_wulkow.2.t
	desc = desia_wulkow.2.d
	picture = GFX_report_event_soviet_soldiers
	is_triggered_only = yes
	option = {
		name = desia_wulkow.2.a
		add_political_power = 75
		add_stability = 0.05
	}
}

country_event = {
	id = desia_wulkow.3
	title = desia_wulkow.3.t
	desc = desia_wulkow.3.d
	picture = GFX_report_event_soviet_soldiers
	is_triggered_only = yes
	option = {
		name = desia_wulkow.3.a
		add_war_support = 0.05
	}
}

country_event = {
	id = desia_nobrosia.1
	title = desia_nobrosia.1.t
	desc = desia_nobrosia.1.d
	picture = GFX_report_event_generic_riot
	is_triggered_only = yes

	option = {
		name = desia_nobrosia.1.a
		ai_chance = { factor = 80 }
" + releaseSb.ToString() + @"
		declare_war_on = {
			target = NBR
			type = annex_everything
		}
		HLT = { country_event = { id = desia_nobrosia.2 days = 3 } }
	}
	option = {
		name = desia_nobrosia.1.b
		ai_chance = { factor = 20 }
" + releaseSb.ToString() + @"
		add_stability = -0.10
	}
}

country_event = {
	id = desia_nobrosia.2
	title = desia_nobrosia.2.t
	desc = desia_nobrosia.2.d
	picture = GFX_report_event_generic_army
	is_triggered_only = yes

	option = {
		name = desia_nobrosia.2.a
		ai_chance = { factor = 85 }
		create_faction = ""Catholic League""
		add_to_faction = NBR
		declare_war_on = {
			target = AVT
			type = topple_government
		}
	}
	option = {
		name = desia_nobrosia.2.b
		ai_chance = { factor = 15 }
		add_political_power = -50
	}
}
";
            File.WriteAllText(Path.Combine(evDir, "desia_1916_events.txt"), evBody, Utf8NoBom);

            // Safe on_actions: fires historical Feb 19, 1916 Wulkow unification & March 1917 Blue Spring!
            string oaDir = Path.Combine(modDir, "common", "on_actions");
            Directory.CreateDirectory(oaDir);
            File.WriteAllText(Path.Combine(oaDir, "00_desia_1916_on_actions.txt"),
@"on_actions = {
	on_monthly_SVW = {
		effect = {
			if = {
				limit = {
					date > 1916.2.15
					country_exists = WRW
					NOT = { has_global_flag = wulkow_unification_resolved }
				}
				set_global_flag = wulkow_unification_resolved
				WRW = { country_event = { id = desia_wulkow.1 days = 4 } }
			}
		}
	}
	on_monthly_AVT = {
		effect = {
			if = {
				limit = {
					date > 1917.3.1
					NOT = { country_exists = NBR }
					NOT = { has_global_flag = blue_spring_fired }
					NOT = { has_global_flag = avt_chose_concessions }
				}
				set_global_flag = blue_spring_fired
				country_event = { id = desia_nobrosia.1 days = 18 }
			}
		}
	}
}
", Utf8NoBom);
        }

        static void WriteLocalisation(string modDir, List<CountryRecord> allTags, List<State1916> states, int srCount)
        {
            string locDir = Path.Combine(modDir, "localisation", "english", "replace");
            Directory.CreateDirectory(locDir);
            var sb = new StringBuilder();
            sb.AppendLine("l_english:");
            sb.AppendLine(" DESIA_1916_NAME:0 \"Road to the First Great Patrian War\"");
            sb.AppendLine(" DESIA_1916_DESC:0 \"January 1, 1916. Four months after the Treaty of Rusicade ended the First Nobrosian War, Wulkow remains divided, Avtruska tightens its grip on Nobrosia, and Holtania quietly arms exiles across the frontier.\"");
            sb.AppendLine(" OTHER_DESIA_1916_DESC:0 \"Provisional continental authorities outside Patria.\"");

            foreach (var c in allTags)
            {
                string full = string.IsNullOrEmpty(c.FullName) ? c.Name : c.FullName;
                string adj = string.IsNullOrEmpty(c.Adjective) ? c.Name : c.Adjective;
                string def = full.Contains(" ") ? "the " + full : c.Name;
                sb.AppendFormat(" {0}:0 \"{1}\"\n", c.Tag, c.Name);
                sb.AppendFormat(" {0}_DEF:0 \"{1}\"\n", c.Tag, def);
                sb.AppendFormat(" {0}_ADJ:0 \"{1}\"\n", c.Tag, adj);
                foreach (string ideo in new[] { "democratic", "neutrality", "communism", "fascism" })
                {
                    sb.AppendFormat(" {0}_{1}:0 \"{2}\"\n", c.Tag, ideo, c.Name);
                    sb.AppendFormat(" {0}_{1}_DEF:0 \"{2}\"\n", c.Tag, ideo, def);
                    sb.AppendFormat(" {0}_{1}_ADJ:0 \"{2}\"\n", c.Tag, ideo, adj);
                }
                sb.AppendFormat(" {0}_1916_DESC:0 \"{1} entering January 1916.\"\n", c.Tag, full);
            }
            foreach (var st in states)
            {
                sb.AppendFormat(" STATE_{0}:0 \"{1}\"\n", st.Id, st.Name.Replace("\"", "'"));
                foreach (var vp in st.CityVps)
                    sb.AppendFormat(" VICTORY_POINTS_{0}:0 \"{1}\"\n", vp.Key, vp.Value.Key.Replace("\"", "'"));
            }
            for (int srId = 1; srId <= srCount; srId++)
                sb.AppendFormat(" STRATEGICREGION_{0}:0 \"Desia Sector {0}\"\n", srId);

            sb.AppendLine(" desia_1916_crisis_cat:0 \"Patrian Crisis (1916–1917)\"");
            sb.AppendLine(" svw_unify_wulkow:0 \"Unify the Socialist Republics\"");
            sb.AppendLine(" svw_press_royal_wulkow:0 \"March on Madfeld\"");
            sb.AppendLine(" avt_martial_law_nobrosia:0 \"Reinforce Martial Law in Pruneta\"");
            sb.AppendLine(" avt_catholic_concessions_nobrosia:0 \"Offer Catholic Concessions in Nobrosia\"");
            sb.AppendLine(" hlt_arm_nobrosian_exiles:0 \"Arm Nobrosian Exiles in Larnatus\"");
            sb.AppendLine(" hlt_intervene_nobrosia:0 \"Intervene in Nobrosia\"");
            sb.AppendLine(" desia_wulkow.1.t:0 \"Congress of Unification\"");
            sb.AppendLine(" desia_wulkow.1.d:0 \"The Vanguard Congress in Volkerzen proposes formal unification with the Workers' Republic of Wulkow.\"");
            sb.AppendLine(" desia_wulkow.1.a:0 \"Unite under the KVF\"");
            sb.AppendLine(" desia_wulkow.1.b:0 \"Preserve our autonomy\"");
            sb.AppendLine(" desia_wulkow.2.t:0 \"Wulkow United\"");
            sb.AppendLine(" desia_wulkow.2.d:0 \"The socialist republics have merged into a single state.\"");
            sb.AppendLine(" desia_wulkow.2.a:0 \"Forward!\"");
            sb.AppendLine(" desia_wulkow.3.t:0 \"Unification Rejected\"");
            sb.AppendLine(" desia_wulkow.3.d:0 \"Weira has declined immediate unification.\"");
            sb.AppendLine(" desia_wulkow.3.a:0 \"Noted.\"");
            sb.AppendLine(" desia_nobrosia.1.t:0 \"The Blue Spring Uprising\"");
            sb.AppendLine(" desia_nobrosia.1.d:0 \"Catholic nationalist militias have risen across Nobrosia and proclaimed King Servian V in Pruneta.\"");
            sb.AppendLine(" desia_nobrosia.1.a:0 \"Suppress the rebellion!\"");
            sb.AppendLine(" desia_nobrosia.1.b:0 \"Relinquish Nobrosia\"");
            sb.AppendLine(" desia_nobrosia.2.t:0 \"Intervention in Nobrosia\"");
            sb.AppendLine(" desia_nobrosia.2.d:0 \"Nobrosia has risen against Avtruskan rule. Imperator Antonius V weighs open intervention.\"");
            sb.AppendLine(" desia_nobrosia.2.a:0 \"Defend Catholic Nobrosia!\"");
            sb.AppendLine(" desia_nobrosia.2.b:0 \"Stay neutral for now\"");

            File.WriteAllText(Path.Combine(locDir, "desia_1916_l_english.yml"), sb.ToString(), Utf8Bom);
        }

        static void WriteHeraldicFlag(string path, int w, int h, string tag, byte r, byte g, byte b)
        {
            var bgra = new byte[w * h * 4];
            byte dr = (byte)(r * 0.42), dg = (byte)(g * 0.42), db = (byte)(b * 0.42);
            bool vert = tag == "AVT" || tag == "AGL" || tag == "PTM";
            bool salt = tag == "SVW" || tag == "WRW";
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int i = (y * w + x) * 4;
                    if (salt && Math.Abs(x - w / 2) < Math.Max(1, w / 10) && Math.Abs(y - h / 2) < Math.Max(1, h / 8))
                    {
                        bgra[i] = 40; bgra[i + 1] = 200; bgra[i + 2] = 240; // gold emblem dot
                    }
                    else if (vert ? (x >= w / 3 && x < (w * 2) / 3) : (y >= h / 3 && y < (h * 2) / 3))
                    {
                        bgra[i] = 238; bgra[i + 1] = 238; bgra[i + 2] = 235;
                    }
                    else if (vert ? (x >= (w * 2) / 3) : (y >= (h * 2) / 3))
                    {
                        bgra[i] = db; bgra[i + 1] = dg; bgra[i + 2] = dr;
                    }
                    else
                    {
                        bgra[i] = b; bgra[i + 1] = g; bgra[i + 2] = r;
                    }
                    bgra[i + 3] = 255;
                }
            }
            BmpDdsTga.WriteTga32(path, w, h, bgra);
        }

        static void Write1916Previews(string dir, BuiltMap map, List<State1916> states, List<CountryRecord> allTags)
        {
            Directory.CreateDirectory(dir);
            var tagCol = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            foreach (var c in allTags) tagCol[c.Tag] = new[] { c.R, c.G, c.B };
            var provOwner = new string[map.Provinces.Count + 1];
            var provState = new int[map.Provinces.Count + 1];
            foreach (var st in states)
                foreach (int pid in st.Provinces) { provOwner[pid] = st.OwnerTag; provState[pid] = st.Id; }

            // World preview
            int pw = 2816, ph = 1024;
            var world = new byte[pw * ph * 3];
            for (int y = 0; y < ph; y++)
            {
                int sy = y * 2;
                for (int x = 0; x < pw; x++)
                {
                    int sx = x * 2, si = sy * BuiltMap.W + sx, di = (y * pw + x) * 3;
                    if (map.Land[si] == 0) { world[di] = 38; world[di + 1] = 74; world[di + 2] = 112; continue; }
                    int pid = map.ProvMap[si];
                    string tg = (pid > 0 && pid < provOwner.Length) ? provOwner[pid] : null;
                    byte[] rgb = (tg != null && tagCol.ContainsKey(tg)) ? tagCol[tg] : new byte[] { 128, 128, 128 };
                    byte r = rgb[0], g = rgb[1], b = rgb[2];
                    int pL = sx > 1 ? map.ProvMap[si - 2] : 0, pU = sy > 1 ? map.ProvMap[si - BuiltMap.W * 2] : 0;
                    if ((pL > 0 && provOwner[pL] != tg) || (pU > 0 && provOwner[pU] != tg))
                    { r = (byte)(r * 0.45); g = (byte)(g * 0.45); b = (byte)(b * 0.45); }
                    else if (map.Rivers[si] < 200) { r = 45; g = 110; b = 175; }
                    world[di] = r; world[di + 1] = g; world[di + 2] = b;
                }
            }
            BmpDdsTga.WritePngRgb(Path.Combine(dir, "preview_world_1916.png"), pw, ph, world);

            // Zoomed 1:1 Patria 1916 preview
            int minX = 3191, maxX = 4863, minY = 413, maxY = 1165;
            int zw = maxX - minX + 1, zh = maxY - minY + 1;
            var zoom = new byte[zw * zh * 3];
            for (int y = 0; y < zh; y++)
            {
                int sy = minY + y;
                for (int x = 0; x < zw; x++)
                {
                    int sx = minX + x, si = sy * BuiltMap.W + sx, di = (y * zw + x) * 3;
                    if (map.Land[si] == 0) { zoom[di] = 148; zoom[di + 1] = 169; zoom[di + 2] = 180; continue; }
                    int pid = map.ProvMap[si];
                    string tg = (pid > 0 && pid < provOwner.Length) ? provOwner[pid] : null;
                    int sid = (pid > 0 && pid < provState.Length) ? provState[pid] : 0;
                    byte[] rgb = (tg != null && tagCol.ContainsKey(tg)) ? tagCol[tg] : new byte[] { 160, 165, 168 };
                    byte r = rgb[0], g = rgb[1], b = rgb[2];
                    int pL = sx > 0 ? map.ProvMap[si - 1] : 0, pR = sx + 1 < BuiltMap.W ? map.ProvMap[si + 1] : 0;
                    int pU = sy > 0 ? map.ProvMap[si - BuiltMap.W] : 0, pD = sy + 1 < BuiltMap.H ? map.ProvMap[si + BuiltMap.W] : 0;
                    bool cBor = (pL > 0 && provOwner[pL] != null && provOwner[pL] != tg) ||
                                (pR > 0 && provOwner[pR] != null && provOwner[pR] != tg) ||
                                (pU > 0 && provOwner[pU] != null && provOwner[pU] != tg) ||
                                (pD > 0 && provOwner[pD] != null && provOwner[pD] != tg);
                    bool coast = (sx > 0 && map.Land[si - 1] == 0) || (sx + 1 < BuiltMap.W && map.Land[si + 1] == 0) ||
                                 (sy > 0 && map.Land[si - BuiltMap.W] == 0) || (sy + 1 < BuiltMap.H && map.Land[si + BuiltMap.W] == 0);
                    bool sBor = (pL > 0 && provState[pL] != sid && provOwner[pL] == tg) ||
                                (pU > 0 && provState[pU] != sid && provOwner[pU] == tg);
                    if (cBor) { r = 20; g = 20; b = 20; }
                    else if (coast) { r = (byte)(r * 0.55); g = (byte)(g * 0.55); b = (byte)(b * 0.55); }
                    else if (map.Rivers[si] < 200) { r = 75; g = 135; b = 185; }
                    else if (sBor) { r = (byte)(r * 0.78); g = (byte)(g * 0.78); b = (byte)(b * 0.78); }
                    zoom[di] = r; zoom[di + 1] = g; zoom[di + 2] = b;
                }
            }
            BmpDdsTga.WritePngRgb(Path.Combine(dir, "preview_patria_1916.png"), zw, zh, zoom);
            Console.WriteLine("  Wrote preview_patria_1916.png and preview_world_1916.png");
        }
    }
}
