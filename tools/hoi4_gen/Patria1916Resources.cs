using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Web.Script.Serialization;

namespace DesiaHoi4Gen
{
    static partial class Patria1916Builder
    {
        // Full 7-resource HOI4 1.20.2.1 foundation (Steel, Coal, Oil, Aluminium, Rubber, Tungsten, Chromium):
        //   - Actual 1916 production: 10f_energy_packed.js kind="Oil field" (open <= 1416, oilMbd) + 07_resources wiki production rows
        //   - Geological potential (ALL 6 Patrian nations): 07_resources.part.html packed 1649x687 Uint16[19] raster
        //   - Industrial consumers/processors tracked SEPARATELY (NOT extraction): Coal power stations (51), Refineries (17), Hydro (52)
        //   - Zero arbitrary capital minimums! Zero temperate rubber! Placeholder continents trimmed cleanly!
        static void ApplyGis1916Resources(string workspaceRoot, BuiltMap map, List<State1916> states, Dictionary<string, State1916> caps)
        {
            Console.WriteLine("  Building HOI4 1.20 7-resource GIS economy (steel, coal, oil, alum, rubber, tungsten, chromium) ...");
            string pDir = Path.Combine(workspaceRoot, "data", "patria");
            var js = new JavaScriptSerializer { MaxJsonLength = int.MaxValue, RecursionLimit = 128 };

            var provState = new Dictionary<int, State1916>();
            foreach (var st in states)
                foreach (int pid in st.Provinces) provState[pid] = st;

            // 1. CLEAR legacy province-summed buggy resources on ALL Patria states (removes Coal->Steel, Gas->Oil, Cu/Pb->Tungsten, temperate Rubber, capital minimums!)
            foreach (var st in states)
            {
                if (st.IsPatria)
                {
                    st.Steel = 0; st.Coal = 0; st.Oil = 0;
                    st.Aluminium = 0; st.Rubber = 0; st.Tungsten = 0; st.Chromium = 0;
                }
            }

            // 2. DECODE 07_resources.part.html packed 1649x687 Uint16[19] geological favorability raster + wiki production aggregates
            string rPath = Path.Combine(pDir, "07_resources.part.html");
            string rTxt = File.ReadAllText(rPath, Encoding.UTF8);
            int rs = rTxt.IndexOf('{'), re = rTxt.LastIndexOf('}');
            var rObj = (Dictionary<string, object>)js.DeserializeObject(rTxt.Substring(rs, re - rs + 1));
            int cols = Convert.ToInt32(rObj["columns"]), rows = Convert.ToInt32(rObj["rows"]);
            int landSize = cols * rows;
            var bArr = (object[])rObj["bounds"];
            double bx = Convert.ToDouble(bArr[0]), by = Convert.ToDouble(bArr[1]);
            double bw = Convert.ToDouble(bArr[2]), bh = Convert.ToDouble(bArr[3]);

            byte[] gz = Convert.FromBase64String(Convert.ToString(rObj["packed"]));
            byte[] raw;
            using (var ms = new MemoryStream(gz))
            using (var gzs = new GZipStream(ms, CompressionMode.Decompress))
            using (var outMs = new MemoryStream(landSize * 38))
            {
                gzs.CopyTo(outMs);
                raw = outMs.ToArray();
            }

            // Accumulate geological favorability hotspots (score >= threshold) per Patria state from ALL 6 nations!
            // Bands: 0=geology(2=magmatic/orogenic), 6=Coal, 7=Iron ore, 9=Bauxite, 13=Nickel(alloy proxy), 14=Chromite/Mn
            var coalPot = new Dictionary<int, double>();
            var ironPot = new Dictionary<int, double>();
            var bauxPot = new Dictionary<int, double>();
            var chromPot = new Dictionary<int, double>();
            var tungPot = new Dictionary<int, double>();
            var coalPix = new Dictionary<int, double>();
            var ironPix = new Dictionary<int, double>();

            // Subdivide pixel sampling cleanly onto Patria land pixels in provinces.bmp
            int w = BuiltMap.W, h = BuiltMap.H;
            for (int y = 410; y < 1180; y++)
            {
                double wy = (y + 0.5) * BuiltMap.WorldH / h;
                int gr = (int)((wy - by) / bh * rows);
                if (gr < 0 || gr >= rows) continue;
                int rOff = y * w;
                int cellRow = gr * cols;
                for (int x = 3180; x < 4880; x++)
                {
                    int pid = map.ProvMap[rOff + x];
                    if (pid <= 0) continue;
                    State1916 st;
                    if (!provState.TryGetValue(pid, out st) || !st.IsPatria) continue;
                    double wx = (x - BuiltMap.PadX + 0.5) * BuiltMap.WorldW / BuiltMap.WorldPixW;
                    int gc = (int)((wx - bx) / bw * cols);
                    if (gc < 0 || gc >= cols) continue;
                    int ci = cellRow + gc;
                    ushort geo = BitConverter.ToUInt16(raw, ci * 2);
                    if (geo == 65535) continue;

                    ushort coal = BitConverter.ToUInt16(raw, (6 * landSize + ci) * 2);
                    ushort iron = BitConverter.ToUInt16(raw, (7 * landSize + ci) * 2);
                    ushort baux = BitConverter.ToUInt16(raw, (9 * landSize + ci) * 2);
                    ushort nick = BitConverter.ToUInt16(raw, (13 * landSize + ci) * 2);
                    ushort chrm = BitConverter.ToUInt16(raw, (14 * landSize + ci) * 2);

                    // Use lower baseline threshold (>=15) on raw favorability so unboosted non-HLT nations keep real internal geological peaks!
                    if (coal >= 15) AddD(coalPot, st.Id, Math.Pow(coal / 50.0, 2.2));
                    if (coal > 0) AddD(coalPix, st.Id, coal / 100.0);
                    if (iron >= 12) AddD(ironPot, st.Id, Math.Pow(iron / 50.0, 2.2));
                    if (iron > 0) AddD(ironPix, st.Id, iron / 100.0);
                    if (baux >= 5) AddD(bauxPot, st.Id, Math.Pow(baux / 40.0, 2.2));
                    if (chrm >= 10) AddD(chromPot, st.Id, Math.Pow(chrm / 40.0, 2.2));
                    // Tungsten alloy proxy: strictly magmatic/orogenic geology (geo==2) + nickel favorability (NOT Cu/Pb-Zn-Ag!)
                    if (geo == 2 && nick >= 8) AddD(tungPot, st.Id, Math.Pow(nick / 40.0, 2.2));
                }
            }

            // Read Holtania wiki production weights (subdivision -> production tonnage) so HLT honors real wiki aggregates!
            var hltCoalProd = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            var hltIronProd = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            var hltBauxProd = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            var prodArr = (object[])rObj["production"];
            foreach (object po in prodArr)
            {
                var p = po as object[];
                if (p == null || p.Length < 3) continue;
                string mName = Convert.ToString(p[0]);
                string sub = Convert.ToString(p[1]);
                double val = Convert.ToDouble(p[2]);
                if (string.Equals(sub, "Other states", StringComparison.OrdinalIgnoreCase)) continue;
                if (mName == "Coal") AddD(hltCoalProd, sub, val);
                else if (mName == "Iron ore") AddD(hltIronProd, sub, val);
                else if (mName == "Bauxite") AddD(hltBauxProd, sub, val);
            }

            // 3. ACTUAL 1916 OIL EXTRACTION from 10f_energy_packed.js kind="Oil field" (open <= 1416)!
            //    Coal power stations (51), Refineries (17), and Hydro (52) are tracked SEPARATELY (NOT added as extraction!).
            var enObj = (Dictionary<string, object>)js.DeserializeObject(UnpackGzipJs(Path.Combine(pDir, "10f_energy_packed.js")));
            var assets = (object[])enObj["assets"];
            var stateOilMbd = new Dictionary<int, double>();
            var coalPowerMw = new Dictionary<string, double>();
            var coalPowerCnt = new Dictionary<string, int>();
            var refMbdByTag = new Dictionary<string, double>();
            var refCntByTag = new Dictionary<string, int>();
            var hydroMwByTag = new Dictionary<string, double>();
            int oilFieldsPlaced = 0;

            foreach (object ao in assets)
            {
                var d = (Dictionary<string, object>)ao;
                if (!d.ContainsKey("open") || d["open"] == null || Convert.ToInt32(d["open"]) > GisCutoff1916M) continue;
                var xy = (object[])d["xy"];
                int pid = FindNearestLandProv(map, WorldToMapX(Convert.ToDouble(xy[0])), WorldToMapY(Convert.ToDouble(xy[1])), 6, false);
                if (pid <= 0) continue;
                State1916 st;
                if (!provState.TryGetValue(pid, out st) || !st.IsPatria) continue;
                string kind = Convert.ToString(d["kind"]);
                if (kind == "Oil field")
                {
                    double mbd = d.ContainsKey("oilMbd") && d["oilMbd"] != null ? Convert.ToDouble(d["oilMbd"]) : 0;
                    if (mbd > 0) { AddD(stateOilMbd, st.Id, mbd); oilFieldsPlaced++; }
                }
                else if (kind == "Coal")
                {
                    // Coal-fired POWER STATION (electricity consumer, NOT a coal mine!)
                    double mw = d.ContainsKey("mw") && d["mw"] != null ? Convert.ToDouble(d["mw"]) : 0;
                    AddD(coalPowerMw, st.OwnerTag, mw);
                    int c; coalPowerCnt.TryGetValue(st.OwnerTag, out c); coalPowerCnt[st.OwnerTag] = c + 1;
                }
                else if (kind == "Refinery")
                {
                    // Downstream REFINERY (crude processor, NOT oil extraction!)
                    double rmbd = d.ContainsKey("refMbd") && d["refMbd"] != null ? Convert.ToDouble(d["refMbd"]) : 0;
                    AddD(refMbdByTag, st.OwnerTag, rmbd);
                    int c; refCntByTag.TryGetValue(st.OwnerTag, out c); refCntByTag[st.OwnerTag] = c + 1;
                }
                else if (kind == "Hydroelectric")
                {
                    double mw = d.ContainsKey("mw") && d["mw"] != null ? Convert.ToDouble(d["mw"]) : 0;
                    AddD(hydroMwByTag, st.OwnerTag, mw);
                }
            }
            // Scale 1916 crude oilMbd -> HOI4 Oil (1 Mbbl/day ≈ 65 HOI4 Oil; 3.21 Mbbl/day total ≈ ~210 Patria oil!)
            foreach (var kv in stateOilMbd)
            {
                int oil = Math.Max(1, (int)Math.Round(kv.Value * 65.0));
                foreach (var st in states) if (st.Id == kv.Key) { st.Oil = oil; break; }
            }
            Console.WriteLine("    [oil] Placed {0} actual 1916 Oil fields (0 refineries, 0 gas fields, 0 capital minimums!)", oilFieldsPlaced);

            // 4. DISTRIBUTE STEEL, COAL, ALUMINIUM, CHROMIUM, TUNGSTEN ACROSS ALL 6 PATRIAN NATIONS
            //    Using real wiki production weights (HLT) + 07_resources geological favorability raster (ALL 6 nations!)
            //    Proportional scale calibrated to HOI4 1.20 factory/energy consumption & 1916 industrial scale!
            var patStates = new List<State1916>();
            foreach (var st in states) if (st.IsPatria) patStates.Add(st);

            // Combine hotspot favorability with wiki state production boost for HLT
            var coalScore = new Dictionary<int, double>();
            var ironScore = new Dictionary<int, double>();
            var bauxScore = new Dictionary<int, double>();
            var subCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var st in patStates)
            {
                string key = st.OwnerTag + "|" + st.SubName;
                int c; subCounts.TryGetValue(key, out c); subCounts[key] = c + 1;
            }
            foreach (var st in patStates)
            {
                double cp = GetD(coalPot, st.Id); if (cp <= 0) cp = GetD(coalPix, st.Id) * 0.08;
                double ip = GetD(ironPot, st.Id); if (ip <= 0) ip = GetD(ironPix, st.Id) * 0.08;
                double bp = GetD(bauxPot, st.Id);
                if (st.OwnerTag == "HLT")
                {
                    int nSub = Math.Max(1, subCounts[st.OwnerTag + "|" + st.SubName]);
                    double wc = GetD(hltCoalProd, st.SubName) / 1e7; // Bordia 220Mt -> 22.0
                    double wi = GetD(hltIronProd, st.SubName) / 5e6;
                    double wb = GetD(hltBauxProd, st.SubName) / 5e5;
                    if (wc > 0) cp = cp * 0.35 + (wc / nSub) * 18.0;
                    if (wi > 0) ip = ip * 0.35 + (wi / nSub) * 14.0;
                    if (wb > 0) bp = bp * 0.35 + (wb / nSub) * 12.0;
                }
                if (cp > 0) coalScore[st.Id] = cp;
                if (ip > 0) ironScore[st.Id] = ip;
                if (bp > 0) bauxScore[st.Id] = bp;
            }

