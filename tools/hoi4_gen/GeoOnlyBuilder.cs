using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace DesiaHoi4Gen
{
    static class GeoOnlyBuilder
    {
        static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);

        public static void Build(DesiaData data, BuiltMap map, string modDir, string modFileOut, string hoi4Dir)
        {
            Console.WriteLine("Building 1936 Patria ({0} nations) + rest-of-world GER placeholder ...", data.Patria1936Countries.Count);
            string mapDir = Path.Combine(modDir, "map");
            Directory.CreateDirectory(mapDir);

            // 1. Static map metadata files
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
            File.WriteAllText(Path.Combine(mapDir, "supply_nodes.txt"), "", Utf8NoBom);
            File.WriteAllText(Path.Combine(mapDir, "railways.txt"), "", Utf8NoBom);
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

            // 2. Partition land provinces: Patria by (countryIdx, subIdx), rest of world by 16x8 grid (owned by GER)
            var states = BuildGeoStates(data, map);
            int patriaStates = 0;
            foreach (var st in states) if (st.OwnerTag != "GER") patriaStates++;
            Console.WriteLine("  States created: {0} ({1} Patria 1936 subdivision states, {2} GER placeholder states)",
                states.Count, patriaStates, states.Count - patriaStates);

            // 3. Write history/states/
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
                sb.AppendLine("\thistory={");
                sb.AppendFormat("\t\towner = {0}\n", st.OwnerTag);
                sb.AppendFormat("\t\tadd_core_of = {0}\n", st.OwnerTag);
                if (st.VpProvId > 0 && st.VpValue > 0)
                    sb.AppendFormat("\t\tvictory_points = {{ {0} {1} }}\n", st.VpProvId, st.VpValue);
                sb.AppendLine("\t\tbuildings = {");
                sb.AppendLine("\t\t\tinfrastructure = 2");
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

            // 4. Write additive country tags, country colors, flags, history/countries/, and localisation (keeps vanilla tags & all 11 DLCs intact!)
            string hcDir = Path.Combine(modDir, "history", "countries");
            Directory.CreateDirectory(hcDir);
            int gerCap = 1;
            foreach (var st in states) { if (st.OwnerTag == "GER") { gerCap = st.Id; break; } }
            File.WriteAllText(Path.Combine(hcDir, "GER - Germany.txt"),
@"capital = " + gerCap + @"
set_research_slots = 3
set_convoys = 100
set_stability = 0.70
set_war_support = 0.20
set_politics = {
	ruling_party = neutrality
	last_election = ""1936.1.1""
	election_frequency = 48
	elections_allowed = no
}
set_popularities = {
	democratic = 25
	communism = 25
	fascism = 25
	neutrality = 25
}
", Utf8NoBom);

            if (data.UsePatria1936 && data.Patria1936Countries.Count > 0)
            {
                WritePatria1936Countries(modDir, data, states);
            }

            // Empty history/units replacement
            Directory.CreateDirectory(Path.Combine(modDir, "history", "units"));

            // Minimal tutorial override
            string tutDir = Path.Combine(modDir, "tutorial");
            Directory.CreateDirectory(tutDir);
            File.WriteAllText(Path.Combine(tutDir, "tutorial.txt"), "tutorial = {}\n", Utf8NoBom);

            // Crash-fix directories & safe defines (zero NDefines_Graphics!)
            Directory.CreateDirectory(Path.Combine(modDir, "common", "ai_strategy"));
            Directory.CreateDirectory(Path.Combine(modDir, "common", "ai_strategy_plans"));
            Directory.CreateDirectory(Path.Combine(modDir, "common", "ai_faction_theaters"));
            Directory.CreateDirectory(Path.Combine(modDir, "common", "on_actions"));
            Directory.CreateDirectory(Path.Combine(modDir, "events"));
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
            string defDir = Path.Combine(modDir, "common", "defines");
            Directory.CreateDirectory(defDir);
            File.WriteAllText(Path.Combine(defDir, "00_desia_defines.lua"),
@"NDefines.NGame.HANDS_OFF_START_TAG = ""HLT""
NDefines.NGeography.MEDITERRANEAN_SEA_REGIONS = {}
", Utf8NoBom);
            // Copy safe generic vanilla decisions (no Earth country tag/state decision scripts!)
            string decDir = Path.Combine(modDir, "common", "decisions");
            Directory.CreateDirectory(decDir);
            foreach (string fn in new[] { "_generic_decisions.txt", "political_decisions.txt", "stability_war_support.txt", "_exiled_governments_decisions.txt" })
            {
                string src = Path.Combine(hoi4Dir, "common", "decisions", fn);
                if (File.Exists(src)) File.Copy(src, Path.Combine(decDir, fn), true);
            }

            // 5. Write strategic regions (land by WHOLE state, sea by 4-adjacent connected components), supply areas, weatherpositions
            WriteGeoRegions(modDir, map, states);

            // 6. Write map/buildings.txt (every coastal land province gets naval_base_spawn at guaranteed interior pixel!)
            WriteGeoBuildingsAndStacks(modDir, map, states);

            // 7. Write descriptor.mod & outer .mod (minimal replace_path — vanilla tags/defines/bookmarks/DLC scripts ALL stay intact!)
            string body =
@"version=""0.1.0""
tags={
	""Map""
}
name=""Desia Geography Test""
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

        class GeoState
        {
            public int Id;
            public string Name = "DesiaGeo";
            public string OwnerTag = "GER";
            public int CountryIdx;
            public int SubIdx;
            public int Manpower = 1000000;
            public string Category = "rural";
            public int VpProvId;
            public int VpValue;
            public double MaxCityPop;
            public List<int> Provinces = new List<int>();
            public double CenterX, CenterY;
        }

        static List<GeoState> BuildGeoStates(DesiaData data, BuiltMap map)
        {
            var countryByIdx = new Dictionary<int, CountryRecord>();
            foreach (var c in data.Countries) countryByIdx[c.ColorIndex] = c;
            var subByIdx = new Dictionary<int, SubdivisionRecord>();
            foreach (var s in data.Subdivisions) subByIdx[s.SubIndex] = s;

            var states = new List<GeoState>();
            int sid = 1;

            // --- Part A: Patria 1936 states grouped strictly by (countryIdx, subIdx) ---
            var patriaGroups = new Dictionary<long, List<ProvinceInfo>>();
            var patriaOrphans = new List<ProvinceInfo>();
            var restProvs = new List<ProvinceInfo>();

            foreach (var p in map.Provinces)
            {
                if (p.IsSea || p.IsLake || p.PixelCount <= 0) continue;
                CountryRecord cr;
                if (data.UsePatria1936 && countryByIdx.TryGetValue(p.CountryIdx, out cr) && cr.IsPatria1936)
                {
                    if (p.SubIdx > 0)
                    {
                        long key = ((long)p.CountryIdx << 32) | (uint)p.SubIdx;
                        List<ProvinceInfo> list;
                        if (!patriaGroups.TryGetValue(key, out list)) { list = new List<ProvinceInfo>(); patriaGroups[key] = list; }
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

            // Build lookup provId -> patriaGroupKey so any subIdx==0 fringe folds into same-country neighbor
            var provToGroup = new Dictionary<int, long>();
            foreach (var kv in patriaGroups)
                foreach (var p in kv.Value) provToGroup[p.Id] = kv.Key;

            bool folded = true;
            while (folded && patriaOrphans.Count > 0)
            {
                folded = false;
                for (int i = patriaOrphans.Count - 1; i >= 0; i--)
                {
                    var p = patriaOrphans[i];
                    long targetKey = -1;
                    foreach (int nb in p.Neighbors)
                    {
                        long gk;
                        if (provToGroup.TryGetValue(nb, out gk) && (int)(gk >> 32) == p.CountryIdx)
                        {
                            targetKey = gk;
                            break;
                        }
                    }
                    if (targetKey >= 0)
                    {
                        patriaGroups[targetKey].Add(p);
                        provToGroup[p.Id] = targetKey;
                        patriaOrphans.RemoveAt(i);
                        folded = true;
                    }
                }
            }
            // Any remaining remote island with subIdx==0 folds into nearest same-country subdivision by distance
            foreach (var p in patriaOrphans)
            {
                long bestKey = -1;
                double bestD2 = 1e18;
                foreach (var kv in patriaGroups)
                {
                    if ((int)(kv.Key >> 32) != p.CountryIdx) continue;
                    foreach (var q in kv.Value)
                    {
                        double dx = p.CenterX - q.CenterX, dy = p.CenterY - q.CenterY;
                        double d2 = dx * dx + dy * dy;
                        if (d2 < bestD2) { bestD2 = d2; bestKey = kv.Key; }
                    }
                }
                if (bestKey >= 0) patriaGroups[bestKey].Add(p);
                else
                {
                    long fallback = ((long)p.CountryIdx << 32);
                    List<ProvinceInfo> list;
                    if (!patriaGroups.TryGetValue(fallback, out list)) { list = new List<ProvinceInfo>(); patriaGroups[fallback] = list; }
                    list.Add(p);
                }
            }

            var pKeys = new List<long>(patriaGroups.Keys);
            pKeys.Sort();
            foreach (long key in pKeys)
            {
                int ci = (int)(key >> 32);
                int subIdx = (int)(key & 0xFFFFFFFFL);
                var plist = patriaGroups[key];
                plist.Sort((a, b) => a.Id.CompareTo(b.Id));
                var cr = countryByIdx[ci];
                SubdivisionRecord sr = null;
                if (subIdx > 0) subByIdx.TryGetValue(subIdx, out sr);
                string sname = sr != null ? sr.Name : cr.Name;

                double sx = 0, sy = 0; int px = 0;
                int vpPid = 0; double maxCity = 0;
                string overrideCapCity = null;
                if (string.Equals(cr.Tag, "AVT", StringComparison.OrdinalIgnoreCase) && string.Equals(sname, "Avtruska", StringComparison.OrdinalIgnoreCase))
                    overrideCapCity = "Rheinau";
                else if (string.Equals(cr.Tag, "NBR", StringComparison.OrdinalIgnoreCase) && string.Equals(sname, "Eporidia", StringComparison.OrdinalIgnoreCase))
                    overrideCapCity = "Pruneta";
                else if (string.Equals(cr.Tag, "HLT", StringComparison.OrdinalIgnoreCase) && string.Equals(sname, "Holtania Minoris", StringComparison.OrdinalIgnoreCase))
                    overrideCapCity = "Holtana";
                int overrideVpPid = 0; double overrideVpPop = 0;
                var comp = new List<int>(plist.Count);
                foreach (var p in plist)
                {
                    comp.Add(p.Id);
                    sx += p.CenterX * p.PixelCount; sy += p.CenterY * p.PixelCount; px += p.PixelCount;
                    foreach (var city in p.Cities)
                    {
                        if (city.Population > maxCity) { maxCity = city.Population; vpPid = p.Id; }
                        if (overrideCapCity != null && string.Equals(city.Name, overrideCapCity, StringComparison.OrdinalIgnoreCase))
                        {
                            overrideVpPid = p.Id;
                            overrideVpPop = city.Population;
                        }
                    }
                }
                if (overrideVpPid > 0) { vpPid = overrideVpPid; maxCity = Math.Max(maxCity, overrideVpPop); }
                int pop1980 = 0;
                if (sr != null) data.StatePop1980.TryGetValue(sr.Name, out pop1980);
                int manpower = pop1980 > 0 ? Math.Max(50000, (int)Math.Round(pop1980 * 0.65)) : Math.Max(150000, comp.Count * 85000);
                string cat = manpower >= 3000000 ? "large_city" : (manpower >= 1200000 ? "city" : (manpower >= 450000 ? "town" : "rural"));
                int vpVal = 0;
                if (vpPid > 0 && maxCity >= 100000)
                {
                    if (maxCity >= 2000000) vpVal = 25;
                    else if (maxCity >= 1000000) vpVal = 15;
                    else if (maxCity >= 400000) vpVal = 10;
                    else if (maxCity >= 200000) vpVal = 5;
                    else vpVal = 3;
                }

                states.Add(new GeoState
                {
                    Id = sid++,
                    Name = sname,
                    OwnerTag = cr.Tag,
                    CountryIdx = ci,
                    SubIdx = subIdx,
                    Manpower = manpower,
                    Category = cat,
                    VpProvId = vpVal > 0 ? vpPid : 0,
                    VpValue = vpVal,
                    MaxCityPop = maxCity,
                    Provinces = comp,
                    CenterX = px > 0 ? sx / px : 0,
                    CenterY = px > 0 ? sy / px : 0
                });
            }

            // --- Part B: Rest of world (16x8 grid connected components, owned by GER placeholder) ---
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
                        int u = q.Dequeue();
                        comp.Add(u);
                        foreach (int nb in map.Provinces[u - 1].Neighbors)
                            if (set.Contains(nb) && vis.Add(nb)) q.Enqueue(nb);
                    }
                    comp.Sort();
                    double sx = 0, sy = 0; int px = 0;
                    foreach (int pid in comp)
                    {
                        var p = map.Provinces[pid - 1];
                        sx += p.CenterX * p.PixelCount; sy += p.CenterY * p.PixelCount; px += p.PixelCount;
                    }
                    states.Add(new GeoState
                    {
                        Id = sid++,
                        Name = "DesiaGeo",
                        OwnerTag = "GER",
                        Manpower = 1000000,
                        Category = "rural",
                        Provinces = comp,
                        CenterX = px > 0 ? sx / px : 0,
                        CenterY = px > 0 ? sy / px : 0
                    });
                }
            }
            return states;
        }

        static void WritePatria1936Countries(string modDir, DesiaData data, List<GeoState> states)
        {
            string tagDir = Path.Combine(modDir, "common", "country_tags");
            string cDir = Path.Combine(modDir, "common", "countries");
            string hcDir = Path.Combine(modDir, "history", "countries");
            string locDir = Path.Combine(modDir, "localisation", "english", "replace");
            string fDir = Path.Combine(modDir, "gfx", "flags");
            string fMed = Path.Combine(fDir, "medium");
            string fSml = Path.Combine(fDir, "small");
            Directory.CreateDirectory(tagDir);
            Directory.CreateDirectory(cDir);
            Directory.CreateDirectory(hcDir);
            Directory.CreateDirectory(locDir);
            Directory.CreateDirectory(fDir);
            Directory.CreateDirectory(fMed);
            Directory.CreateDirectory(fSml);

            var tagSb = new StringBuilder();
            var locSb = new StringBuilder();
            locSb.AppendLine("l_english:");

            foreach (var c in data.Patria1936Countries)
            {
                // 1. Additive country tag (never replaces vanilla 00_countries.txt!)
                tagSb.AppendFormat("{0} = \"countries/{1}.txt\"\n", c.Tag, c.SafeName);

                // 2. common/countries/<Name>.txt with exact DesiaGIS RGB color
                File.WriteAllText(Path.Combine(cDir, c.SafeName + ".txt"),
                    string.Format(CultureInfo.InvariantCulture,
@"graphical_culture = western_european_gfx
graphical_culture_2d = western_european_2d

color = {{ {0} {1} {2} }}
", c.R, c.G, c.B), Utf8NoBom);

                // 3. Find capital state (wiki-verified state first, else largest city inside this nation, fallback = largest state)
                var wikiCapitalState = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    { "HLT", "Holtania Minoris" }, // Holtana (seat of Catholic church & major city)
                    { "NBR", "Eporidia" },         // Pruneta (wiki-confirmed capital of Kingdom of Nobrosia!)
                    { "AGL", "Griesland" },        // Eisenfurt (largest city fallback)
                    { "AVT", "Avtruska" },         // Rheinau (user-confirmed capital of Kingdom of Avtruska!)
                    { "WLK", "West Wulkow" },      // Madfeld (largest city fallback)
                    { "PTM", "Pattenmar" },        // Öberlind
                    { "PUT", "Puteoli" }           // Pansova
                };
                GeoState capState = null;
                string wantCap;
                if (wikiCapitalState.TryGetValue(c.Tag, out wantCap))
                {
                    foreach (var st in states)
                    {
                        if (st.OwnerTag == c.Tag && string.Equals(st.Name, wantCap, StringComparison.OrdinalIgnoreCase))
                        {
                            capState = st;
                            break;
                        }
                    }
                }
                if (capState == null)
                {
                    foreach (var st in states)
                    {
                        if (st.OwnerTag != c.Tag) continue;
                        if (capState == null ||
                            st.MaxCityPop > capState.MaxCityPop ||
                            (st.MaxCityPop == capState.MaxCityPop && st.Provinces.Count > capState.Provinces.Count))
                            capState = st;
                    }
                }
                int capId = capState != null ? capState.Id : 1;

                // 4. Minimal 1936 history/countries/<TAG> - <Name>.txt
                int dem = 20, com = 10, fas = 10, neu = 60;
                bool elec = false;
                if (c.Ideology == "democratic") { dem = 60; com = 15; fas = 10; neu = 15; elec = true; }
                else if (c.Ideology == "communism") { dem = 15; com = 65; fas = 5; neu = 15; elec = false; }
                else if (c.Ideology == "fascism") { dem = 10; com = 10; fas = 65; neu = 15; elec = false; }

                File.WriteAllText(Path.Combine(hcDir, c.Tag + " - " + c.SafeName + ".txt"),
                    string.Format(CultureInfo.InvariantCulture,
@"capital = {0}
set_research_slots = 3
set_convoys = 50
set_stability = 0.65
set_war_support = 0.30
set_politics = {{
	ruling_party = {1}
	last_election = ""1933.1.1""
	election_frequency = 48
	elections_allowed = {2}
}}
set_popularities = {{
	democratic = {3}
	communism = {4}
	fascism = {5}
	neutrality = {6}
}}
", capId, c.Ideology, elec ? "yes" : "no", dem, com, fas, neu), Utf8NoBom);

                // 5. Crisp 32-bit TGA flags (82x52, 41x26, 10x7)
                WriteTricolorFlag(Path.Combine(fDir, c.Tag + ".tga"), 82, 52, c.R, c.G, c.B);
                WriteTricolorFlag(Path.Combine(fMed, c.Tag + ".tga"), 41, 26, c.R, c.G, c.B);
                WriteTricolorFlag(Path.Combine(fSml, c.Tag + ".tga"), 10, 7, c.R, c.G, c.B);

                // 6. Localisation (country names + all ideology variants)
                string full = string.IsNullOrEmpty(c.FullName) ? c.Name : c.FullName;
                string adj = string.IsNullOrEmpty(c.Adjective) ? c.Name : c.Adjective;
                string def = full.StartsWith("the ", StringComparison.OrdinalIgnoreCase) ? full :
                    (full.Contains(" ") ? "the " + full : c.Name);
                locSb.AppendFormat(" {0}:0 \"{1}\"\n", c.Tag, c.Name);
                locSb.AppendFormat(" {0}_DEF:0 \"{1}\"\n", c.Tag, def);
                locSb.AppendFormat(" {0}_ADJ:0 \"{1}\"\n", c.Tag, adj);
                foreach (string ideo in new[] { "democratic", "neutrality", "communism", "fascism" })
                {
                    locSb.AppendFormat(" {0}_{1}:0 \"{2}\"\n", c.Tag, ideo, c.Name);
                    locSb.AppendFormat(" {0}_{1}_DEF:0 \"{2}\"\n", c.Tag, ideo, def);
                    locSb.AppendFormat(" {0}_{1}_ADJ:0 \"{2}\"\n", c.Tag, ideo, adj);
                }

                Console.WriteLine("  Patria 1936 country [{0}] {1}: capital={2} ({3}), rgb=({4},{5},{6})",
                    c.Tag, c.Name, capId, capState != null ? capState.Name : "?", c.R, c.G, c.B);
            }

            // State localisation for all named Patria states
            foreach (var st in states)
            {
                if (st.OwnerTag == "GER") continue;
                locSb.AppendFormat(" STATE_{0}:0 \"{1}\"\n", st.Id, st.Name.Replace("\"", "'"));
            }

            File.WriteAllText(Path.Combine(tagDir, "01_desia_patria.txt"), tagSb.ToString(), Utf8NoBom);
            // HOI4 localisation .yml MUST be UTF-8 WITH BOM!
            File.WriteAllText(Path.Combine(locDir, "desia_patria_l_english.yml"), locSb.ToString(), new UTF8Encoding(true));
        }

        static void WriteTricolorFlag(string path, int w, int h, byte r, byte g, byte b)
        {
            var bgra = new byte[w * h * 4];
            byte dr = (byte)(r * 0.45), dg = (byte)(g * 0.45), db = (byte)(b * 0.45);
            for (int y = 0; y < h; y++)
            {
                bool stripe = y >= h / 3 && y < (h * 2) / 3;
                bool thin = (y == h / 3) || (y == (h * 2) / 3 - 1);
                for (int x = 0; x < w; x++)
                {
                    int i = (y * w + x) * 4;
                    if (thin) { bgra[i] = 240; bgra[i + 1] = 240; bgra[i + 2] = 240; }
                    else if (stripe) { bgra[i] = db; bgra[i + 1] = dg; bgra[i + 2] = dr; }
                    else { bgra[i] = b; bgra[i + 1] = g; bgra[i + 2] = r; }
                    bgra[i + 3] = 255;
                }
            }
            BmpDdsTga.WriteTga32(path, w, h, bgra);
        }

        static void WriteGeoRegions(string modDir, BuiltMap map, List<GeoState> states)
        {
            string srDir = Path.Combine(modDir, "map", "strategicregions");
            string saDir = Path.Combine(modDir, "map", "supplyareas");
            Directory.CreateDirectory(srDir);
            Directory.CreateDirectory(saDir);

            var groups = new List<KeyValuePair<bool, List<int>>>(); // isSea, provIds

            // Land strategic regions by whole state (8x4 grid)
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

            // Attach lakes to the first land strategic region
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

            // Write strategicregion files + weatherpositions.txt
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
                    sb.AppendLine("\t\t\ttemperature={ 8.0 18.0 }");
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

            // Supply areas (1 per 4 states)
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
        }

        static void WriteGeoBuildingsAndStacks(string modDir, BuiltMap map, List<GeoState> states)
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
    }
}
