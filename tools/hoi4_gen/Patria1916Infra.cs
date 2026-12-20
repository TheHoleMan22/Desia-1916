using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Web.Script.Serialization;

namespace DesiaHoi4Gen
{
    static partial class Patria1916Builder
    {
        // January 1, 1916 cutoff on Desia's monthly timeline (m=0 -> 1798-01, m=1415 -> 1915-12, m=1416 -> 1916-01)
        const int GisCutoff1916M = 1416;

        class Gis1916InfraResult
        {
            public Dictionary<long, int> RailEdges = new Dictionary<long, int>(); // packed (minPid,maxPid) -> level 1..3
            public HashSet<int> RailProvSet = new HashSet<int>();
            public Dictionary<int, double> StateRailKm = new Dictionary<int, double>();
            public Dictionary<int, double> StateRoadLaneKm = new Dictionary<int, double>();
            public HashSet<int> MajorRailJunctions = new HashSet<int>();
            public int RailSegsOpen, RailSegsMapped, RailDoubleCount, RailTripleCount;
            public double RailKmTotal;
            public int RoadSegsOpen;
            public double RoadKmTotal;
            public Dictionary<int, int> StateEnergy1916 = new Dictionary<int, int>(); // stateId -> count of 1916 energy assets (coal/oil/hydro/refinery)
            public Dictionary<int, int> StateShipyardScore = new Dictionary<int, int>(); // stateId -> weighted shipyard score (from 23 real 1916 shipyards)
            public Dictionary<int, int> StateCoal1916 = new Dictionary<int, int>();
            public Dictionary<int, int> StateRefinery1916 = new Dictionary<int, int>();
            public int PortsOpen, PortsPlaced, NavalPortsPlaced, ShipyardsPlaced;
            public int EnergyAssetsOpen, EnergyAssetsPlaced;
            public int AirfieldsOpen, AirfieldsPlaced;
        }

        static string UnpackGzipJs(string path)
        {
            string t = File.ReadAllText(path, Encoding.UTF8);
            int q1 = t.IndexOf('"') + 1;
            int q2 = t.LastIndexOf('"');
            byte[] gz = Convert.FromBase64String(t.Substring(q1, q2 - q1));
            using (var ms = new MemoryStream(gz))
            using (var gzs = new GZipStream(ms, CompressionMode.Decompress))
            using (var sr = new StreamReader(gzs, Encoding.UTF8))
                return sr.ReadToEnd();
        }

        static int WorldToMapX(double wx) { return (int)Math.Round(wx * BuiltMap.WorldPixW / BuiltMap.WorldW + BuiltMap.PadX); }
        static int WorldToMapY(double wy) { return (int)Math.Round(wy * BuiltMap.H / BuiltMap.WorldH); }

        static int FindNearestLandProv(BuiltMap map, int mx, int my, int maxR, bool requireCoastal)
        {
            int w = BuiltMap.W, h = BuiltMap.H;
            if (mx >= 0 && my >= 0 && mx < w && my < h)
            {
                int p0 = map.ProvMap[my * w + mx];
                if (p0 > 0)
                {
                    var pr = map.Provinces[p0 - 1];
                    if (!pr.IsSea && !pr.IsLake && (!requireCoastal || HasAdjacentSea(map, pr)))
                        return p0;
                }
            }
            int bestPid = 0; int bestD2 = int.MaxValue;
            for (int r = 1; r <= maxR; r++)
            {
                for (int dy = -r; dy <= r; dy++)
                {
                    int y = my + dy;
                    if (y < 0 || y >= h) continue;
                    int row = y * w;
                    for (int dx = -r; dx <= r; dx++)
                    {
                        if (Math.Abs(dx) != r && Math.Abs(dy) != r) continue;
                        int x = mx + dx;
                        if (x < 0 || x >= w) continue;
                        int pid = map.ProvMap[row + x];
                        if (pid <= 0) continue;
                        var pr = map.Provinces[pid - 1];
                        if (pr.IsSea || pr.IsLake) continue;
                        if (requireCoastal && !HasAdjacentSea(map, pr)) continue;
                        int d2 = dx * dx + dy * dy;
                        if (d2 < bestD2) { bestD2 = d2; bestPid = pid; }
                    }
                }
                if (bestPid > 0) return bestPid;
            }
            return bestPid;
        }

        static bool HasAdjacentSea(BuiltMap map, ProvinceInfo pr)
        {
            if (!pr.IsCoastal) return false;
            foreach (int nb in pr.Neighbors)
                if (map.Provinces[nb - 1].IsSea) return true;
            return false;
        }

        static long EdgeKey(int a, int b)
        {
            int lo = a < b ? a : b;
            int hi = a < b ? b : a;
            return ((long)lo << 32) | (uint)hi;
        }

        static void AddRailEdge(Gis1916InfraResult res, int a, int b, int level)
        {
            if (a == b || a <= 0 || b <= 0) return;
            long k = EdgeKey(a, b);
            int cur;
            if (!res.RailEdges.TryGetValue(k, out cur) || level > cur)
                res.RailEdges[k] = level;
            res.RailProvSet.Add(a);
            res.RailProvSet.Add(b);
        }

        static List<int> FindShortLandPath(BuiltMap map, int start, int goal, int maxHops)
        {
            if (start == goal) return new List<int> { start };
            var parent = new Dictionary<int, int>();
            var dist = new Dictionary<int, int>();
            var q = new Queue<int>();
            parent[start] = 0; dist[start] = 0; q.Enqueue(start);
            while (q.Count > 0)
            {
                int u = q.Dequeue();
                int d = dist[u];
                if (d >= maxHops) continue;
                foreach (int nb in map.Provinces[u - 1].Neighbors)
                {
                    if (parent.ContainsKey(nb)) continue;
                    var np = map.Provinces[nb - 1];
                    if (np.IsSea || np.IsLake) continue;
                    parent[nb] = u;
                    if (nb == goal)
                    {
                        var path = new List<int>();
                        int cur = goal;
                        while (cur != 0) { path.Add(cur); cur = parent[cur]; }
                        path.Reverse();
                        return path;
                    }
                    dist[nb] = d + 1;
                    q.Enqueue(nb);
                }
            }
            return null;
        }