            // Per-nation normalized allocation! Because 07_resources.part.html's favorability raster is wiki-boosted ONLY
            // inside Holtania (e.g., HLT Coal=47,861 cells>=55 vs AGL=2,173, AVT=277, WRW=0, WUK=0), normalizing INSIDE each
            // nation uses every country's real internal geological peaks without starving non-Holtanian industrial powers!
            var natPools = new Dictionary<string, int[]>
            {
                // { coal, steel, alum, chrom, tung }
                { "HLT", new[] { 126, 165, 36, 28, 20 } },
                { "AGL", new[] {  56,  95, 14, 12, 10 } },
                { "AVT", new[] {  38,  80, 14,  8, 10 } },
                { "SVW", new[] {  16,  22,  2,  2,  0 } },
                { "WRW", new[] {   6,  10,  0,  2,  2 } },
                { "WUK", new[] {   4,   8,  0,  0,  0 } },
            };
            foreach (var kv in natPools)
            {
                string tag = kv.Key;
                int[] pool = kv.Value;
                var ns = new List<State1916>();
                foreach (var st in patStates) if (st.OwnerTag == tag) ns.Add(st);
                AllocateByScore(ns, coalScore, pool[0], (st, v) => st.Coal = v, 2);
                AllocateByScore(ns, ironScore, pool[1], (st, v) => st.Steel = v, 2);
                AllocateByScore(ns, bauxScore, pool[2], (st, v) => st.Aluminium = v, 2);
                AllocateByScore(ns, chromPot,  pool[3], (st, v) => st.Chromium = v, 2);
                AllocateByScore(ns, tungPot,   pool[4], (st, v) => st.Tungsten = v, 2);
            }

