using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace DesiaHoi4Gen
{
    class StateRecord
    {
        public int Id;
        public string Name;
        public string OwnerTag;
        public int OwnerIdx;
        public int SubIdx;
        public int Manpower;
        public string Category;
        public List<int> Provinces = new List<int>();
        public List<KeyValuePair<int, int>> Vps = new List<KeyValuePair<int, int>>(); // provId, vpValue
        public Dictionary<int, string> VpNames = new Dictionary<int, string>();
        public int Steel, Oil, Rubber, Tungsten, Aluminium, Chromium;
        public int Infra, CivFactories, MilFactories, Dockyards, AirBase;
        public int NavalBaseProvId, NavalBaseLevel;
        public double CenterX, CenterY;
        public bool IsCoastal;
    }

    static class ContentBuilder
    {
        static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);
        static readonly UTF8Encoding Utf8Bom = new UTF8Encoding(true);

        public static void BuildAll(DesiaData data, BuiltMap map, string modDir, string modFileOut, string hoi4Dir)
        {
            Console.WriteLine("Building states, strategic regions, supply, railways, countries, flags, and localisation ...");

            var countryByIdx = new Dictionary<int, CountryRecord>();
            foreach (var c in data.Countries) countryByIdx[c.ColorIndex] = c;
            var subByIdx = new Dictionary<int, SubdivisionRecord>();
            foreach (var s in data.Subdivisions) subByIdx[s.SubIndex] = s;

            // 1. Build states from provinces (every Patria subdivision = 1 state; outside Patria = spatial clusters per country)
            var states = BuildStates(data, map, countryByIdx, subByIdx);
            Console.WriteLine("  Total states created: {0}", states.Count);

            // 2. Write static/reference map text files
            WriteMapAuxFiles(modDir, hoi4Dir, map);

            // 3. Write history/states/*.txt
            WriteStates(modDir, states, countryByIdx);

            // 3b. Write map/buildings.txt (includes naval_base_spawn for EVERY coastal province + state building slots!)
            WriteBuildingsTxt(modDir, map, states);

            // 4. Write map/supply_nodes.txt and map/railways.txt (using province adjacency BFS inside each country!)
            WriteRailwaysAndSupply(modDir, map, states, data);

            // 5. Write map/strategicregions/*.txt and map/supplyareas/*.txt
            var regionNames = WriteStrategicRegionsAndSupplyAreas(modDir, map, states);

            // 6. Write common/country_tags, common/countries, colors.txt, history/countries
            WriteCountries(modDir, data, states);

            // 7. Write defines (START_DATE=1980) & bookmark
            WriteDefinesAndBookmark(modDir, data);

            // 8. Generate heraldic TGA flags (large 82x52, medium 41x26, small 10x7) for all 52 countries
            WriteFlags(modDir, data);

            // 9. Write UTF-8-BOM localisation files
            WriteLocalisation(modDir, data, states, regionNames);

            // 10. Write descriptor.mod + outer desia_1980.mod
            WriteModDescriptors(modDir, modFileOut);
        }

        static List<StateRecord> BuildStates(DesiaData data, BuiltMap map, Dictionary<int, CountryRecord> countryByIdx, Dictionary<int, SubdivisionRecord> subByIdx)
        {
            var states = new List<StateRecord>();
            var countryProvs = new Dictionary<int, List<ProvinceInfo>>();
            var subProvs = new Dictionary<int, List<ProvinceInfo>>();

            foreach (var p in map.Provinces)
            {
                if (p.IsSea || p.IsLake || p.PixelCount == 0 || p.CountryIdx == 0) continue;
                if (p.SubIdx > 0)
                {
                    List<ProvinceInfo> sl;
                    if (!subProvs.TryGetValue(p.SubIdx, out sl)) { sl = new List<ProvinceInfo>(); subProvs[p.SubIdx] = sl; }
                    sl.Add(p);
                }
                else
                {
                    List<ProvinceInfo> cl;
                    if (!countryProvs.TryGetValue(p.CountryIdx, out cl)) { cl = new List<ProvinceInfo>(); countryProvs[p.CountryIdx] = cl; }
                    cl.Add(p);
                }
            }

            int nextStateId = 1;

            // Patria subdivisions -> 1 state each (keeping real names & cities!)
            var subKeys = new List<int>(subProvs.Keys);
            subKeys.Sort();
            foreach (int si in subKeys)
            {
                var provs = subProvs[si];
                var sub = subByIdx[si];
                var c = countryByIdx[provs[0].CountryIdx];
                var st = CreateState(nextStateId++, sub.Name, c, si, provs, data);
                states.Add(st);
            }

            // Outside Patria -> partition each country's provinces into contiguous clusters (~7-10 provinces per state, min 1 state/country)
            var cKeys = new List<int>(countryProvs.Keys);
            cKeys.Sort();
            foreach (int ci in cKeys)
            {
                var provs = countryProvs[ci];
                var c = countryByIdx[ci];
                int targetPerState = provs.Count > 120 ? 11 : (provs.Count > 40 ? 8 : 6);
                int nStates = Math.Max(1, (int)Math.Round(provs.Count / (double)targetPerState));
                var clusters = ClusterProvinces(provs, nStates, map);
                for (int k = 0; k < clusters.Count; k++)
                {
                    string sname = clusters.Count == 1 ? c.Name : (c.Name + " " + RegionLabel(clusters[k], c.LabelX, c.LabelY, k + 1));
                    var st = CreateState(nextStateId++, sname, c, 0, clusters[k], data);
                    states.Add(st);
                }
            }

            // Assign each country's capital state & capital province (highest VP, then most central/populated)
            var bestCapState = new Dictionary<int, StateRecord>();
            foreach (var st in states)
            {
                StateRecord cur;
                if (!bestCapState.TryGetValue(st.OwnerIdx, out cur) || st.Manpower > cur.Manpower)
                {
                    bestCapState[st.OwnerIdx] = st;
                }
            }
            foreach (var c in data.Countries)
            {
                StateRecord capSt;
                if (bestCapState.TryGetValue(c.ColorIndex, out capSt))
                {
                    c.CapitalStateId = capSt.Id;
                    c.CapitalProvId = capSt.Vps.Count > 0 ? capSt.Vps[0].Key : capSt.Provinces[0];
                    // Boost capital VP & factories nicely
                    if (capSt.Vps.Count > 0)
                    {
                        var top = capSt.Vps[0];
                        int newVp = Math.Max(top.Value, c.Area > 8000000 ? 30 : c.Area > 2000000 ? 20 : 10);
                        capSt.Vps[0] = new KeyValuePair<int, int>(top.Key, newVp);
                    }
                    capSt.CivFactories = Math.Max(capSt.CivFactories, c.Area > 8000000 ? 5 : 3);
                    capSt.MilFactories = Math.Max(capSt.MilFactories, c.Area > 8000000 ? 4 : 2);
                    capSt.Infra = Math.Max(capSt.Infra, 4);
                    capSt.AirBase = Math.Max(capSt.AirBase, 4);
                    if (capSt.NavalBaseProvId > 0) capSt.NavalBaseLevel = Math.Max(capSt.NavalBaseLevel, 4);
                }
            }
            return states;
        }

        static string RegionLabel(List<ProvinceInfo> provs, double cx, double cy, int idx)
        {
            double sx = 0, sy = 0;
            foreach (var p in provs) { sx += p.CenterX; sy += p.CenterY; }
            double mx = (sx / provs.Count - BuiltMap.PadX) / 2.0, my = sy / provs.Count / 2.0;
            double dx = mx - cx, dy = my - cy;
            string dir = Math.Abs(dy) > Math.Abs(dx) ? (dy < 0 ? "North" : "South") : (dx < 0 ? "West" : "East");
            return dir + " " + idx;
        }

        static List<List<ProvinceInfo>> ClusterProvinces(List<ProvinceInfo> provs, int k, BuiltMap map)
        {
            if (k <= 1 || provs.Count <= 2) return new List<List<ProvinceInfo>> { provs };
            var byId = new Dictionary<int, ProvinceInfo>();
            foreach (var p in provs) byId[p.Id] = p;

            // Pick k well-spaced seed provinces
            var seeds = new List<ProvinceInfo>();
            provs.Sort((a, b) => (a.CenterX * 10000 + a.CenterY).CompareTo(b.CenterX * 10000 + b.CenterY));
            double stride = (double)provs.Count / k;
            for (int i = 0; i < k; i++) seeds.Add(provs[Math.Min(provs.Count - 1, (int)(i * stride + stride / 2))]);

            // Multi-source BFS on province adjacency graph so states stay contiguous!
            var owner = new Dictionary<int, int>();
            var q = new Queue<int>();
            var clusters = new List<List<ProvinceInfo>>();
            for (int i = 0; i < seeds.Count; i++)
            {
                if (owner.ContainsKey(seeds[i].Id)) continue;
                int cid = clusters.Count;
                clusters.Add(new List<ProvinceInfo>());
                owner[seeds[i].Id] = cid;
                q.Enqueue(seeds[i].Id);
            }
            while (q.Count > 0)
            {
                int id = q.Dequeue();
                int cid = owner[id];
                var p = byId[id];
                clusters[cid].Add(p);
                foreach (int nb in p.Neighbors)
                {
                    if (byId.ContainsKey(nb) && !owner.ContainsKey(nb))
                    {
                        owner[nb] = cid;
                        q.Enqueue(nb);
                    }
                }
            }
            // Any disconnected islands of the country get assigned to nearest cluster centroid
            foreach (var p in provs)
            {
                if (owner.ContainsKey(p.Id)) continue;
                int best = 0; double bestD = 1e18;
                for (int i = 0; i < clusters.Count; i++)
                {
                    if (clusters[i].Count == 0) continue;
                    var sp = clusters[i][0];
                    double d = (p.CenterX - sp.CenterX) * (p.CenterX - sp.CenterX) + (p.CenterY - sp.CenterY) * (p.CenterY - sp.CenterY);
                    if (d < bestD) { bestD = d; best = i; }
                }
                clusters[best].Add(p);
            }
            clusters.RemoveAll(c => c.Count == 0);
            return clusters;
        }

        static StateRecord CreateState(int id, string name, CountryRecord owner, int subIdx, List<ProvinceInfo> provs, DesiaData data)
        {
            var st = new StateRecord
            {
                Id = id,
                Name = name,
                OwnerTag = owner.Tag,
                OwnerIdx = owner.ColorIndex,
                SubIdx = subIdx
            };

            double sumX = 0, sumY = 0, totalCityPop = 0, landWeight = 0;
            int totalPx = 0;
            ProvinceInfo bestCoastal = null;
            ProvinceInfo bestHub = null;
            double bestHubScore = -1;

            foreach (var p in provs)
            {
                st.Provinces.Add(p.Id);
                st.Steel += p.Steel;
                st.Oil += p.Oil;
                st.Rubber += p.Rubber;
                st.Tungsten += p.Tungsten;
                st.Aluminium += p.Aluminium;
                st.Chromium += p.Chromium;
                sumX += p.CenterX * p.PixelCount;
                sumY += p.CenterY * p.PixelCount;
                totalPx += p.PixelCount;
                if (p.IsCoastal)
                {
                    st.IsCoastal = true;
                    if (bestCoastal == null || p.Cities.Count > bestCoastal.Cities.Count || p.PixelCount > bestCoastal.PixelCount)
                        bestCoastal = p;
                }

                double avgFert = p.PixelCount > 0 ? p.SumFert / p.PixelCount : 20;
                double avgElev = p.PixelCount > 0 ? p.SumElev / p.PixelCount : 200;
                double hab = p.Terrain == "desert" ? 0.18 : (p.Terrain == "mountain" ? 0.25 : (p.Terrain == "jungle" ? 0.55 : (p.Terrain == "urban" ? 3.5 : 1.0)));
                if (avgElev > 2600) hab *= 0.35;
                landWeight += p.PixelCount * (0.4 + avgFert / 80.0) * hab;

                double citySum = 0;
                foreach (var c in p.Cities) citySum += c.Population;
                totalCityPop += citySum;
                double hubScore = citySum + (p.IsCoastal ? 80000 : 0) + (p.IsCityUrban ? 500000 : 0) + p.PixelCount * 10;
                if (hubScore > bestHubScore) { bestHubScore = hubScore; bestHub = p; }
            }

            st.CenterX = totalPx > 0 ? sumX / totalPx : 0;
            st.CenterY = totalPx > 0 ? sumY / totalPx : 0;

            // Real 1980 manpower for Patria subdivisions, or climate/fertility-estimated manpower elsewhere
            int popFromTable;
            if (subIdx > 0 && data.StatePop1980.TryGetValue(name, out popFromTable) && popFromTable > 50000)
                st.Manpower = popFromTable;
            else if (totalCityPop > 0)
                st.Manpower = Math.Max(150000, (int)Math.Round(totalCityPop * 1.45));
            else
                st.Manpower = Math.Max(120000, Math.Min(18000000, (int)Math.Round(landWeight * 650.0)));

            owner.TotalManpower += st.Manpower;

            // Victory Points (top 2 real cities in Patria, or 1 hub VP elsewhere)
            if (subIdx > 0)
            {
                var allCities = new List<KeyValuePair<CityRecord, int>>();
                foreach (var p in provs)
                    foreach (var c in p.Cities)
                        allCities.Add(new KeyValuePair<CityRecord, int>(c, p.Id));
                allCities.Sort((a, b) => b.Key.Population.CompareTo(a.Key.Population));
                var vpProvs = new HashSet<int>();
                foreach (var kv in allCities)
                {
                    if (vpProvs.Count >= 3) break;
                    if (!vpProvs.Add(kv.Value)) continue;
                    int vp = kv.Key.Population >= 5000000 ? 25 :
                             kv.Key.Population >= 2000000 ? 15 :
                             kv.Key.Population >= 800000 ? 10 :
                             kv.Key.Population >= 300000 ? 5 :
                             kv.Key.Population >= 100000 ? 3 : 1;
                    st.Vps.Add(new KeyValuePair<int, int>(kv.Value, vp));
                    st.VpNames[kv.Value] = kv.Key.Name;
                }
            }
            if (st.Vps.Count == 0 && bestHub != null)
            {
                int vp = st.Manpower >= 6000000 ? 10 : (st.Manpower >= 2500000 ? 5 : (st.Manpower >= 900000 ? 3 : 1));
                st.Vps.Add(new KeyValuePair<int, int>(bestHub.Id, vp));
                st.VpNames[bestHub.Id] = name;
            }

            // State category & buildings proportional to 1980 manpower
            if (st.Manpower >= 8000000) { st.Category = "megalopolis"; st.Infra = 4; st.CivFactories = 3; st.MilFactories = 2; st.AirBase = 3; }
            else if (st.Manpower >= 4000000) { st.Category = "metropolis"; st.Infra = 3; st.CivFactories = 2; st.MilFactories = 1; st.AirBase = 2; }
            else if (st.Manpower >= 1800000) { st.Category = "large_city"; st.Infra = 3; st.CivFactories = 2; st.MilFactories = 1; st.AirBase = 2; }
            else if (st.Manpower >= 800000) { st.Category = "city"; st.Infra = 2; st.CivFactories = 1; st.MilFactories = 0; st.AirBase = 1; }
            else if (st.Manpower >= 300000) { st.Category = "town"; st.Infra = 2; st.CivFactories = 1; st.MilFactories = 0; st.AirBase = 0; }
            else { st.Category = "rural"; st.Infra = 1; st.CivFactories = 0; st.MilFactories = 0; st.AirBase = 0; }

            if (bestCoastal != null)
            {
                st.NavalBaseProvId = bestCoastal.Id;
                st.NavalBaseLevel = st.Manpower >= 3000000 ? 4 : (st.Manpower >= 1000000 ? 2 : 1);
                if (st.Manpower >= 2500000) st.Dockyards = 1;
            }

            st.Provinces.Sort();
            return st;
        }

        static void WriteMapAuxFiles(string modDir, string hoi4Dir, BuiltMap map)
        {
            string mapDir = Path.Combine(modDir, "map");
            Directory.CreateDirectory(mapDir);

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
            File.WriteAllText(Path.Combine(mapDir, "buildings.txt"), "", Utf8NoBom);
            File.WriteAllText(Path.Combine(mapDir, "unitstacks.txt"), "", Utf8NoBom);
            File.WriteAllText(Path.Combine(mapDir, "weatherpositions.txt"), "", Utf8NoBom);

            // Copy vanilla map helper files (colors.txt, seasons.txt, cities.txt) safely
            foreach (string fn in new[] { "colors.txt", "seasons.txt", "cities.txt" })
            {
                string src = Path.Combine(hoi4Dir, "map", fn);
                if (File.Exists(src)) File.Copy(src, Path.Combine(mapDir, fn), true);
            }
        }

        static void WriteBuildingsTxt(string modDir, BuiltMap map, List<StateRecord> states)
        {
            var sb = new StringBuilder(1 << 20);
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var provToState = new Dictionary<int, StateRecord>();
            foreach (var st in states)
            {
                foreach (int pid in st.Provinces) provToState[pid] = st;
            }

            foreach (var st in states)
            {
                if (st.Provinces.Count == 0) continue;
                int mainPid = st.Vps.Count > 0 ? st.Vps[0].Key : st.Provinces[0];
                var mainP = map.Provinces[mainPid - 1];
                int mpx = mainP.SampleX, mpy = mainP.SampleY;
                if (map.ProvMap[ClampY(mpy) * BuiltMap.W + ClampX(mpx)] != mainPid) { mpx = ClampX((int)mainP.CenterX); mpy = ClampY((int)mainP.CenterY); }
                double mx = mpx + 0.5;
                double mz = BuiltMap.H - (mpy + 0.5);
                double mh = Math.Max(9.6, map.Height[ClampY(mpy) * BuiltMap.W + ClampX(mpx)] / 10.0);

                // Standard state-level building spawns (guaranteed inside province land!)
                for (int i = 0; i < 3; i++)
                {
                    var p = map.Provinces[st.Provinces[i % st.Provinces.Count] - 1];
                    double px = p.SampleX + 0.5, pz = BuiltMap.H - (p.SampleY + 0.5);
                    double ph = Math.Max(9.6, map.Height[ClampY(p.SampleY) * BuiltMap.W + ClampX(p.SampleX)] / 10.0);
                    sb.AppendFormat(inv, "{0};arms_factory;{1:F2};{2:F2};{3:F2};0.00;0\n", st.Id, px, ph, pz);
                    sb.AppendFormat(inv, "{0};industrial_complex;{1:F2};{2:F2};{3:F2};0.50;0\n", st.Id, px, ph, pz);
                    sb.AppendFormat(inv, "{0};bunker;{1:F2};{2:F2};{3:F2};0.00;0\n", st.Id, px, ph, pz);
                    sb.AppendFormat(inv, "{0};anti_air_building;{1:F2};{2:F2};{3:F2};0.00;0\n", st.Id, px, ph, pz);
                }
                sb.AppendFormat(inv, "{0};air_base;{1:F2};{2:F2};{3:F2};0.00;0\n", st.Id, mx, mh, mz);
                sb.AppendFormat(inv, "{0};supply_node;{1:F2};{2:F2};{3:F2};0.00;0\n", st.Id, mx, mh, mz);
                sb.AppendFormat(inv, "{0};radar_station;{1:F2};{2:F2};{3:F2};0.00;0\n", st.Id, mx, mh, mz);
                sb.AppendFormat(inv, "{0};fuel_silo;{1:F2};{2:F2};{3:F2};0.00;0\n", st.Id, mx, mh, mz);
                sb.AppendFormat(inv, "{0};synthetic_refinery;{1:F2};{2:F2};{3:F2};0.00;0\n", st.Id, mx, mh, mz);
                sb.AppendFormat(inv, "{0};nuclear_reactor_spawn;{1:F2};{2:F2};{3:F2};0.00;0\n", st.Id, mx, mh, mz);
                sb.AppendFormat(inv, "{0};rocket_site_spawn;{1:F2};{2:F2};{3:F2};0.00;0\n", st.Id, mx, mh, mz);

                // Emit naval_base_spawn + coastal_bunker + dockyard for EVERY coastal land province (guaranteed inside land!)
                bool wroteDock = false;
                foreach (int pid in st.Provinces)
                {
                    var p = map.Provinces[pid - 1];
                    if (!p.IsCoastal) continue;
                    int seaId = 0;
                    foreach (int nb in p.Neighbors)
                    {
                        if (map.Provinces[nb - 1].IsSea) { seaId = nb; break; }
                    }
                    if (seaId <= 0) continue;
                    double px = p.SampleX + 0.5, pz = BuiltMap.H - (p.SampleY + 0.5);
                    sb.AppendFormat(inv, "{0};naval_base_spawn;{1:F2};9.50;{2:F2};0.00;{3}\n", st.Id, px, pz, seaId);
                    sb.AppendFormat(inv, "{0};coastal_bunker;{1:F2};9.50;{2:F2};0.00;0\n", st.Id, px, pz);
                    if (!wroteDock)
                    {
                        sb.AppendFormat(inv, "{0};dockyard;{1:F2};9.50;{2:F2};0.00;0\n", st.Id, px, pz);
                        wroteDock = true;
                    }
                }
            }
            // Write populated map/unitstacks.txt (1 valid entry per province so unit/VP stack renderer never sees an empty file!)
            var usSb = new StringBuilder(1 << 18);
            var usInv = System.Globalization.CultureInfo.InvariantCulture;
            foreach (var p in map.Provinces)
            {
                if (p.PixelCount == 0) continue;
                double px = p.SampleX + 0.5;
                double pz = BuiltMap.H - (p.SampleY + 0.5);
                double ph = p.IsSea ? 9.50 : Math.Max(9.60, map.Height[ClampY(p.SampleY) * BuiltMap.W + ClampX(p.SampleX)] / 10.0);
                usSb.AppendFormat(usInv, "{0};0;{1:F2};{2:F2};{3:F2};0.00;0.00\n", p.Id, px, ph, pz);
            }
            File.WriteAllText(Path.Combine(modDir, "map", "unitstacks.txt"), usSb.ToString().TrimEnd('\r', '\n'), Utf8NoBom);

            // Strip trailing newline to avoid Clausewitz "invalid arguments count." on empty last line!
            File.WriteAllText(Path.Combine(modDir, "map", "buildings.txt"), sb.ToString().TrimEnd('\r', '\n'), Utf8NoBom);
        }

        static int ClampX(int x) { return x < 0 ? 0 : (x >= BuiltMap.W ? BuiltMap.W - 1 : x); }
        static int ClampY(int y) { return y < 0 ? 0 : (y >= BuiltMap.H ? BuiltMap.H - 1 : y); }

        static void WriteStates(string modDir, List<StateRecord> states, Dictionary<int, CountryRecord> countryByIdx)
        {
            string dir = Path.Combine(modDir, "history", "states");
            Directory.CreateDirectory(dir);
            foreach (var st in states)
            {
                string fname = string.Format("{0}-{1}.txt", st.Id, GeoData.MakeSafeFileName(st.Name));
                var sb = new StringBuilder();
                sb.AppendLine("state={");
                sb.AppendFormat("\tid={0}\n", st.Id);
                sb.AppendFormat("\tname=\"STATE_{0}\"\n", st.Id);
                sb.AppendFormat("\tmanpower = {0}\n", st.Manpower);
                sb.AppendFormat("\tstate_category = {0}\n", st.Category);
                if (st.Steel + st.Oil + st.Rubber + st.Tungsten + st.Aluminium + st.Chromium > 0)
                {
                    sb.AppendLine("\tresources={");
                    if (st.Oil > 0) sb.AppendFormat("\t\toil={0}\n", st.Oil);
                    if (st.Aluminium > 0) sb.AppendFormat("\t\taluminium={0}\n", st.Aluminium);
                    if (st.Rubber > 0) sb.AppendFormat("\t\trubber={0}\n", st.Rubber);
                    if (st.Tungsten > 0) sb.AppendFormat("\t\ttungsten={0}\n", st.Tungsten);
                    if (st.Steel > 0) sb.AppendFormat("\t\tsteel={0}\n", st.Steel);
                    if (st.Chromium > 0) sb.AppendFormat("\t\tchromium={0}\n", st.Chromium);
                    sb.AppendLine("\t}");
                }
                sb.AppendLine("\thistory={");
                sb.AppendFormat("\t\towner = {0}\n", st.OwnerTag);
                sb.AppendFormat("\t\tadd_core_of = {0}\n", st.OwnerTag);
                foreach (var vp in st.Vps)
                    sb.AppendFormat("\t\tvictory_points = {{ {0} {1} }}\n", vp.Key, vp.Value);
                sb.AppendLine("\t\tbuildings = {");
                sb.AppendFormat("\t\t\tinfrastructure = {0}\n", st.Infra);
                if (st.CivFactories > 0) sb.AppendFormat("\t\t\tindustrial_complex = {0}\n", st.CivFactories);
                if (st.MilFactories > 0) sb.AppendFormat("\t\t\tarms_factory = {0}\n", st.MilFactories);
                if (st.Dockyards > 0) sb.AppendFormat("\t\t\tdockyard = {0}\n", st.Dockyards);
                if (st.AirBase > 0) sb.AppendFormat("\t\t\tair_base = {0}\n", st.AirBase);
                if (st.NavalBaseProvId > 0)
                {
                    sb.AppendFormat("\t\t\t{0} = {{\n\t\t\t\tnaval_base = {1}\n\t\t\t}}\n", st.NavalBaseProvId, st.NavalBaseLevel);
                }
                sb.AppendLine("\t\t}");
                sb.AppendLine("\t}");
                sb.Append("\tprovinces={ ");
                foreach (int pid in st.Provinces) sb.Append(pid).Append(' ');
                sb.AppendLine("}");
                sb.AppendLine("\tlocal_supplies=0.0");
                sb.AppendLine("}");
                File.WriteAllText(Path.Combine(dir, fname), sb.ToString(), Utf8NoBom);
            }
        }

        static void WriteRailwaysAndSupply(string modDir, BuiltMap map, List<StateRecord> states, DesiaData data)
        {
            string mapDir = Path.Combine(modDir, "map");
            var supplyNodes = new HashSet<int>();
            var countryHubs = new Dictionary<int, List<int>>();
            foreach (var c in data.Countries)
            {
                if (c.CapitalProvId > 0)
                {
                    supplyNodes.Add(c.CapitalProvId);
                    countryHubs[c.ColorIndex] = new List<int> { c.CapitalProvId };
                }
            }
            foreach (var st in states)
            {
                if (st.Vps.Count > 0 && st.Manpower >= 1800000)
                {
                    int vp = st.Vps[0].Key;
                    supplyNodes.Add(vp);
                    List<int> list;
                    if (!countryHubs.TryGetValue(st.OwnerIdx, out list)) { list = new List<int>(); countryHubs[st.OwnerIdx] = list; }
                    if (!list.Contains(vp)) list.Add(vp);
                }
            }
            var snSb = new StringBuilder();
            var sortedNodes = new List<int>(supplyNodes);
            sortedNodes.Sort();
            foreach (int pid in sortedNodes) snSb.AppendFormat("1 {0}\n", pid);
            File.WriteAllText(Path.Combine(mapDir, "supply_nodes.txt"), snSb.ToString(), Utf8NoBom);

            // Connect each country's hubs to its capital via valid land-province BFS (guaranteed valid HOI4 railway paths!)
            var railSb = new StringBuilder();
            foreach (var c in data.Countries)
            {
                List<int> hubs;
                if (!countryHubs.TryGetValue(c.ColorIndex, out hubs) || hubs.Count < 2) continue;
                int cap = hubs[0];
                for (int i = 1; i < hubs.Count; i++)
                {
                    var path = FindLandPath(map, cap, hubs[i], c.ColorIndex, 80);
                    if (path != null && path.Count >= 2)
                    {
                        railSb.Append("2 ").Append(path.Count);
                        foreach (int p in path) railSb.Append(' ').Append(p);
                        railSb.Append('\n');
                    }
                }
            }
            File.WriteAllText(Path.Combine(mapDir, "railways.txt"), railSb.ToString(), Utf8NoBom);
        }

        static List<int> FindLandPath(BuiltMap map, int start, int goal, int countryIdx, int maxDepth)
        {
            if (start == goal) return null;
            var prev = new Dictionary<int, int>();
            var depth = new Dictionary<int, int>();
            var q = new Queue<int>();
            prev[start] = -1;
            depth[start] = 0;
            q.Enqueue(start);
            while (q.Count > 0)
            {
                int u = q.Dequeue();
                int d = depth[u];
                if (d >= maxDepth) continue;
                foreach (int v in map.Provinces[u - 1].Neighbors)
                {
                    if (prev.ContainsKey(v)) continue;
                    var pv = map.Provinces[v - 1];
                    if (pv.IsSea || pv.IsLake || pv.CountryIdx != countryIdx) continue;
                    prev[v] = u;
                    depth[v] = d + 1;
                    if (v == goal)
                    {
                        var path = new List<int>();
                        int cur = goal;
                        while (cur != -1) { path.Add(cur); cur = prev[cur]; }
                        path.Reverse();
                        return path;
                    }
                    q.Enqueue(v);
                }
            }
            return null;
        }

        static Dictionary<int, string> WriteStrategicRegionsAndSupplyAreas(string modDir, BuiltMap map, List<StateRecord> states)
        {
            string srDir = Path.Combine(modDir, "map", "strategicregions");
            string saDir = Path.Combine(modDir, "map", "supplyareas");
            Directory.CreateDirectory(srDir);
            Directory.CreateDirectory(saDir);

            // 1. Land strategic regions: grouped BY WHOLE STATE (so ZERO states ever split across 2 strategic regions!)
            var groups = new Dictionary<string, List<int>>();
            var isSeaGroup = new Dictionary<string, bool>();
            var lakeAndAssigned = new HashSet<int>();

            foreach (var st in states)
            {
                int gx = Math.Min(7, Math.Max(0, (int)(st.CenterX / BuiltMap.W * 8)));
                int gy = Math.Min(3, Math.Max(0, (int)(st.CenterY / BuiltMap.H * 4)));
                string key = "LAND_" + gx + "_" + gy;
                List<int> list;
                if (!groups.TryGetValue(key, out list)) { list = new List<int>(); groups[key] = list; isSeaGroup[key] = false; }
                foreach (int pid in st.Provinces)
                {
                    list.Add(pid);
                    lakeAndAssigned.Add(pid);
                }
            }

            // 2. Sea strategic regions: bucket by 8x4 grid, THEN split each bucket into 4-adjacent CONNECTED sea components (ZERO fractioned naval regions!)
            var seaBuckets = new Dictionary<string, HashSet<int>>();
            var allSeaSet = new HashSet<int>();
            foreach (var p in map.Provinces)
            {
                if (p.PixelCount == 0 || !p.IsSea) continue;
                allSeaSet.Add(p.Id);
                int gx = Math.Min(7, Math.Max(0, (int)(p.CenterX / BuiltMap.W * 8)));
                int gy = Math.Min(3, Math.Max(0, (int)(p.CenterY / BuiltMap.H * 4)));
                string key = "SEA_" + gx + "_" + gy;
                HashSet<int> set;
                if (!seaBuckets.TryGetValue(key, out set)) { set = new HashSet<int>(); seaBuckets[key] = set; }
                set.Add(p.Id);
            }

            var seaKeys = new List<string>(seaBuckets.Keys);
            seaKeys.Sort();
            var seaAssigned = new HashSet<int>();
            var orphanSeaProvs = new List<int>();
            var validSeaRegions = new List<KeyValuePair<string, List<int>>>();

            foreach (string key in seaKeys)
            {
                var set = seaBuckets[key];
                var vis = new HashSet<int>();
                int subIdx = 0;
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
                        {
                            if (set.Contains(nb) && vis.Add(nb)) q.Enqueue(nb);
                        }
                    }
                    if (comp.Count >= 3)
                    {
                        subIdx++;
                        validSeaRegions.Add(new KeyValuePair<string, List<int>>(key + "_" + subIdx, comp));
                        foreach (int id in comp) seaAssigned.Add(id);
                    }
                    else
                    {
                        foreach (int id in comp) orphanSeaProvs.Add(id);
                    }
                }
            }
            // Attach tiny 1-2 province coastal sea pockets to an adjacent sea strategic region (keeps every naval region connected!)
            var provToSeaReg = new Dictionary<int, int>();
            for (int i = 0; i < validSeaRegions.Count; i++)
                foreach (int id in validSeaRegions[i].Value) provToSeaReg[id] = i;

            bool progress = true;
            while (progress && orphanSeaProvs.Count > 0)
            {
                progress = false;
                for (int i = orphanSeaProvs.Count - 1; i >= 0; i--)
                {
                    int oid = orphanSeaProvs[i];
                    int target = -1;
                    foreach (int nb in map.Provinces[oid - 1].Neighbors)
                    {
                        int ri;
                        if (provToSeaReg.TryGetValue(nb, out ri)) { target = ri; break; }
                    }
                    if (target >= 0)
                    {
                        validSeaRegions[target].Value.Add(oid);
                        provToSeaReg[oid] = target;
                        seaAssigned.Add(oid);
                        orphanSeaProvs.RemoveAt(i);
                        progress = true;
                    }
                }
            }
            // Any truly landlocked isolated sea pocket stays as its own small region
            int isoIdx = 0;
            foreach (int oid in orphanSeaProvs)
            {
                isoIdx++;
                validSeaRegions.Add(new KeyValuePair<string, List<int>>("SEA_4_2_ISO" + isoIdx, new List<int> { oid }));
            }
            foreach (var kv in validSeaRegions)
            {
                groups[kv.Key] = kv.Value;
                isSeaGroup[kv.Key] = true;
            }

            // 3. Assign any lake provinces to the nearest land strategic region (keeps them off sea regions!)
            foreach (var p in map.Provinces)
            {
                if (p.PixelCount == 0 || !p.IsLake || lakeAndAssigned.Contains(p.Id)) continue;
                int gx = Math.Min(7, Math.Max(0, (int)(p.CenterX / BuiltMap.W * 8)));
                int gy = Math.Min(3, Math.Max(0, (int)(p.CenterY / BuiltMap.H * 4)));
                string key = "LAND_" + gx + "_" + gy;
                if (!groups.ContainsKey(key))
                {
                    // Pick first existing land group
                    foreach (var gk in groups.Keys) { if (!isSeaGroup[gk]) { key = gk; break; } }
                }
                groups[key].Add(p.Id);
            }

            var regionNames = new Dictionary<int, string>();
            var gKeys = new List<string>(groups.Keys);
            gKeys.Sort();
            var wpSb = new StringBuilder();
            int srId = 1;
            foreach (string key in gKeys)
            {
                var provs = groups[key];
                if (provs.Count == 0) continue;
                provs.Sort();
                bool sea = isSeaGroup[key];
                var parts = key.Split('_');
                int gx = int.Parse(parts[1]), gy = int.Parse(parts[2]);
                string latName = gy == 0 ? "Far North" : gy == 1 ? "North" : gy == 2 ? "South" : "Far South";
                string lonName = gx <= 1 ? "West" : gx <= 3 ? "Central-West" : gx <= 5 ? "Central-East" : "East";
                string rName = (sea ? "Desian Sea " : "Desian Sector ") + latName + " " + lonName + (parts.Length >= 4 && parts[3] != "1" ? " " + parts[3] : "");
                regionNames[srId] = rName;

                // Compute weather position for this strategic region (HOI4 y is flipped bottom-up!)
                double sx = 0, sy = 0; int sc = 0;
                foreach (int pid in provs) { var p = map.Provinces[pid - 1]; sx += p.CenterX; sy += p.CenterY; sc++; }
                if (sc > 0)
                    wpSb.AppendFormat(System.Globalization.CultureInfo.InvariantCulture, "{0};{1:F2};9.90;{2:F2};small\n", srId, sx / sc, BuiltMap.H - (sy / sc));

                var sb = new StringBuilder();
                sb.AppendLine("strategic_region={");
                sb.AppendFormat("\tid={0}\n", srId);
                sb.AppendFormat("\tname=\"STRATEGICREGION_{0}\"\n", srId);
                sb.Append("\tprovinces={ ");
                foreach (int pid in provs) sb.Append(pid).Append(' ');
                sb.AppendLine("}");
                if (sea) sb.AppendLine("\tnaval_terrain=water_deep_ocean");
                sb.AppendLine("\tweather={");
                // Exact HOI4 12-month day.month weather periods (zero gaps, zero overlaps!)
                int[] monthDays = { 30, 27, 30, 29, 30, 29, 30, 30, 29, 30, 29, 30 };
                double baseTemp = gy == 0 ? -4 : gy == 1 ? 10 : gy == 2 ? 16 : 6;
                for (int m = 0; m < 12; m++)
                {
                    double seasonal = Math.Cos((m - 6) * Math.PI / 6.0) * (gy == 0 ? 11.0 : gy == 1 ? 9.0 : gy == 2 ? -5.0 : -7.0);
                    double lo = baseTemp + seasonal - 4.0;
                    double hi = lo + 10.0;
                    sb.AppendLine("\t\tperiod={");
                    sb.AppendFormat("\t\t\tbetween={{ 0.{0} {1}.{0} }}\n", m, monthDays[m]);
                    sb.AppendFormat("\t\t\ttemperature={{ {0:F1} {1:F1} }}\n", lo, hi);
                    sb.AppendLine("\t\t\tno_phenomenon=0.650");
                    sb.AppendLine("\t\t\train_light=0.250");
                    sb.AppendLine("\t\t\train_heavy=0.050");
                    sb.AppendLine(lo < 1.0 ? "\t\t\tsnow=0.200" : "\t\t\tsnow=0.000");
                    sb.AppendLine("\t\t\tblizzard=0.000");
                    sb.AppendLine("\t\t\tarctic_water=0.000");
                    sb.AppendLine("\t\t\tmud=0.050");
                    sb.AppendLine("\t\t\tsandstorm=0.000");
                    sb.AppendLine("\t\t\tmin_snow_level=0.000");
                    sb.AppendLine("\t\t}");
                }
                sb.AppendLine("\t}");
                sb.AppendLine("}");
                File.WriteAllText(Path.Combine(srDir, srId + "-" + GeoData.MakeSafeFileName(rName) + ".txt"), sb.ToString(), Utf8NoBom);
                srId++;
            }

            // Supply areas (legacy clean mapping: 1 per group of ~4 states)
            var saGroups = new Dictionary<int, List<int>>();
            foreach (var st in states)
            {
                int bucket = (st.Id - 1) / 4 + 1;
                List<int> list;
                if (!saGroups.TryGetValue(bucket, out list)) { list = new List<int>(); saGroups[bucket] = list; }
                list.Add(st.Id);
            }
            foreach (var kv in saGroups)
            {
                var sb = new StringBuilder();
                sb.AppendLine("supply_area={");
                sb.AppendFormat("\tid={0}\n", kv.Key);
                sb.AppendFormat("\tname=\"SUPPLYAREA_{0}\"\n", kv.Key);
                sb.AppendLine("\tvalue=12");
                sb.Append("\tstates={ ");
                foreach (int sid in kv.Value) sb.Append(sid).Append(' ');
                sb.AppendLine("}");
                sb.AppendLine("}");
                File.WriteAllText(Path.Combine(saDir, kv.Key + "-SupplyArea.txt"), sb.ToString(), Utf8NoBom);
            }
            // Write populated map/weatherpositions.txt (eliminates empty warning!)
            File.WriteAllText(Path.Combine(modDir, "map", "weatherpositions.txt"), wpSb.ToString(), Utf8NoBom);
            return regionNames;
        }

        static void WriteCountries(string modDir, DesiaData data, List<StateRecord> states)
        {
            string tagsDir = Path.Combine(modDir, "common", "country_tags");
            string ccDir = Path.Combine(modDir, "common", "countries");
            string histDir = Path.Combine(modDir, "history", "countries");
            Directory.CreateDirectory(tagsDir);
            Directory.CreateDirectory(ccDir);
            Directory.CreateDirectory(histDir);

            var tagSb = new StringBuilder();
            var colSb = new StringBuilder();
            var usedFileNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var c in data.Countries)
            {
                if (c.CapitalStateId <= 0) continue; // skip any country with zero land pixels
                string fn = c.SafeName;
                if (!usedFileNames.Add(fn)) fn = c.SafeName + "_" + c.Tag;
                tagSb.AppendFormat("{0} = \"countries/{1}.txt\"\n", c.Tag, fn);

                string gfx = c.Continent == "north_america" || c.Continent == "south_america" ? "western_european_gfx" :
                             c.Continent == "asia" ? "eastern_european_gfx" : "western_european_gfx";
                string gfx2d = "western_european_2d";
                File.WriteAllText(Path.Combine(ccDir, fn + ".txt"),
                    string.Format("graphical_culture = {0}\ngraphical_culture_2d = {1}\ncolor = rgb {{ {2} {3} {4} }}\n", gfx, gfx2d, c.R, c.G, c.B),
                    Utf8NoBom);

                colSb.AppendFormat("{0} = {{\n\tcolor = rgb {{ {1} {2} {3} }}\n\tcolor_ui = rgb {{ {4} {5} {6} }}\n}}\n",
                    c.Tag, c.R, c.G, c.B,
                    Math.Min(255, c.R + 24), Math.Min(255, c.G + 24), Math.Min(255, c.B + 24));

                // 1980 country history (clean v1.20.2.1 syntax)
                int research = c.TotalManpower > 40000000 ? 4 : c.TotalManpower > 10000000 ? 3 : 2;
                int convoys = c.TotalManpower > 30000000 ? 120 : 40;
                int pDem = c.Ideology == "democratic" ? 55 : 15;
                int pCom = c.Ideology == "communism" ? 55 : 15;
                int pFas = c.Ideology == "fascism" ? 55 : 10;
                int pNeu = 100 - pDem - pCom - pFas;

                var hSb = new StringBuilder();
                hSb.AppendFormat("capital = {0}\n", c.CapitalStateId);
                hSb.AppendFormat("set_research_slots = {0}\n", research);
                hSb.AppendFormat("set_convoys = {0}\n", convoys);
                hSb.AppendLine("set_stability = 0.65");
                hSb.AppendLine("set_war_support = 0.35");
                hSb.AppendLine("set_politics = {");
                hSb.AppendFormat("\truling_party = {0}\n", c.Ideology);
                hSb.AppendLine("\tlast_election = \"1976.11.2\"");
                hSb.AppendLine("\telection_frequency = 48");
                hSb.AppendFormat("\telections_allowed = {0}\n", c.Ideology == "democratic" ? "yes" : "no");
                hSb.AppendLine("}");
                hSb.AppendLine("set_popularities = {");
                hSb.AppendFormat("\tdemocratic = {0}\n\tcommunism = {1}\n\tfascism = {2}\n\tneutrality = {3}\n", pDem, pCom, pFas, pNeu);
                hSb.AppendLine("}");
                hSb.AppendLine("set_technology = {");
                hSb.AppendLine("\tinfantry_weapons = 1");
                hSb.AppendLine("\tinfantry_weapons1 = 1");
                hSb.AppendLine("\ttech_support = 1");
                hSb.AppendLine("\ttech_trucks = 1");
                hSb.AppendLine("\tgw_artillery = 1");
                hSb.AppendLine("}");
                File.WriteAllText(Path.Combine(histDir, c.Tag + " - " + fn + ".txt"), hSb.ToString(), Utf8NoBom);
            }

            File.WriteAllText(Path.Combine(tagsDir, "00_countries.txt"), tagSb.ToString(), Utf8NoBom);
            File.WriteAllText(Path.Combine(ccDir, "colors.txt"), colSb.ToString(), Utf8NoBom);
        }

        static void WriteDefinesAndBookmark(string modDir, DesiaData data)
        {
            string defDir = Path.Combine(modDir, "common", "defines");
            string bmDir = Path.Combine(modDir, "common", "bookmarks");
            Directory.CreateDirectory(defDir);
            Directory.CreateDirectory(bmDir);

            File.WriteAllText(Path.Combine(defDir, "00_desia_defines.lua"),
@"NDefines.NGame.START_DATE = ""1980.1.1.12""
NDefines.NGame.END_DATE = ""2000.1.1.1""
NDefines.NDiplomacy.TENSION_TIME_SCALE_START_DATE = ""1980.1.1.12""
", Utf8NoBom);

            // Minimal dummy tutorial/tutorial.txt so vanilla Earth tutorial never runs on Desia
            string tutDir = Path.Combine(modDir, "tutorial");
            Directory.CreateDirectory(tutDir);
            File.WriteAllText(Path.Combine(tutDir, "tutorial.txt"), "tutorial = {}\n", Utf8NoBom);

            // Pick top 7 largest active nations for the 1980 bookmark showcase
            var ranked = new List<CountryRecord>();
            foreach (var c in data.Countries) if (c.CapitalStateId > 0) ranked.Add(c);
            ranked.Sort((a, b) => b.TotalManpower.CompareTo(a.TotalManpower));
            int majors = Math.Min(7, ranked.Count);
            string defTag = majors > 0 ? ranked[0].Tag : "HOL";

            var sb = new StringBuilder();
            sb.AppendLine("bookmarks = {");
            sb.AppendLine("\tbookmark = {");
            sb.AppendLine("\t\tname = \"DESIA_1980_NAME\"");
            sb.AppendLine("\t\tdesc = \"DESIA_1980_DESC\"");
            sb.AppendLine("\t\tdate = 1980.1.1.12");
            sb.AppendLine("\t\tpicture = \"GFX_select_date_1936\"");
            sb.AppendFormat("\t\tdefault_country = \"{0}\"\n", defTag);
            sb.AppendLine("\t\tdefault = yes");
            for (int i = 0; i < majors; i++)
            {
                var c = ranked[i];
                sb.AppendFormat("\t\t\"{0}\" = {{\n\t\t\thistory = \"{0}_DESIA_1980_DESC\"\n\t\t\tideology = {1}\n\t\t}}\n", c.Tag, c.Ideology);
            }
            sb.AppendLine("\t\t\"---\" = {");
            sb.AppendLine("\t\t\thistory = \"OTHER_DESIA_1980_DESC\"");
            sb.AppendLine("\t\t}");
            sb.AppendLine("\t}");
            sb.AppendLine("}");
            File.WriteAllText(Path.Combine(bmDir, "desia_1980.txt"), sb.ToString(), Utf8NoBom);
        }

        static void WriteFlags(string modDir, DesiaData data)
        {
            string fLarge = Path.Combine(modDir, "gfx", "flags");
            string fMed = Path.Combine(fLarge, "medium");
            string fSmall = Path.Combine(fLarge, "small");
            Directory.CreateDirectory(fLarge);
            Directory.CreateDirectory(fMed);
            Directory.CreateDirectory(fSmall);

            foreach (var c in data.Countries)
            {
                if (c.CapitalStateId <= 0) continue;
                var lBuf = RenderFlag(82, 52, c);
                var mBuf = RenderFlag(41, 26, c);
                var sBuf = RenderFlag(10, 7, c);
                foreach (string suffix in new[] { "", "_democratic", "_communism", "_fascism", "_neutrality" })
                {
                    BmpDdsTga.WriteTga32(Path.Combine(fLarge, c.Tag + suffix + ".tga"), 82, 52, lBuf);
                    BmpDdsTga.WriteTga32(Path.Combine(fMed, c.Tag + suffix + ".tga"), 41, 26, mBuf);
                    BmpDdsTga.WriteTga32(Path.Combine(fSmall, c.Tag + suffix + ".tga"), 10, 7, sBuf);
                }
            }
        }

        static byte[] RenderFlag(int w, int h, CountryRecord c)
        {
            var buf = new byte[w * h * 4];
            double lum = 0.299 * c.R + 0.587 * c.G + 0.114 * c.B;
            byte aR = lum > 140 ? (byte)32 : (byte)242;
            byte aG = lum > 140 ? (byte)38 : (byte)238;
            byte aB = lum > 140 ? (byte)48 : (byte)222;
            byte dR = (byte)Math.Max(0, c.R * 0.55);
            byte dG = (byte)Math.Max(0, c.G * 0.55);
            byte dB = (byte)Math.Max(0, c.B * 0.55);
            int pattern = c.ColorIndex % 5;

            for (int y = 0; y < h; y++)
            {
                double ny = (y + 0.5) / h;
                for (int x = 0; x < w; x++)
                {
                    double nx = (x + 0.5) / w;
                    byte r = c.R, g = c.G, b = c.B;
                    if (pattern == 0) // Horizontal tricolor
                    {
                        if (ny > 0.33 && ny < 0.67) { r = aR; g = aG; b = aB; }
                        else if (ny >= 0.67) { r = dR; g = dG; b = dB; }
                    }
                    else if (pattern == 1) // Nordic cross
                    {
                        if (Math.Abs(nx - 0.36) < 0.08 || Math.Abs(ny - 0.5) < 0.12) { r = aR; g = aG; b = aB; }
                    }
                    else if (pattern == 2) // Vertical tricolor
                    {
                        if (nx > 0.33 && nx < 0.67) { r = aR; g = aG; b = aB; }
                        else if (nx >= 0.67) { r = dR; g = dG; b = dB; }
                    }
                    else if (pattern == 3) // Diagonal band + canton
                    {
                        if (Math.Abs((nx - ny * 0.9) - 0.05) < 0.11) { r = aR; g = aG; b = aB; }
                        else if (nx < 0.4 && ny < 0.45) { r = dR; g = dG; b = dB; }
                    }
                    else // Disc in center over horizontal bicolor
                    {
                        if (ny > 0.5) { r = dR; g = dG; b = dB; }
                        double dx = (nx - 0.5) * 1.55, dy = ny - 0.5;
                        if (dx * dx + dy * dy < 0.065) { r = aR; g = aG; b = aB; }
                    }
                    int i = (y * w + x) * 4;
                    buf[i + 0] = b; buf[i + 1] = g; buf[i + 2] = r; buf[i + 3] = 255;
                }
            }
            return buf;
        }

        static void WriteLocalisation(string modDir, DesiaData data, List<StateRecord> states, Dictionary<int, string> regionNames)
        {
            string locDir = Path.Combine(modDir, "localisation", "english", "replace");
            Directory.CreateDirectory(locDir);

            // Countries
            var csb = new StringBuilder();
            csb.AppendLine("l_english:");
            foreach (var c in data.Countries)
            {
                if (c.CapitalStateId <= 0) continue;
                string nm = Esc(c.Name);
                csb.AppendFormat(" {0}:0 \"{1}\"\n", c.Tag, nm);
                csb.AppendFormat(" {0}_DEF:0 \"{1}\"\n", c.Tag, nm);
                csb.AppendFormat(" {0}_ADJ:0 \"{1}\"\n", c.Tag, nm);
                foreach (string id in new[] { "democratic", "communism", "fascism", "neutrality" })
                {
                    csb.AppendFormat(" {0}_{1}:0 \"{2}\"\n", c.Tag, id, nm);
                    csb.AppendFormat(" {0}_{1}_DEF:0 \"{2}\"\n", c.Tag, id, nm);
                    csb.AppendFormat(" {0}_{1}_ADJ:0 \"{2}\"\n", c.Tag, id, nm);
                }
                csb.AppendFormat(" {0}_DESIA_1980_DESC:0 \"{1} enters 1980 at a crossroads in Desian world affairs.\"\n", c.Tag, nm);
            }
            File.WriteAllText(Path.Combine(locDir, "desia_countries_l_english.yml"), csb.ToString(), Utf8Bom);

            // States & Victory Points
            var ssb = new StringBuilder();
            var vsb = new StringBuilder();
            ssb.AppendLine("l_english:");
            vsb.AppendLine("l_english:");
            foreach (var st in states)
            {
                ssb.AppendFormat(" STATE_{0}:0 \"{1}\"\n", st.Id, Esc(st.Name));
                foreach (var kv in st.VpNames)
                    vsb.AppendFormat(" VICTORY_POINTS_{0}:0 \"{1}\"\n", kv.Key, Esc(kv.Value));
            }
            File.WriteAllText(Path.Combine(locDir, "desia_states_l_english.yml"), ssb.ToString(), Utf8Bom);
            File.WriteAllText(Path.Combine(locDir, "desia_vp_l_english.yml"), vsb.ToString(), Utf8Bom);

            // Strategic regions
            var rsb = new StringBuilder();
            rsb.AppendLine("l_english:");
            foreach (var kv in regionNames)
                rsb.AppendFormat(" STRATEGICREGION_{0}:0 \"{1}\"\n", kv.Key, Esc(kv.Value));
            File.WriteAllText(Path.Combine(locDir, "desia_strategic_regions_l_english.yml"), rsb.ToString(), Utf8Bom);

            // Bookmarks
            var bsb = new StringBuilder();
            bsb.AppendLine("l_english:");
            bsb.AppendLine(" DESIA_1980_NAME:0 \"Desia 1980\"");
            bsb.AppendLine(" DESIA_1980_DESC:0 \"The year is 1980. Across four continents and fifty-two sovereign nations, Desia stands poised between diplomacy, industry, and global conflict.\"");
            bsb.AppendLine(" OTHER_DESIA_1980_DESC:0 \"Play as any of the nations across the world of Desia.\"");
            File.WriteAllText(Path.Combine(locDir, "desia_bookmarks_l_english.yml"), bsb.ToString(), Utf8Bom);
        }

        static string Esc(string s)
        {
            return (s ?? "").Replace("\\", "\\\\").Replace("\"", "'").Replace("\r", " ").Replace("\n", " ");
        }

        static void WriteModDescriptors(string modDir, string modFileOut)
        {
            string body =
@"version=""0.1.0""
tags={
	""Alternative History""
	""Map""
	""Total Conversion""
}
name=""Desia 1980""
supported_version=""1.20.*""
replace_path=""history/states""
replace_path=""history/countries""
replace_path=""history/units""
replace_path=""map/strategicregions""
replace_path=""map/supplyareas""
replace_path=""common/bookmarks""
replace_path=""common/country_tags""
";
            File.WriteAllText(Path.Combine(modDir, "descriptor.mod"), body, Utf8NoBom);
            string fwd = modDir.Replace('\\', '/');
            if (fwd.Length >= 2 && fwd[1] == ':') fwd = char.ToUpperInvariant(fwd[0]) + fwd.Substring(1);
            File.WriteAllText(modFileOut, body + "path=\"" + fwd + "\"\n", Utf8NoBom);
        }
    }
}