        static Gis1916InfraResult ApplyGis1916Infrastructure(string workspaceRoot, BuiltMap map, List<State1916> states, Dictionary<string, State1916> caps)
        {
            Console.WriteLine("  Transferring real January 1, 1916 (m <= {0}) DesiaGIS infrastructure ...", GisCutoff1916M);
            var res = new Gis1916InfraResult();
            string pDir = Path.Combine(workspaceRoot, "data", "patria");
            var js = new JavaScriptSerializer { MaxJsonLength = int.MaxValue, RecursionLimit = 128 };

            var provState = new Dictionary<int, State1916>();
            foreach (var st in states)
                foreach (int pid in st.Provinces) provState[pid] = st;

            // --- 1. RAILWAYS (09_rail.part.html) ---
            LoadGisRail1916(Path.Combine(pDir, "09_rail.part.html"), map, provState, js, res);

            // --- 2. ROADS (08_roads.part.html) ---
            LoadGisRoads1916(Path.Combine(pDir, "08_roads.part.html"), map, provState, js, res);

            // --- 3. PORTS / NAVAL BASES / SHIPYARDS (10e_maritime_packed.js) ---
            LoadGisPorts1916(Path.Combine(pDir, "10e_maritime_packed.js"), map, provState, states, js, res);

            // --- 4. AIRFIELDS / AIR STATIONS (10d_aviation_packed.js) ---
            LoadGisAirfields1916(Path.Combine(pDir, "10d_aviation_packed.js"), map, provState, js, res);

            // --- 4b. ENERGY / HEAVY INDUSTRY ASSETS (10f_energy_packed.js, open <= 1916) ---
            LoadGisEnergy1916(Path.Combine(pDir, "10f_energy_packed.js"), map, provState, js, res);

            // --- 5. COMPUTE STATE INFRASTRUCTURE (1..5) BLENDING GIS ROAD+RAIL DENSITY (60%) & NETWORK SCALE (40%) ---
            // Prevents tiny city-states from outranking 26M megacities like Holtania Minoris & Eisenfurt (Griesland)!
            var rawScores = new List<KeyValuePair<State1916, double>>();
            var densList = new List<double>();
            var scaleList = new List<double>();
            var patStates = new List<State1916>();
            foreach (var st in states)
            {
                if (!st.IsPatria) continue;
                int px = 0;
                foreach (int pid in st.Provinces) px += map.Provinces[pid - 1].PixelCount;
                double areaKm2 = Math.Max(4000.0, px * 87.0);
                double rKm = 0; res.StateRailKm.TryGetValue(st.Id, out rKm);
                double rdKm = 0; res.StateRoadLaneKm.TryGetValue(st.Id, out rdKm);
                double combinedKm = rdKm + 1.8 * rKm;
                double dens = Math.Log(1.0 + combinedKm / (areaKm2 / 1000.0));
                double scale = Math.Log(1.0 + combinedKm / 100.0) * 0.65 + Math.Log(1.0 + st.Manpower / 500000.0) * 0.35;
                patStates.Add(st);
                densList.Add(dens);
                scaleList.Add(scale);
            }
            double maxD = 1e-6, maxS = 1e-6;
            foreach (double d in densList) if (d > maxD) maxD = d;
            foreach (double s in scaleList) if (s > maxS) maxS = s;
            for (int i = 0; i < patStates.Count; i++)
            {
                double blend = 0.55 * (densList[i] / maxD) + 0.45 * (scaleList[i] / maxS);
                rawScores.Add(new KeyValuePair<State1916, double>(patStates[i], blend));
            }
            rawScores.Sort((a, b) => a.Value.CompareTo(b.Value));
            int[] infraDist = new int[6];
            for (int i = 0; i < rawScores.Count; i++)
            {
                var st = rawScores[i].Key;
                double pct = rawScores.Count > 1 ? i / (double)(rawScores.Count - 1) : 0.5;
                int inf = pct >= 0.92 ? 5 : (pct >= 0.68 ? 4 : (pct >= 0.34 ? 3 : (pct >= 0.12 ? 2 : 1)));
                if (st.Category == "megalopolis" && inf < 5) inf = 5;
                else if (st.Category == "metropolis" && inf < 4) inf = 4;
                if (st.Manpower >= 4500000 && inf < 3) inf = 3;
                if (st.Manpower < 1400000 && inf > 4) inf = 4;
                foreach (var kv in caps) if (kv.Value == st && inf < 4) inf = 4;
                st.Infra = inf;
                infraDist[inf]++;
            }
            Console.WriteLine("    [infra] Patria 1916 road+rail+scale tiers: L1={0}, L2={1}, L3={2}, L4={3}, L5={4}",
                infraDist[1], infraDist[2], infraDist[3], infraDist[4], infraDist[5]);
            return res;
        }