            // Ensure temperate Patria has 0 natural rubber (forces realistic trade with tropical DSW/DSC continents!)
            // (Only keep rubber if a state somehow holds genuine equatorial rainforest bio==0 pixels — none in temperate Patria!)

            // 5. PLACEHOLDER CONTINENTS (DNW, DSW, DSC): trim excessive artificial supply (~80-85% cut!)
            //    while keeping realistic tropical rubber (DSW/DSC) & modest coal/iron/oil so international trade stays tight!
            foreach (var st in states)
            {
                if (st.IsPatria) continue;
                st.Steel = (int)Math.Round(st.Steel * 0.14);
                st.Oil = (int)Math.Round(st.Oil * 0.25);
                st.Aluminium = (int)Math.Round(st.Aluminium * 0.18);
                st.Rubber = (int)Math.Round(st.Rubber * 0.22);
                st.Tungsten = (int)Math.Round(st.Tungsten * 0.20);
                st.Chromium = (int)Math.Round(st.Chromium * 0.20);
                // Small coal baseline on non-Patria industrial capitals/steel hills so placeholder nations have power
                if (caps.ContainsKey(st.OwnerTag) && caps[st.OwnerTag].Id == st.Id) st.Coal = 14;
                else if (st.Steel >= 4) st.Coal = Math.Max(1, st.Steel / 2);
            }

            // 6. FULL 7-RESOURCE AVAILABILITY vs HOI4 1.20 CONSUMPTION REPORT (BY NATION!)
            Console.WriteLine("\n  === HOI4 1.20 RESOURCE AVAILABILITY vs CONSUMPTION REPORT (JAN 1916) ===");
            Console.WriteLine("  TAG   FAC  COAL_NEED  COAL  STEEL    OIL   ALUM  RUBBER  TUNGST  CHROM  |  COAL_PWR(MW)  REF(Mbd)  HYDRO(MW)");
            string[] order = { "HLT", "AGL", "AVT", "SVW", "WRW", "WUK", "DNW", "DSW", "DSC" };
            foreach (string tag in order)
            {
                int fac = 0, sSt = 0, sCo = 0, sOi = 0, sAl = 0, sRu = 0, sTu = 0, sCh = 0;
                foreach (var st in states)
                {
                    if (st.OwnerTag != tag) continue;
                    fac += st.CivFactories + st.MilFactories + st.Dockyards;
                    sSt += st.Steel; sCo += st.Coal; sOi += st.Oil;
                    sAl += st.Aluminium; sRu += st.Rubber; sTu += st.Tungsten; sCh += st.Chromium;
                }
                // Exact HOI4 1.20.2.1 00_defines.lua energy formula:
                double eCostPerFac = Math.Min(6.6, 0.25 + 0.0225 * fac);
                double eNeeded = fac * eCostPerFac;
                double coalNeed = Math.Max(0.0, (eNeeded - 10.0) / 9.0);
                double cpMw = GetD(coalPowerMw, tag);
                double rfM = GetD(refMbdByTag, tag);
                double hyMw = GetD(hydroMwByTag, tag);
                Console.WriteLine("  {0,-4} {1,4}  {2,9:0.0}  {3,4}  {4,5}  {5,5}  {6,5}  {7,6}  {8,6}  {9,5}  |  {10,12:N0}  {11,8:0.000}  {12,9:N0}",
                    tag, fac, coalNeed, sCo, sSt, sOi, sAl, sRu, sTu, sCh, cpMw, rfM, hyMw);
            }
            Console.WriteLine("  (Note: Coal power stations & Refineries are consumers/processors — NOT counted in state Coal/Oil extraction!)\n");
        }