        static void LoadGisRail1916(string path, BuiltMap map, Dictionary<int, State1916> provState, JavaScriptSerializer js, Gis1916InfraResult res)
        {
            if (!File.Exists(path)) return;
            string rTxt = File.ReadAllText(path, Encoding.UTF8);
            int eq = rTxt.IndexOf("=[{");
            int end = rTxt.IndexOf("];", eq);
            var rArr = (object[])js.DeserializeObject(rTxt.Substring(eq + 1, end - eq));
            var dDict = (object[])rArr[1];
            var sk = (object[])rArr[2];
            var sr = (object[])rArr[4];
            string b64 = Convert.ToString(rArr[8]);
            var offArr = (object[])rArr[9];
            var grid = (object[])rArr[10];
            double gx = Convert.ToDouble(grid[0]), gy = Convert.ToDouble(grid[1]);
            double dx = Convert.ToDouble(grid[2]), dy = Convert.ToDouble(grid[3]);
            byte[] raw = Convert.FromBase64String(b64);

            var col = new Dictionary<string, int>();
            for (int i = 0; i < sk.Length; i++) col[Convert.ToString(sk[i])] = i;
            int iOpen = col["open"], iClosed = col["closed"], iDbl = col["double"];
            int iTrk = col["tracks"], iTrkD = col["trackDate"], iKm = col["km"];
            int iDem = col.ContainsKey("demand") ? col["demand"] : -1;

            var nodeDeg = new Dictionary<int, int>();
            for (int j = 0; j < sr.Length; j++)
            {
                var row = (object[])sr[j];
                if (row[iOpen] == null) continue;
                int open = Convert.ToInt32(row[iOpen]);
                if (open > GisCutoff1916M) continue;
                if (row[iClosed] != null && Convert.ToInt32(row[iClosed]) <= GisCutoff1916M) continue;

                res.RailSegsOpen++;
                double km = row[iKm] != null ? Convert.ToDouble(row[iKm]) : 0;
                res.RailKmTotal += km;

                bool isDbl = row[iDbl] != null && Convert.ToInt32(row[iDbl]) <= GisCutoff1916M;
                int tracks = row[iTrk] != null ? Convert.ToInt32(row[iTrk]) : 1;
                bool isMulti = tracks >= 3 && row[iTrkD] != null && Convert.ToInt32(row[iTrkD]) <= GisCutoff1916M;
                double dem = (iDem >= 0 && row[iDem] != null) ? Convert.ToDouble(row[iDem]) : 0;

                // Smooth HOI4 1..5 railway hierarchy matching actual 1916 GIS track count & traffic demand!
                int level = 1;
                if (isMulti && dem >= 2000000) { level = 5; res.RailTripleCount++; }
                else if (isMulti) { level = 4; res.RailTripleCount++; }
                else if (isDbl && dem >= 350000) { level = 3; res.RailDoubleCount++; }
                else if (isDbl || dem >= 700000) { level = 2; res.RailDoubleCount++; }

                int i0 = Convert.ToInt32(offArr[j]);
                int i1 = Convert.ToInt32(offArr[j + 1]);
                if (i1 - i0 < 2) continue;

                var segProvs = new List<int>();
                var seenStates = new HashSet<int>();
                for (int i = i0; i < i1; i++)
                {
                    int bo = i * 4;
                    if (bo + 3 >= raw.Length) break;
                    ushort ux = BitConverter.ToUInt16(raw, bo);
                    ushort uy = BitConverter.ToUInt16(raw, bo + 2);
                    double wx = gx + (ux + 0.5) * dx;
                    double wy = gy + (uy + 0.5) * dy;
                    int pid = FindNearestLandProv(map, WorldToMapX(wx), WorldToMapY(wy), 3, false);
                    if (pid <= 0) continue;
                    if (segProvs.Count == 0 || segProvs[segProvs.Count - 1] != pid)
                        segProvs.Add(pid);
                    State1916 st;
                    if (provState.TryGetValue(pid, out st) && st.IsPatria) seenStates.Add(st.Id);
                }
                if (segProvs.Count >= 1 && seenStates.Count > 0 && km > 0)
                {
                    double perSt = km / seenStates.Count;
                    foreach (int sid in seenStates)
                    {
                        double cur; res.StateRailKm.TryGetValue(sid, out cur); res.StateRailKm[sid] = cur + perSt;
                    }
                }
                if (segProvs.Count < 2) continue;

                bool mappedAny = false;
                for (int k = 0; k < segProvs.Count - 1; k++)
                {
                    int a = segProvs[k], b = segProvs[k + 1];
                    if (a == b) continue;
                    if (map.Provinces[a - 1].Neighbors.Contains(b))
                    {
                        AddRailEdge(res, a, b, level);
                        mappedAny = true;
                    }
                    else
                    {
                        var bridge = FindShortLandPath(map, a, b, 10);
                        if (bridge != null)
                        {
                            for (int bi = 0; bi < bridge.Count - 1; bi++)
                                AddRailEdge(res, bridge[bi], bridge[bi + 1], level);
                            mappedAny = true;
                        }
                    }
                }
                if (mappedAny)
                {
                    res.RailSegsMapped++;
                    int epA = segProvs[0], epB = segProvs[segProvs.Count - 1];
                    int ca; nodeDeg.TryGetValue(epA, out ca); nodeDeg[epA] = ca + 1;
                    int cb; nodeDeg.TryGetValue(epB, out cb); nodeDeg[epB] = cb + 1;
                }
            }
            foreach (var kv in nodeDeg) if (kv.Value >= 4) res.MajorRailJunctions.Add(kv.Key);
            Console.WriteLine("    [rail] open<=1916: {0}/{1} segs mapped ({2:N0} km, {3} L2 double-track, {4} L3 multi/trunk) -> {5} prov edges, {6} major junctions",
                res.RailSegsMapped, res.RailSegsOpen, res.RailKmTotal, res.RailDoubleCount, res.RailTripleCount,
                res.RailEdges.Count, res.MajorRailJunctions.Count);
        }