        static void AllocateByScore(List<State1916> patStates, Dictionary<int, double> scores, int total, Action<State1916, int> set, int minDeposit)
        {
            double sum = 0;
            var cand = new List<KeyValuePair<State1916, double>>();
            foreach (var st in patStates)
            {
                double v = GetD(scores, st.Id);
                if (v > 0) { cand.Add(new KeyValuePair<State1916, double>(st, v)); sum += v; }
            }
            if (cand.Count == 0 || sum <= 0 || total <= 0) return;
            cand.Sort((a, b) => b.Value.CompareTo(a.Value));
            // Keep top meaningful geological districts (avoid spreading 1-unit dust across 80 empty states!)
            int maxSites = Math.Min(cand.Count, Math.Max(8, total / minDeposit));
            double keepSum = 0;
            for (int i = 0; i < maxSites; i++) keepSum += cand[i].Value;
            var vals = new int[maxSites];
            var rems = new List<KeyValuePair<double, int>>(maxSites);
            int used = 0;
            for (int i = 0; i < maxSites; i++)
            {
                double ex = total * (cand[i].Value / keepSum);
                int fl = (int)Math.Floor(ex);
                vals[i] = fl; used += fl;
                rems.Add(new KeyValuePair<double, int>(ex - fl, i));
            }
            rems.Sort((a, b) => b.Key.CompareTo(a.Key));
            for (int k = 0; k < total - used; k++) vals[rems[k % rems.Count].Value]++;
            for (int i = 0; i < maxSites; i++) set(cand[i].Key, vals[i]);
        }

        static void AddD(Dictionary<int, double> d, int k, double v) { double c; d.TryGetValue(k, out c); d[k] = c + v; }
        static void AddD(Dictionary<string, double> d, string k, double v) { double c; d.TryGetValue(k, out c); d[k] = c + v; }
        static double GetD(Dictionary<int, double> d, int k) { double c; return d.TryGetValue(k, out c) ? c : 0; }
        static double GetD(Dictionary<string, double> d, string k) { double c; return d.TryGetValue(k, out c) ? c : 0; }
    }
}