        static void LoadGisRoads1916(string path, BuiltMap map, Dictionary<int, State1916> provState, JavaScriptSerializer js, Gis1916InfraResult res)
        {
            if (!File.Exists(path)) return;
            string rdTxt = File.ReadAllText(path, Encoding.UTF8);
            // Parse nodes array quickly (xy by node index)
            int nIdx = rdTxt.IndexOf("\"nodes\":[");
            int nEnd = rdTxt.IndexOf("],\"gridKm\"", nIdx);
            if (nEnd < 0) nEnd = rdTxt.IndexOf("],\"edges\"", nIdx);
            if (nEnd < 0) nEnd = rdTxt.IndexOf("],\"routes\"", nIdx);
            var nodeXy = new List<double[]>();
            if (nIdx >= 0 && nEnd > nIdx)
            {
                string nJson = rdTxt.Substring(nIdx + 8, nEnd - nIdx - 7);
                foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(nJson, "\"xy\":\\[([0-9.]+),([0-9.]+)\\]"))
                    nodeXy.Add(new[] { double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) });
            }
            // Scan routes open <= 1416
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(
                rdTxt, "\"a\":(\\d+),\"b\":(\\d+),\"c\":\\d+,\"origin\":\"[^\"]*\",\"open\":(\\d+),\"start\":\\d+,\"km\":([0-9.]+),\"states\":\\[[^\\]]*\\],\"lanes\":(\\d+)"))
            {
                int op = int.Parse(m.Groups[3].Value);
                if (op > GisCutoff1916M) continue;
                int a = int.Parse(m.Groups[1].Value), b = int.Parse(m.Groups[2].Value);
                double km = double.Parse(m.Groups[4].Value, CultureInfo.InvariantCulture);
                int lanes = int.Parse(m.Groups[5].Value);
                res.RoadSegsOpen++;
                res.RoadKmTotal += km;
                double laneKm = km * Math.Max(1, Math.Min(4, lanes)); // cap 1916 lanes sensibly
                int hits = 0;
                State1916 stA = null, stB = null;
                if (a < nodeXy.Count)
                {
                    int pa = FindNearestLandProv(map, WorldToMapX(nodeXy[a][0]), WorldToMapY(nodeXy[a][1]), 4, false);
                    if (pa > 0 && provState.TryGetValue(pa, out stA) && stA.IsPatria) hits++;
                    else stA = null;
                }
                if (b < nodeXy.Count)
                {
                    int pb = FindNearestLandProv(map, WorldToMapX(nodeXy[b][0]), WorldToMapY(nodeXy[b][1]), 4, false);
                    if (pb > 0 && provState.TryGetValue(pb, out stB) && stB.IsPatria) hits++;
                    else stB = null;
                }
                if (hits > 0)
                {
                    double share = laneKm / hits;
                    if (stA != null) { double c; res.StateRoadLaneKm.TryGetValue(stA.Id, out c); res.StateRoadLaneKm[stA.Id] = c + share; }
                    if (stB != null) { double c; res.StateRoadLaneKm.TryGetValue(stB.Id, out c); res.StateRoadLaneKm[stB.Id] = c + share; }
                }
            }
            Console.WriteLine("    [road] open<=1916: {0} road corridors ({1:N0} km, mapped across {2} Patria states)",
                res.RoadSegsOpen, res.RoadKmTotal, res.StateRoadLaneKm.Count);
        }

        static void LoadGisPorts1916(string path, BuiltMap map, Dictionary<int, State1916> provState, List<State1916> states, JavaScriptSerializer js, Gis1916InfraResult res)
        {
            if (!File.Exists(path)) return;
            var maObj = (Dictionary<string, object>)js.DeserializeObject(UnpackGzipJs(path));
            var pts = (object[])maObj["ports"];
            int maxLvl = 0;
            // Track best fallback naval port per owner/island so WRW & major islands always have 1 real port!
            var bestFallbackByOwner = new Dictionary<string, KeyValuePair<double, KeyValuePair<int, int>>>(); // tag -> (score, (pid, lvl))
            var ownerHasPort = new HashSet<string>();
            var bestIslandPort = new Dictionary<string, KeyValuePair<double, KeyValuePair<int, int>>>(); // stateName -> (score, (pid, lvl))
            var islandNames = new HashSet<string> { "Ascura", "Portus Aureus", "Aquileia", "Ramsheim", "Stubenhof" };

            foreach (object obj in pts)
            {
                var d = (Dictionary<string, object>)obj;
                if (!string.Equals(Convert.ToString(d["kind"]), "sea", StringComparison.OrdinalIgnoreCase)) continue;
                if (d["open"] == null || Convert.ToInt32(d["open"]) > GisCutoff1916M) continue;
                if (d.ContainsKey("closed") && d["closed"] != null && Convert.ToInt32(d["closed"]) <= GisCutoff1916M) continue;
                res.PortsOpen++;

                var xy = (object[])d["xy"];
                double wx = Convert.ToDouble(xy[0]), wy = Convert.ToDouble(xy[1]);
                int pid = FindNearestLandProv(map, WorldToMapX(wx), WorldToMapY(wy), 8, true);
                if (pid <= 0) continue;
                State1916 st;
                if (!provState.TryGetValue(pid, out st) || !st.IsPatria) continue;

                double score = d.ContainsKey("score") && d["score"] != null ? Convert.ToDouble(d["score"]) : 1.0;
                double berth = d.ContainsKey("berth") && d["berth"] != null ? Convert.ToDouble(d["berth"]) : 0.0;
                bool navalFlag = d.ContainsKey("naval") && d["naval"] != null && Convert.ToBoolean(d["naval"]);
                bool yardFlag = d.ContainsKey("shipyard") && d["shipyard"] != null && Convert.ToBoolean(d["shipyard"]);
                // Strictly verify navalSince & yardSince against January 1, 1916 (m <= 1416)!
                bool naval = navalFlag && d.ContainsKey("navalSince") && d["navalSince"] != null && Convert.ToInt32(d["navalSince"]) <= GisCutoff1916M;
                bool yard = yardFlag && d.ContainsKey("yardSince") && d["yardSince"] != null && Convert.ToInt32(d["yardSince"]) <= GisCutoff1916M;

                // Track ONLY real yardSince <= 1416 shipyards for dockyard placement (16 ports)!
                if (yard)
                {
                    int yw = Math.Max(1, (int)Math.Round(score * 10 + berth / 500.0));
                    int sc; res.StateShipyardScore.TryGetValue(st.Id, out sc); res.StateShipyardScore[st.Id] = sc + yw;
                }

                // Compute realistic HOI4 naval_base level (1..10)
                int lvl = score >= 32 ? 8 : (score >= 22 ? 7 : (score >= 15 ? 6 : (score >= 10 ? 5 : (score >= 6 ? 4 : (score >= 3.5 ? 3 : (score >= 1.8 ? 2 : 1))))));
                if (naval) lvl = Math.Max(2, lvl + 1);
                if (yard) lvl += 1;
                if (score >= 38 && yard) lvl = 10;
                if (lvl > 10) lvl = 10;

                // Track fallback best port per nation (for WRW) and per major island (uses open<=1416 sea ports!)
                if (naval || yard || score >= 1.5)
                {
                    KeyValuePair<double, KeyValuePair<int, int>> fb;
                    if (!bestFallbackByOwner.TryGetValue(st.OwnerTag, out fb) || score > fb.Key)
                        bestFallbackByOwner[st.OwnerTag] = new KeyValuePair<double, KeyValuePair<int, int>>(score, new KeyValuePair<int, int>(pid, Math.Max(2, lvl)));
                    if (islandNames.Contains(st.Name))
                    {
                        KeyValuePair<double, KeyValuePair<int, int>> ifb;
                        if (!bestIslandPort.TryGetValue(st.Name, out ifb) || score > ifb.Key)
                            bestIslandPort[st.Name] = new KeyValuePair<double, KeyValuePair<int, int>>(score, new KeyValuePair<int, int>(pid, Math.Max(2, lvl)));
                    }
                }

                // ONLY place HOI4 naval_base anchors on:
                //   - real navalSince <= 1416 military fleet bases (26 ports)
                //   - real yardSince <= 1416 shipyards (16 ports)
                //   - the top historical capital commercial harbor if open<=1416 (Holtana Port for capital convoy supply)
                string pName = Convert.ToString(d["name"]);
                bool placeAsNavalBase = naval || yard || pName == "Holtana Port";
                if (!placeAsNavalBase) continue;

                int cur;
                if (!st.NavalBases.TryGetValue(pid, out cur) || lvl > cur)
                {
                    st.NavalBases[pid] = lvl;
                    ownerHasPort.Add(st.OwnerTag);
                    if (cur == 0)
                    {
                        res.PortsPlaced++;
                        if (naval) res.NavalPortsPlaced++;
                        if (yard) res.ShipyardsPlaced++;
                    }
                    if (lvl > maxLvl) maxLvl = lvl;
                }
            }
            // Ensure coastal nations with no score>=6 fleet base (e.g., WRW Bad Muskau) get their top real naval port
            foreach (var kv in bestFallbackByOwner)
            {
                if (ownerHasPort.Contains(kv.Key)) continue;
                int pid = kv.Value.Value.Key, lvl = kv.Value.Value.Value;
                State1916 st;
                if (provState.TryGetValue(pid, out st) && !st.NavalBases.ContainsKey(pid))
                {
                    st.NavalBases[pid] = Math.Max(2, lvl);
                    res.PortsPlaced++; res.NavalPortsPlaced++;
                    Console.WriteLine("      [port-fallback] [{0}] {1}({2}) prov={3} lvl={4}", st.OwnerTag, st.Name, st.Id, pid, st.NavalBases[pid]);
                }
            }
            // Ensure every major island (Ascura, Portus Aureus, Aquileia, Ramsheim, Stubenhof) has its real port for convoys!
            foreach (var st in states)
            {
                if (!st.IsPatria || st.NavalBases.Count > 0 || !islandNames.Contains(st.Name)) continue;
                KeyValuePair<double, KeyValuePair<int, int>> ifb;
                if (bestIslandPort.TryGetValue(st.Name, out ifb))
                {
                    int pid = ifb.Value.Key, lvl = Math.Max(2, ifb.Value.Value);
                    st.NavalBases[pid] = lvl;
                    res.PortsPlaced++;
                    Console.WriteLine("      [port-island] [{0}] {1}({2}) prov={3} lvl={4}", st.OwnerTag, st.Name, st.Id, pid, lvl);
                    continue;
                }
                foreach (int pid in st.Provinces)
                {
                    if (HasAdjacentSea(map, map.Provinces[pid - 1]))
                    {
                        st.NavalBases[pid] = 2;
                        res.PortsPlaced++;
                        Console.WriteLine("      [port-island-geo] [{0}] {1}({2}) prov={3} lvl=2", st.OwnerTag, st.Name, st.Id, pid);
                        break;
                    }
                }
            }
            Console.WriteLine("    [port] GIS 1916 sea ports={0} -> REAL naval bases/shipyards placed={1} ({2} naval, {3} shipyards, max lvl={4})",
                res.PortsOpen, res.PortsPlaced, res.NavalPortsPlaced, res.ShipyardsPlaced, maxLvl);
        }

        static void LoadGisEnergy1916(string path, BuiltMap map, Dictionary<int, State1916> provState, JavaScriptSerializer js, Gis1916InfraResult res)
        {
            if (!File.Exists(path)) return;
            var enObj = (Dictionary<string, object>)js.DeserializeObject(UnpackGzipJs(path));
            var assets = (object[])enObj["assets"];
            foreach (object obj in assets)
            {
                var d = (Dictionary<string, object>)obj;
                if (!d.ContainsKey("open") || d["open"] == null || Convert.ToInt32(d["open"]) > GisCutoff1916M) continue;
                res.EnergyAssetsOpen++;
                var xy = (object[])d["xy"];
                double wx = Convert.ToDouble(xy[0]), wy = Convert.ToDouble(xy[1]);
                int pid = FindNearestLandProv(map, WorldToMapX(wx), WorldToMapY(wy), 5, false);
                if (pid <= 0) continue;
                State1916 st;
                if (!provState.TryGetValue(pid, out st) || !st.IsPatria) continue;
                string kind = Convert.ToString(d["kind"]);
                int ec; res.StateEnergy1916.TryGetValue(st.Id, out ec); res.StateEnergy1916[st.Id] = ec + 1;
                if (kind.IndexOf("Coal", StringComparison.OrdinalIgnoreCase) >= 0)
                { int cc; res.StateCoal1916.TryGetValue(st.Id, out cc); res.StateCoal1916[st.Id] = cc + 1; }
                else if (kind.IndexOf("Refinery", StringComparison.OrdinalIgnoreCase) >= 0)
                { int rc; res.StateRefinery1916.TryGetValue(st.Id, out rc); res.StateRefinery1916[st.Id] = rc + 1; }
                res.EnergyAssetsPlaced++;
            }
            Console.WriteLine("    [energy] open<=1916: {0}/{1} coal/oil/hydro/refinery assets mapped to Patria states",
                res.EnergyAssetsPlaced, res.EnergyAssetsOpen);
        }

        // Allocate realistic 1916 civ/mil/dockyard factories using GIS energy assets, coal/steel, rail+road capacity,
        // urban density, and the 23 real 1916 GIS shipyards! Preserves exact state boundaries & populations.
        static void ApplyGis1916Industry(List<State1916> states, BuiltMap map, Dictionary<string, State1916> caps, Gis1916InfraResult gis)
        {
            // Target national factory pools calibrated to 1916 economic power & war mobilization:
            //   HLT: huge confederal industrial giant + largest navy (11 shipyards)
            //   AGL: dense, highly industrialized per capita + 9 shipyards
            //   AVT: heavily war-mobilized empire (1912-1916 First Great Patrian War) + 3 shipyards
            //   SVW: socialist industrial west + Görnitz shipyard
            //   WRW / WUK: split industrial east & royalist pocket
            var targets = new Dictionary<string, int[]>
            {
                // { civ, mil, dock }
                { "HLT", new[] { 105, 55, 20 } },
                { "AGL", new[] {  62, 34, 15 } },
                { "AVT", new[] {  44, 40,  8 } },
                { "SVW", new[] {  12, 11,  3 } },
                { "WRW", new[] {   6,  6,  0 } },
                { "WUK", new[] {   6,  6,  0 } },
            };

            Console.WriteLine("  Allocating GIS-weighted 1916 factories (civ / mil / dockyards from 23 real shipyards):");
            foreach (var kv in targets)
            {
                string tag = kv.Key;
                int tgtCiv = kv.Value[0], tgtMil = kv.Value[1], tgtDock = kv.Value[2];
                var natStates = new List<State1916>();
                foreach (var st in states)
                    if (st.IsPatria && st.OwnerTag == tag)
                    {
                        st.CivFactories = 0; st.MilFactories = 0; st.Dockyards = 0;
                        natStates.Add(st);
                    }
                if (natStates.Count == 0) continue;

                // Score each state for CIV and MIL using GIS energy, rail/road, steel/coal, and urban pop!
                var civW = new double[natStates.Count];
                var milW = new double[natStates.Count];
                var dockW = new double[natStates.Count];
                double sumCivW = 0, sumMilW = 0, sumDockW = 0;
                for (int i = 0; i < natStates.Count; i++)
                {
                    var st = natStates[i];
                    bool isCap = caps.ContainsKey(tag) && caps[tag].Id == st.Id;
                    double rKm = 0; gis.StateRailKm.TryGetValue(st.Id, out rKm);
                    double rdKm = 0; gis.StateRoadLaneKm.TryGetValue(st.Id, out rdKm);
                    int eng = 0; gis.StateEnergy1916.TryGetValue(st.Id, out eng);
                    int coal = 0; gis.StateCoal1916.TryGetValue(st.Id, out coal);
                    int refn = 0; gis.StateRefinery1916.TryGetValue(st.Id, out refn);
                    int sy = 0; gis.StateShipyardScore.TryGetValue(st.Id, out sy);

                    double popFac = Math.Pow(Math.Max(0.1, st.Manpower / 1000000.0), 0.90);
                    double netFac = 0.6 + Math.Log(1.0 + (rKm + 0.5 * rdKm) / 400.0);
                    double civScore = popFac * netFac * (1.0 + 0.22 * eng + 0.25 * refn) * (isCap ? 1.55 : 1.0);
                    double milScore = (popFac * 0.65 + (st.Steel / 8.0) * 0.45 + coal * 0.85 + refn * 0.7 + eng * 0.25)
                                      * (0.6 + 0.2 * st.Infra) * (isCap ? 1.45 : 1.0);
                    if (st.Category == "pastoral" || st.Category == "wasteland") { civScore *= 0.25; milScore *= 0.15; }
                    civW[i] = Math.Max(0.05, civScore);
                    milW[i] = Math.Max(0.02, milScore);
                    dockW[i] = sy > 0 ? sy : 0;
                    sumCivW += civW[i]; sumMilW += milW[i]; sumDockW += dockW[i];
                }

                // Largest-remainder exact integer distribution respecting vanilla HOI4's 12 starting megalopolis slots!
                if (tgtDock > 0)
                {
                    if (sumDockW <= 0)
                    {
                        for (int i = 0; i < natStates.Count; i++)
                            if (natStates[i].NavalBases.Count > 0) { dockW[i] = 1 + natStates[i].Manpower / 2000000.0; sumDockW += dockW[i]; }
                    }
                    if (sumDockW > 0) DistributeExact(natStates, dockW, sumDockW, tgtDock, (st, v) => st.Dockyards = v, st => 12 - st.CivFactories - st.MilFactories);
                }
                DistributeExact(natStates, milW, sumMilW, tgtMil, (st, v) => st.MilFactories = v, st => 12 - st.Dockyards - st.CivFactories);
                DistributeExact(natStates, civW, sumCivW, tgtCiv, (st, v) => st.CivFactories = v, st => 12 - st.Dockyards - st.MilFactories);

                // Ensure HOI4 base building slots EXACTLY fit allocated factories (read from common/state_category/):
                // wasteland=0, pastoral=1, small_island=1, rural=2, large_island=3, town=4, large_town=5, city=6, large_city=8, metropolis=10, megalopolis=12
                int cSum = 0, mSum = 0, dSum = 0;
                foreach (var st in natStates)
                {
                    cSum += st.CivFactories; mSum += st.MilFactories; dSum += st.Dockyards;
                    int fsum = st.CivFactories + st.MilFactories + st.Dockyards;
                    if (fsum > 10) st.Category = "megalopolis";
                    else if (fsum > 8 && StateCategorySlots(st.Category) < fsum) st.Category = "metropolis";
                    else if (fsum > 6 && StateCategorySlots(st.Category) < fsum) st.Category = "large_city";
                    else if (fsum > 5 && StateCategorySlots(st.Category) < fsum) st.Category = "city";
                    else if (fsum > 4 && StateCategorySlots(st.Category) < fsum) st.Category = "large_town";
                    else if (fsum > 2 && StateCategorySlots(st.Category) < fsum) st.Category = "town";
                    else if (fsum > 1 && StateCategorySlots(st.Category) < fsum) st.Category = "rural";
                    else if (fsum > 0 && StateCategorySlots(st.Category) < fsum) st.Category = "pastoral";
                }
                Console.WriteLine("    [{0}] civ={1,3}  mil={2,2}  dock={3,2}  total={4,3}", tag, cSum, mSum, dSum, cSum + mSum + dSum);
            }
        }

        static int StateCategorySlots(string cat)
        {
            switch (cat)
            {
                case "megalopolis": return 12;
                case "metropolis": return 10;
                case "large_city": return 8;
                case "city": return 6;
                case "large_town": return 5;
                case "town": return 4;
                case "large_island": return 3;
                case "rural": return 2;
                case "small_island":
                case "pastoral": return 1;
                default: return 0;
            }
        }

        static void DistributeExact(List<State1916> list, double[] w, double sumW, int total, Action<State1916, int> assign, Func<State1916, int> capFn)
        {
            if (total <= 0 || sumW <= 0 || list.Count == 0) return;
            var floors = new int[list.Count];
            var caps = new int[list.Count];
            var rems = new List<KeyValuePair<double, int>>(list.Count);
            int used = 0;
            for (int i = 0; i < list.Count; i++)
            {
                caps[i] = Math.Max(0, capFn(list[i]));
                double exact = total * (w[i] / sumW);
                int fl = Math.Min(caps[i], (int)Math.Floor(exact));
                floors[i] = fl;
                used += fl;
                rems.Add(new KeyValuePair<double, int>(exact - Math.Floor(exact), i));
            }
            rems.Sort((a, b) => b.Key.CompareTo(a.Key));
            int rem = total - used;
            int guard = 0;
            while (rem > 0 && guard++ < total + 50)
            {
                bool placed = false;
                for (int k = 0; k < rems.Count && rem > 0; k++)
                {
                    int idx = rems[k].Value;
                    if (floors[idx] < caps[idx])
                    {
                        floors[idx]++;
                        rem--;
                        placed = true;
                    }
                }
                if (!placed) break;
            }
            for (int i = 0; i < list.Count; i++) assign(list[i], floors[i]);
        }

        static void LoadGisAirfields1916(string path, BuiltMap map, Dictionary<int, State1916> provState, JavaScriptSerializer js, Gis1916InfraResult res)
        {
            if (!File.Exists(path)) return;
            var avObj = (Dictionary<string, object>)js.DeserializeObject(UnpackGzipJs(path));
            var aps = (object[])avObj["airports"];
            foreach (object obj in aps)
            {
                var d = (Dictionary<string, object>)obj;
                if (d["open"] == null || Convert.ToInt32(d["open"]) > GisCutoff1916M) continue;
                if (d.ContainsKey("closed") && d["closed"] != null && Convert.ToInt32(d["closed"]) <= GisCutoff1916M) continue;
                res.AirfieldsOpen++;

                var xy = (object[])d["xy"];
                double wx = Convert.ToDouble(xy[0]), wy = Convert.ToDouble(xy[1]);
                int pid = FindNearestLandProv(map, WorldToMapX(wx), WorldToMapY(wy), 5, false);
                if (pid <= 0) continue;
                State1916 st;
                if (!provState.TryGetValue(pid, out st) || !st.IsPatria) continue;

                bool mil = d.ContainsKey("militaryOrigin") && d["militaryOrigin"] != null && Convert.ToBoolean(d["militaryOrigin"]);
                int openM = Convert.ToInt32(d["open"]);
                double cityPop = d.ContainsKey("cityPop") && d["cityPop"] != null ? Convert.ToDouble(d["cityPop"]) : 0;
                int add;
                if (mil)
                {
                    if (openM <= 1370 && cityPop >= 1000000) add = 3;      // premier established military airbase (e.g. Florentia)
                    else if (openM <= 1380) add = 2;                        // established 1910–1912 air station
                    else add = 1;                                           // newer 1913–1915 military field
                }
                else
                {
                    add = cityPop >= 1200000 ? 2 : 1;                       // larger civil airport vs smaller field
                }
                st.AirBase = Math.Min(10, st.AirBase + add);
                res.AirfieldsPlaced++;
                Console.WriteLine("      [air] {0,-26} ({1}) -> [{2}] {3}({4}) +{5} (now {6})",
                    d["name"], mil ? "MIL" : "CIV", st.OwnerTag, st.Name, st.Id, add, st.AirBase);
            }
            Console.WriteLine("    [air] open<=1916: {0}/{1} airfields placed", res.AirfieldsPlaced, res.AirfieldsOpen);
        }

        static void WriteGisRailwaysAndSupplyNodes(string mapDir, BuiltMap map, List<State1916> states,
            Dictionary<string, State1916> caps, Dictionary<string, int> cityProvByName, Gis1916InfraResult gis)
        {
            // 1. Decompose undirected edge graph cleanly into maximal same-level contiguous land chains!
            var adj = new Dictionary<int, List<KeyValuePair<int, int>>>(); // pid -> [(nb, level)]
            foreach (var kv in gis.RailEdges)
            {
                int a = (int)(kv.Key >> 32);
                int b = (int)(kv.Key & 0xFFFFFFFF);
                int lvl = kv.Value;
                List<KeyValuePair<int, int>> la, lb;
                if (!adj.TryGetValue(a, out la)) { la = new List<KeyValuePair<int, int>>(); adj[a] = la; }
                if (!adj.TryGetValue(b, out lb)) { lb = new List<KeyValuePair<int, int>>(); adj[b] = lb; }
                la.Add(new KeyValuePair<int, int>(b, lvl));
                lb.Add(new KeyValuePair<int, int>(a, lvl));
            }
            var used = new HashSet<long>();
            var railSb = new StringBuilder(1 << 18);
            int lines = 0;

            // Start chains from degree!=2 nodes first (gives longest clean trunk lines!)
            var startOrder = new List<int>(adj.Keys);
            startOrder.Sort((x, y) =>
            {
                int dx = adj[x].Count == 2 ? 1 : 0;
                int dy = adj[y].Count == 2 ? 1 : 0;
                int c = dx.CompareTo(dy);
                return c != 0 ? c : x.CompareTo(y);
            });

            foreach (int start in startOrder)
            {
                foreach (var e in adj[start])
                {
                    long ek = EdgeKey(start, e.Key);
                    if (used.Contains(ek)) continue;
                    int lvl = e.Value;
                    var chain = new List<int> { start, e.Key };
                    used.Add(ek);
                    int cur = e.Key;
                    while (true)
                    {
                        int next = -1;
                        foreach (var ne in adj[cur])
                        {
                            if (ne.Value != lvl) continue;
                            long nek = EdgeKey(cur, ne.Key);
                            if (used.Contains(nek)) continue;
                            next = ne.Key;
                            used.Add(nek);
                            break;
                        }
                        if (next < 0) break;
                        chain.Add(next);
                        cur = next;
                        if (chain.Count >= 64) break;
                    }
                    railSb.Append(lvl).Append(' ').Append(chain.Count);
                    foreach (int pid in chain) railSb.Append(' ').Append(pid);
                    railSb.AppendLine();
                    lines++;
                }
            }

            // 2. Supply hubs: capitals + major named cities + major 1916 rail junctions (spaced >= 3 hops) + island ports!
            var nodes = new HashSet<int>();
            foreach (var kv in caps)
            {
                int pid = kv.Value.VpProvId > 0 ? kv.Value.VpProvId : kv.Value.Provinces[0];
                nodes.Add(pid);
            }
            string[] namedHubs = {
                "Holtana", "Palatina Colidoria", "Larnatus", "Bellatora", "Isernia", "Lusitania", "Pansova",
                "Pruneta", "Palmyra", "Rusicade", "Agathe", "Deichende", "Rheinau", "Stahlbach", "Kohenstadt",
                "Eisenfurt", "Volkerzen", "Görnitz", "Nürnberg", "Weira", "Böhrigen", "Madfeld", "Falkenau", "Vorra",
                "Luncărești", "Sarmavos", "Constăvia", "Dunavora", "Ascura", "Portus Aureus", "Ramsheim"
            };
            foreach (var nm in namedHubs)
            {
                int pid;
                if (cityProvByName.TryGetValue(nm, out pid) && !map.Provinces[pid - 1].IsSea && !map.Provinces[pid - 1].IsLake)
                    nodes.Add(pid);
            }
            // Add every Patria state VP that sits on the 1916 rail network or holds a major naval base
            foreach (var st in states)
            {
                if (!st.IsPatria) continue;
                if (st.VpProvId > 0 && (gis.RailProvSet.Contains(st.VpProvId) || st.Category == "megalopolis" || st.Category == "metropolis" || st.Category == "large_city"))
                    nodes.Add(st.VpProvId);
                // Ensure major ports (>=5) get a supply hub directly on the port province!
                foreach (var nb in st.NavalBases)
                    if (nb.Value >= 5) nodes.Add(nb.Key);
            }
            // Add major 1916 rail junctions (degree >= 4) if not right next to an existing hub
            var sortedJ = new List<int>(gis.MajorRailJunctions);
            sortedJ.Sort();
            foreach (int jp in sortedJ)
            {
                if (nodes.Contains(jp)) continue;
                bool tooClose = false;
                foreach (int nb in map.Provinces[jp - 1].Neighbors)
                    if (nodes.Contains(nb)) { tooClose = true; break; }
                if (!tooClose) nodes.Add(jp);
            }

            // 2b. Guarantee 100% domestic supply connectivity to each Patrian capital (via domestic rail + domestic naval ports)!
            // Bridges any stranded branch line or isolated hub (e.g., Caeliodunum, Almstadt, Sukow, Aichtal, August, Puteoli, Uelzen, Himmelsfürst).
            var provOwner = new Dictionary<int, string>();
            var domPorts = new Dictionary<string, List<int>>();
            foreach (var st in states)
            {
                if (!st.IsPatria) continue;
                foreach (int pid in st.Provinces) provOwner[pid] = st.OwnerTag;
                if (st.NavalBases.Count > 0)
                {
                    List<int> pl; if (!domPorts.TryGetValue(st.OwnerTag, out pl)) { pl = new List<int>(); domPorts[st.OwnerTag] = pl; }
                    pl.AddRange(st.NavalBases.Keys);
                }
            }
            int bridgedCount = 0;
            foreach (string tag in new[] { "HLT", "AGL", "AVT", "SVW", "WRW", "WUK" })
            {
                State1916 capSt;
                if (!caps.TryGetValue(tag, out capSt)) continue;
                int capPid = capSt.VpProvId > 0 ? capSt.VpProvId : capSt.Provinces[0];
                var domHubs = new List<int>();
                foreach (int h in nodes) { string o; if (provOwner.TryGetValue(h, out o) && o == tag) domHubs.Add(h); }
                for (int guard = 0; guard < 30; guard++)
                {
                    // Domestic BFS from capital (plus sea bridge between domestic ports if capital reaches a port)
                    var reach = new HashSet<int> { capPid };
                    var q = new Queue<int>(); q.Enqueue(capPid);
                    while (q.Count > 0)
                    {
                        int u = q.Dequeue();
                        List<KeyValuePair<int, int>> nbs;
                        if (!adj.TryGetValue(u, out nbs)) continue;
                        foreach (var e in nbs)
                        {
                            string o;
                            if (provOwner.TryGetValue(e.Key, out o) && o == tag && reach.Add(e.Key))
                                q.Enqueue(e.Key);
                        }
                    }
                    bool capHasSea = false;
                    List<int> myPorts;
                    if (domPorts.TryGetValue(tag, out myPorts))
                    {
                        foreach (int dp in myPorts) if (reach.Contains(dp)) { capHasSea = true; break; }
                        if (capHasSea)
                        {
                            foreach (int dp in myPorts) if (reach.Add(dp)) q.Enqueue(dp);
                            while (q.Count > 0)
                            {
                                int u = q.Dequeue();
                                List<KeyValuePair<int, int>> nbs;
                                if (!adj.TryGetValue(u, out nbs)) continue;
                                foreach (var e in nbs)
                                {
                                    string o;
                                    if (provOwner.TryGetValue(e.Key, out o) && o == tag && reach.Add(e.Key))
                                        q.Enqueue(e.Key);
                                }
                            }
                        }
                    }
                    int stranded = -1;
                    foreach (int h in domHubs) if (!reach.Contains(h)) { stranded = h; break; }
                    if (stranded < 0) break;

                    // Connect stranded hub to the nearest reachable domestic province via L1 domestic land BFS!
                    var parent = new Dictionary<int, int>();
                    var bq = new Queue<int>();
                    parent[stranded] = 0; bq.Enqueue(stranded);
                    int target = -1;
                    while (bq.Count > 0 && target < 0)
                    {
                        int u = bq.Dequeue();
                        foreach (int nb in map.Provinces[u - 1].Neighbors)
                        {
                            if (parent.ContainsKey(nb)) continue;
                            string o;
                            if (!provOwner.TryGetValue(nb, out o) || o != tag) continue;
                            parent[nb] = u;
                            if (reach.Contains(nb)) { target = nb; break; }
                            bq.Enqueue(nb);
                        }
                    }
                    if (target < 0) break; // true offshore island with no port (shouldn't happen)
                    var chain = new List<int>();
                    int cur = target;
                    while (cur != 0) { chain.Add(cur); cur = parent[cur]; }
                    if (chain.Count >= 2)
                    {
                        railSb.Append("1 ").Append(chain.Count);
                        foreach (int pid in chain) railSb.Append(' ').Append(pid);
                        railSb.AppendLine();
                        for (int bi = 0; bi < chain.Count - 1; bi++)
                        {
                            int a = chain[bi], b = chain[bi + 1];
                            AddRailEdge(gis, a, b, 1);
                            List<KeyValuePair<int, int>> la, lb;
                            if (!adj.TryGetValue(a, out la)) { la = new List<KeyValuePair<int, int>>(); adj[a] = la; }
                            if (!adj.TryGetValue(b, out lb)) { lb = new List<KeyValuePair<int, int>>(); adj[b] = lb; }
                            la.Add(new KeyValuePair<int, int>(b, 1));
                            lb.Add(new KeyValuePair<int, int>(a, 1));
                        }
                        lines++; bridgedCount++;
                    }
                    else break;
                }
            }
            if (bridgedCount > 0)
                Console.WriteLine("  [rail-connect] Added {0} domestic L1 feeder links so ALL domestic supply hubs reach their capital!", bridgedCount);

            var snList = new List<int>(nodes);
            snList.Sort();
            var snSb = new StringBuilder();
            foreach (int pid in snList) snSb.Append("1 ").Append(pid).AppendLine();

            File.WriteAllText(Path.Combine(mapDir, "supply_nodes.txt"), snSb.ToString().TrimEnd('\r', '\n'), Utf8NoBom);
            File.WriteAllText(Path.Combine(mapDir, "railways.txt"), railSb.ToString().TrimEnd('\r', '\n'), Utf8NoBom);
            Console.WriteLine("  GIS 1916 Railways written: {0} contiguous chains ({1} edges), {2} supply hubs",
                lines, gis.RailEdges.Count, snList.Count);
        }
    }
}
