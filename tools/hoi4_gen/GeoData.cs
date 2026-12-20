using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Web.Script.Serialization;

namespace DesiaHoi4Gen
{
    class PolyRing
    {
        public float[] X;
        public float[] Y;
    }

    class CountryRecord
    {
        public string Id;
        public string Name;
        public string Tag;
        public string SafeName;
        public byte R, G, B;
        public double LabelX, LabelY;
        public double Area;
        public string Wiki;
        public List<List<PolyRing>> Polygons = new List<List<PolyRing>>();
        public int ColorIndex; // 1..N
        public string Continent;
        public string Ideology;
        public int CapitalStateId;
        public int CapitalProvId;
        public int TotalManpower;
        public double LandCells;
        public bool IsPatria1936;
        public string FullName;
        public string Adjective;
        public string LeaderHint;
    }

    class SubdivisionRecord
    {
        public string Id;
        public string Name;
        public string ParentCountry;
        public double LabelX, LabelY;
        public List<List<PolyRing>> Polygons = new List<List<PolyRing>>();
        public int SubIndex; // 1..M
    }

    class CityRecord
    {
        public string Id;
        public string Name;
        public string ParentCountry;
        public string Subdivision;
        public double X, Y;
        public double Population;
        public string NameStatus = "";
    }

    class RiverReach
    {
        public List<float[]> Points = new List<float[]>();
        public double AreaKm2;
        public double Discharge;
        public string Name;
        public bool IsTributary;
        public string RegionId = "";
    }

    class ResourceDistrict
    {
        public int MinIdx;
        public string StateName;
        public double X, Y;
        public double Score;
    }

    class WorldRegion
    {
        public string Id;
        public double[] Bounds; // x, y, w, h
        public int W, H;
        public bool Protected;
        public byte[] Land;
        public short[] Elev;
        public byte[] Kg;
        public byte[] Bio;
        public byte[] Soil;
        public byte[] Fert;
        public byte[] Canopy;
        public List<RiverReach> Rivers = new List<RiverReach>();
    }

    class DesiaData
    {
        public double Scale;
        public List<CountryRecord> Countries = new List<CountryRecord>();
        public List<SubdivisionRecord> Subdivisions = new List<SubdivisionRecord>();
        public List<CityRecord> Cities = new List<CityRecord>();
        public List<WorldRegion> Regions = new List<WorldRegion>();
        public List<RiverReach> PatriaRivers = new List<RiverReach>();
        public List<ResourceDistrict> PatriaResources = new List<ResourceDistrict>();
        public Dictionary<string, int> StatePop1980 = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        public string[] ClimateCodes;
        public string[] BiomeNames;
        public bool UsePatria1936;
        public bool UsePatria1916;
        public List<CountryRecord> Patria1936Countries = new List<CountryRecord>();
        public List<CountryRecord> Patria1916Countries = new List<CountryRecord>();
        public List<CountryRecord> Reserved1916Countries = new List<CountryRecord>();
        public List<CountryRecord> ProvisionalContinentCountries = new List<CountryRecord>();
        public Dictionary<string, string> SubOwner1936 = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, string> SubOwner1916 = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        // Full-resolution 3297x1373 Patria population density raster (inhabitants/km^2, -1 = water/no data)
        public float[] PatriaDensity;
        public double[] PatriaDensityBounds;
        public int PatriaDensityCols, PatriaDensityRows;
        public double SampleDensity(double wx, double wy)
        {
            if (PatriaDensity == null || PatriaDensityBounds == null) return -1;
            double col = (wx - PatriaDensityBounds[0]) / PatriaDensityBounds[2] * PatriaDensityCols;
            double row = (wy - PatriaDensityBounds[1]) / PatriaDensityBounds[3] * PatriaDensityRows;
            int c = (int)col, r = (int)row;
            if (c < 0 || r < 0 || c >= PatriaDensityCols || r >= PatriaDensityRows) return -1;
            return PatriaDensity[r * PatriaDensityCols + c];
        }
    }

    static class GeoData
    {
        static JavaScriptSerializer MakeSerializer()
        {
            var js = new JavaScriptSerializer();
            js.MaxJsonLength = int.MaxValue;
            js.RecursionLimit = 128;
            return js;
        }

        public static byte[] ParseHexColor(string hex, int fallbackSeed)
        {
            if (!string.IsNullOrEmpty(hex))
            {
                hex = hex.Trim().TrimStart('#');
                if (hex.Length == 6)
                {
                    byte r, g, b;
                    if (byte.TryParse(hex.Substring(0, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out r) &&
                        byte.TryParse(hex.Substring(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out g) &&
                        byte.TryParse(hex.Substring(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out b))
                    {
                        return new byte[] { r, g, b };
                    }
                }
            }
            return new byte[] { (byte)(80 + (fallbackSeed * 47) % 150), (byte)(80 + (fallbackSeed * 83) % 150), (byte)(80 + (fallbackSeed * 29) % 150) };
        }

        public static string MakeSafeFileName(string name)
        {
            var sb = new StringBuilder();
            foreach (char c in name)
            {
                if (char.IsLetterOrDigit(c) || c == ' ' || c == '-' || c == '_') sb.Append(c);
                else if (c == '\u00DF') sb.Append("ss");
            }
            string s = sb.ToString().Trim();
            while (s.Contains("  ")) s = s.Replace("  ", " ");
            return string.IsNullOrEmpty(s) ? "Nation" : s;
        }

        public static string MakeAsciiKey(string name)
        {
            string norm = name.Replace("\u00DF", "ss").Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder();
            foreach (char c in norm)
            {
                var cat = CharUnicodeInfo.GetUnicodeCategory(c);
                if (cat == UnicodeCategory.NonSpacingMark) continue;
                if (char.IsLetterOrDigit(c)) sb.Append(c);
                else if (sb.Length > 0 && sb[sb.Length - 1] != '_') sb.Append('_');
            }
            return sb.ToString().Trim('_');
        }

        public static byte[] GunzipBytes(string base64)
        {
            byte[] comp = Convert.FromBase64String(base64);
            using (var ms = new MemoryStream(comp))
            using (var gz = new GZipStream(ms, CompressionMode.Decompress))
            using (var outMs = new MemoryStream())
            {
                gz.CopyTo(outMs);
                return outMs.ToArray();
            }
        }

        static short[] DecodeDelta16(byte[] raw, int w, int h)
        {
            int n = w * h;
            var arr = new short[n];
            Buffer.BlockCopy(raw, 0, arr, 0, Math.Min(raw.Length, n * 2));
            for (int y = 0; y < h; y++)
            {
                int row = y * w;
                int acc = arr[row];
                for (int x = 1; x < w; x++)
                {
                    acc += arr[row + x];
                    arr[row + x] = (short)acc;
                }
            }
            return arr;
        }

        static short[] DecodeInt16(byte[] raw, int n)
        {
            var arr = new short[n];
            Buffer.BlockCopy(raw, 0, arr, 0, Math.Min(raw.Length, n * 2));
            return arr;
        }

        static byte[] DecodeUint8(byte[] raw, int n)
        {
            if (raw.Length == n) return raw;
            var arr = new byte[n];
            Buffer.BlockCopy(raw, 0, arr, 0, Math.Min(raw.Length, n));
            return arr;
        }

        static double ToDouble(object o)
        {
            if (o == null) return 0;
            return Convert.ToDouble(o, CultureInfo.InvariantCulture);
        }

        static List<List<PolyRing>> ParseMultiPolygon(object geomObj)
        {
            var res = new List<List<PolyRing>>();
            var geom = geomObj as Dictionary<string, object>;
            if (geom == null) return res;
            string type = Convert.ToString(geom.ContainsKey("type") ? geom["type"] : "");
            var coords = geom.ContainsKey("coordinates") ? geom["coordinates"] as object[] : null;
            if (coords == null) return res;

            if (type == "MultiPolygon")
            {
                foreach (var polyObj in coords)
                {
                    var poly = ParsePolygonRings(polyObj as object[]);
                    if (poly.Count > 0) res.Add(poly);
                }
            }
            else if (type == "Polygon")
            {
                var poly = ParsePolygonRings(coords);
                if (poly.Count > 0) res.Add(poly);
            }
            return res;
        }

        static List<PolyRing> ParsePolygonRings(object[] ringsObj)
        {
            var poly = new List<PolyRing>();
            if (ringsObj == null) return poly;
            foreach (var ringObj in ringsObj)
            {
                var pts = ringObj as object[];
                if (pts == null || pts.Length < 3) continue;
                var rx = new float[pts.Length];
                var ry = new float[pts.Length];
                for (int i = 0; i < pts.Length; i++)
                {
                    var pt = pts[i] as object[];
                    if (pt == null || pt.Length < 2) continue;
                    rx[i] = (float)ToDouble(pt[0]);
                    ry[i] = (float)ToDouble(pt[1]);
                }
                poly.Add(new PolyRing { X = rx, Y = ry });
            }
            return poly;
        }

        public static void LoadInitial(string workspaceRoot, DesiaData data)
        {
            string path = Path.Combine(workspaceRoot, "data", "patria", "00_initial.part.html");
            Console.WriteLine("Loading initial features from " + path + " ...");
            string text = File.ReadAllText(path, Encoding.UTF8);
            int eq = text.IndexOf("const initial=");
            if (eq < 0) throw new InvalidDataException("Missing const initial= in 00_initial.part.html");
            int start = text.IndexOf('{', eq);
            int end = text.LastIndexOf('}');
            string json = text.Substring(start, end - start + 1);

            var js = MakeSerializer();
            var root = (Dictionary<string, object>)js.DeserializeObject(json);
            data.Scale = ToDouble(root["scale"]);

            // Demographics state pop (Patria)
            if (root.ContainsKey("demographics"))
            {
                var demo = root["demographics"] as Dictionary<string, object>;
                if (demo != null && demo.ContainsKey("states"))
                {
                    var states = demo["states"] as object[];
                    if (states != null)
                    {
                        foreach (var s in states)
                        {
                            var sd = s as Dictionary<string, object>;
                            if (sd == null) continue;
                            string sname = sd.ContainsKey("name") ? Convert.ToString(sd["name"]) : "";
                            double pop = sd.ContainsKey("population") ? ToDouble(sd["population"]) : 0;
                            if (pop <= 0 && sd.ContainsKey("population_1980")) pop = ToDouble(sd["population_1980"]);
                            if (pop <= 0 && sd.ContainsKey("total")) pop = ToDouble(sd["total"]);
                            if (!string.IsNullOrEmpty(sname) && pop > 0)
                                data.StatePop1980[sname] = (int)Math.Round(pop);
                        }
                    }
                }
            }

            var usedTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            // Reserve a few vanilla tags that might confuse script parsers (not strictly required with replace_path, but good hygiene)
            usedTags.Add("CON"); usedTags.Add("PRN"); usedTags.Add("AUX"); usedTags.Add("NUL");

            var features = (object[])root["features"];
            int cIdx = 0, sIdx = 0;
            foreach (var fObj in features)
            {
                var f = fObj as Dictionary<string, object>;
                if (f == null) continue;
                string kind = Convert.ToString(f["kind"]);
                if (kind == "country")
                {
                    cIdx++;
                    string name = Convert.ToString(f["name"]);
                    var rgb = ParseHexColor(f.ContainsKey("color") ? Convert.ToString(f["color"]) : null, cIdx);
                    var label = f.ContainsKey("label") ? f["label"] as object[] : null;
                    double lx = (label != null && label.Length >= 2) ? ToDouble(label[0]) : 1024;
                    double ly = (label != null && label.Length >= 2) ? ToDouble(label[1]) : 512;
                    string tag = AssignTag(name, usedTags);
                    var rec = new CountryRecord
                    {
                        Id = Convert.ToString(f["id"]),
                        Name = name,
                        Tag = tag,
                        SafeName = MakeSafeFileName(name),
                        R = rgb[0],
                        G = rgb[1],
                        B = rgb[2],
                        LabelX = lx,
                        LabelY = ly,
                        Area = f.ContainsKey("area") ? ToDouble(f["area"]) : 0,
                        Wiki = f.ContainsKey("wiki") ? Convert.ToString(f["wiki"]) : "",
                        Polygons = ParseMultiPolygon(f.ContainsKey("geometry") ? f["geometry"] : null),
                        ColorIndex = cIdx,
                        Continent = ClassifyContinent(lx, ly),
                        Ideology = PickIdeology(cIdx, name)
                    };
                    data.Countries.Add(rec);
                }
                else if (kind == "subdivision")
                {
                    sIdx++;
                    var label = f.ContainsKey("label") ? f["label"] as object[] : null;
                    var rec = new SubdivisionRecord
                    {
                        Id = Convert.ToString(f["id"]),
                        Name = Convert.ToString(f["name"]),
                        ParentCountry = f.ContainsKey("parent") ? Convert.ToString(f["parent"]) : "",
                        LabelX = (label != null && label.Length >= 2) ? ToDouble(label[0]) : 0,
                        LabelY = (label != null && label.Length >= 2) ? ToDouble(label[1]) : 0,
                        Polygons = ParseMultiPolygon(f.ContainsKey("geometry") ? f["geometry"] : null),
                        SubIndex = sIdx
                    };
                    data.Subdivisions.Add(rec);
                }
                else if (kind == "city")
                {
                    var geom = f.ContainsKey("geometry") ? f["geometry"] as Dictionary<string, object> : null;
                    var coords = (geom != null && geom.ContainsKey("coordinates")) ? geom["coordinates"] as object[] : null;
                    if (coords == null || coords.Length < 2) continue;
                    double pop = 0;
                    if (f.ContainsKey("population_estimate_1980") && f["population_estimate_1980"] != null)
                        pop = ToDouble(f["population_estimate_1980"]);
                    else if (f.ContainsKey("population_max") && f["population_max"] != null)
                        pop = ToDouble(f["population_max"]);
                    else if (f.ContainsKey("population_min") && f["population_min"] != null)
                        pop = ToDouble(f["population_min"]);

                    data.Cities.Add(new CityRecord
                    {
                        Id = Convert.ToString(f["id"]),
                        Name = Convert.ToString(f["name"]),
                        ParentCountry = f.ContainsKey("parent") ? Convert.ToString(f["parent"]) : "",
                        Subdivision = f.ContainsKey("subdivision") ? Convert.ToString(f["subdivision"]) : "",
                        X = ToDouble(coords[0]),
                        Y = ToDouble(coords[1]),
                        Population = pop,
                        NameStatus = f.ContainsKey("name_status") && f["name_status"] != null ? Convert.ToString(f["name_status"]) : ""
                    });
                }
            }
            Console.WriteLine("  Countries={0}, Subdivisions={1}, Cities={2}", data.Countries.Count, data.Subdivisions.Count, data.Cities.Count);
        }

        // Replaces 1980 Patria countries with the exact 1936 (snapshot m=1557, 1927-10) Patria states
        // and re-maps all 69 Patria subdivisions to their 1936 owners. Non-Patria continents are kept
        // intact for coastline/province generation and treated as GER placeholder in GeoOnlyBuilder.
        public static void LoadPatria1936(string workspaceRoot, DesiaData data)
        {
            const int TargetSnapshotMonth = 1557; // 1927-10: active unchanged until 1947-03 (m=1790)
            string path = Path.Combine(workspaceRoot, "data", "patria", "00_initial.part.html");
            Console.WriteLine("Loading 1936 Patria snapshot (m={0}, 1927-10 -> 1947-03) from {1} ...", TargetSnapshotMonth, path);
            string text = File.ReadAllText(path, Encoding.UTF8);
            int eq = text.IndexOf("const initial=");
            if (eq < 0) throw new InvalidDataException("Missing const initial= in 00_initial.part.html");
            int start = text.IndexOf('{', eq);
            int end = text.LastIndexOf('}');
            string json = text.Substring(start, end - start + 1);

            var js = MakeSerializer();
            var root = (Dictionary<string, object>)js.DeserializeObject(json);
            var hist = root["historical"] as Dictionary<string, object>;
            if (hist == null) throw new InvalidDataException("Missing initial.historical in 00_initial.part.html");
            var histCountries = hist["countries"] as Dictionary<string, object>;
            var snapshots = hist["snapshots"] as object[];
            Dictionary<string, object> snap = null;
            foreach (var snObj in snapshots)
            {
                var sn = snObj as Dictionary<string, object>;
                if (sn != null && Convert.ToInt32(sn["month"]) == TargetSnapshotMonth) { snap = sn; break; }
            }
            if (snap == null) throw new InvalidDataException("Snapshot m=" + TargetSnapshotMonth + " not found");

            // Map 69 subdivision names -> 1936 owner name
            data.SubOwner1936.Clear();
            var owners = snap["owners"] as Dictionary<string, object>;
            if (owners != null)
            {
                foreach (var kv in owners)
                    data.SubOwner1936[kv.Key] = Convert.ToString(kv.Value);
            }
            // Free State of Puteoli (est. 1922, independent/contested per wiki & user request)
            data.SubOwner1936["Puteoli"] = "Puteoli";

            // Collect 1980 Patria country names (so we drop every single 1980 Patria polygon cleanly)
            var patria1980Names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var s in data.Subdivisions)
                if (!string.IsNullOrEmpty(s.ParentCountry)) patria1980Names.Add(s.ParentCountry);

            // Drop all 1980 Patria countries (keep non-Patria continents untouched)
            var kept = new List<CountryRecord>();
            foreach (var c in data.Countries)
            {
                if (c.Continent == "europe" || patria1980Names.Contains(c.Name)) continue;
                kept.Add(c);
            }
            int removed = data.Countries.Count - kept.Count;

            // Safe non-colliding tags verified against vanilla HOI4 v1.20 00_countries.txt
            // (HOL is Holland, ANG is Angola -> use HLT and AGL!)
            var tagMap = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
            {
                // { TAG, ideology, fullName, adjective }
                { "Holtania",  new[] { "HLT", "neutrality", "Confederate States of Holtania", "Holtanian" } },
                { "Wulkow",    new[] { "WLK", "communism",  "Wulkow",                         "Wulkowan" } },
                { "Nobrosia",  new[] { "NBR", "neutrality", "Kingdom of Nobrosia",            "Nobrosian" } },
                { "Pattenmar", new[] { "PTM", "democratic", "Republic of Pattenmar",          "Pattenmarian" } },
                { "Avtruska",  new[] { "AVT", "neutrality", "Kingdom of Avtruska",            "Avtruskan" } },
                { "Anglun",    new[] { "AGL", "democratic", "Anglun",                         "Anglunian" } }
            };

            data.Patria1936Countries.Clear();
            var cids = snap["countries"] as object[];
            int seed = 1;
            foreach (var cidObj in cids)
            {
                string cid = Convert.ToString(cidObj);
                var hc = histCountries[cid] as Dictionary<string, object>;
                if (hc == null) continue;
                string name = Convert.ToString(hc["name"]);
                string[] meta;
                if (!tagMap.TryGetValue(name, out meta))
                    throw new InvalidDataException("Unexpected 1936 Patria state: " + name);
                var rgb = ParseHexColor(hc.ContainsKey("color") ? Convert.ToString(hc["color"]) : null, seed++);
                var label = hc.ContainsKey("label") ? hc["label"] as object[] : null;
                double lx = (label != null && label.Length >= 2) ? ToDouble(label[0]) : 1650;
                double ly = (label != null && label.Length >= 2) ? ToDouble(label[1]) : 380;
                var rec = new CountryRecord
                {
                    Id = cid,
                    Name = name,
                    Tag = meta[0],
                    SafeName = MakeSafeFileName(name),
                    R = rgb[0],
                    G = rgb[1],
                    B = rgb[2],
                    LabelX = lx,
                    LabelY = ly,
                    Wiki = hc.ContainsKey("wiki") ? Convert.ToString(hc["wiki"]) : "",
                    Polygons = ParseMultiPolygon(hc.ContainsKey("geometry") ? hc["geometry"] : null),
                    Continent = "europe",
                    Ideology = meta[1],
                    FullName = meta[2],
                    Adjective = meta[3],
                    IsPatria1936 = true
                };
                data.Patria1936Countries.Add(rec);
                kept.Add(rec);
            }

            // Carve out Free State of Puteoli (PUT) from its exact patria-sub-49 polygon LAST so it cleanly overrides Holtania
            SubdivisionRecord putSub = null;
            foreach (var s in data.Subdivisions)
                if (string.Equals(s.Name, "Puteoli", StringComparison.OrdinalIgnoreCase)) { putSub = s; break; }
            if (putSub != null)
            {
                var putRec = new CountryRecord
                {
                    Id = putSub.Id,
                    Name = "Puteoli",
                    Tag = "PUT",
                    SafeName = "Puteoli",
                    R = 154, // #9aa6d5 (exact DesiaGIS Puteoli subdivision color)
                    G = 166,
                    B = 213,
                    LabelX = putSub.LabelX,
                    LabelY = putSub.LabelY,
                    Polygons = putSub.Polygons,
                    Continent = "europe",
                    Ideology = "neutrality",
                    FullName = "Free State of Puteoli",
                    Adjective = "Puteolian",
                    IsPatria1936 = true
                };
                data.Patria1936Countries.Add(putRec);
                kept.Add(putRec);
            }

            // Re-index ColorIndex 1..N deterministically (non-Patria first, 7 Patria 1936 nations last)
            for (int i = 0; i < kept.Count; i++) kept[i].ColorIndex = i + 1;
            data.Countries = kept;

            // Update all 69 Patria subdivisions to their exact 1936 owner
            int remapped = 0;
            foreach (var s in data.Subdivisions)
            {
                string owner;
                if (data.SubOwner1936.TryGetValue(s.Name, out owner))
                {
                    s.ParentCountry = owner;
                    remapped++;
                }
            }

            data.UsePatria1936 = true;
            Console.WriteLine("  Replaced {0} 1980 Patria entries with {1} exact 1936 Patria nations; remapped {2}/{3} subdivisions",
                removed, data.Patria1936Countries.Count, remapped, data.Subdivisions.Count);
            foreach (var p in data.Patria1936Countries)
                Console.WriteLine("    [{0}] {1} ({2}, rgb={3},{4},{5}, polys={6})",
                    p.Tag, p.Name, p.Ideology, p.R, p.G, p.B, p.Polygons.Count);
        }

        // Loads January 1, 1916 Patria from DesiaGIS snapshot m=1415 (1915-12, post-Treaty of Rusicade
        // & Almstadt accession), applies the wiki-documented 3-way Wulkow partition (SVW / WRW / WUK),
        // reserves NBR / PTM / PUT / DNT for later transitions, and defines 3 provisional continent tags
        // (DNW / DSW / DSC) to replace GER outside Patria.
        public static void LoadPatria1916(string workspaceRoot, DesiaData data)
        {
            const int TargetSnapshotMonth = 1415; // 1915-12: latest snapshot on or before 1916-01-01
            string path = Path.Combine(workspaceRoot, "data", "patria", "00_initial.part.html");
            Console.WriteLine("Loading 1916 Patria snapshot (m={0}, 1915-12) from {1} ...", TargetSnapshotMonth, path);
            string text = File.ReadAllText(path, Encoding.UTF8);
            int eq = text.IndexOf("const initial=");
            if (eq < 0) throw new InvalidDataException("Missing const initial= in 00_initial.part.html");
            int start = text.IndexOf('{', eq);
            int end = text.LastIndexOf('}');
            string json = text.Substring(start, end - start + 1);

            var js = MakeSerializer();
            var root = (Dictionary<string, object>)js.DeserializeObject(json);
            var hist = root["historical"] as Dictionary<string, object>;
            if (hist == null) throw new InvalidDataException("Missing initial.historical in 00_initial.part.html");
            var histCountries = hist["countries"] as Dictionary<string, object>;
            var snapshots = hist["snapshots"] as object[];
            Dictionary<string, object> snap = null;
            foreach (var snObj in snapshots)
            {
                var sn = snObj as Dictionary<string, object>;
                if (sn != null && Convert.ToInt32(sn["month"]) == TargetSnapshotMonth) { snap = sn; break; }
            }
            if (snap == null) throw new InvalidDataException("Snapshot m=" + TargetSnapshotMonth + " not found");

            data.SubOwner1916.Clear();
            var owners = snap["owners"] as Dictionary<string, object>;
            if (owners != null)
            {
                foreach (var kv in owners)
                    data.SubOwner1916[kv.Key] = Convert.ToString(kv.Value);
            }

            // Per Treaty of Rusicade (7 Sep 1915, user-verified map & wiki):
            //   SVW formally annexed Lusitania, Puteoli, Misenum, and Savaria.
            //   Remaining Nobrosia (Carteia, Cibalae, Eporidia, Venusia, SE North Nobrosia) and Pattenmar stay in Avtruska.
            data.SubOwner1916["Misenum"] = "Wulkow";
            data.SubOwner1916["Puteoli"] = "Wulkow";
            data.SubOwner1916["Pattenmar"] = "Avtruska";
            data.SubOwner1916["Carteia"] = "Avtruska";
            data.SubOwner1916["Cibalae"] = "Avtruska";
            data.SubOwner1916["Eporidia"] = "Avtruska";
            data.SubOwner1916["Venusia"] = "Avtruska";
            data.SubOwner1916["North Nobrosia"] = "Avtruska";

            // Drop all 1980 Patria countries; keep non-Patria continents for exact coastline/province ID preservation
            var patria1980Names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var s in data.Subdivisions)
                if (!string.IsNullOrEmpty(s.ParentCountry)) patria1980Names.Add(s.ParentCountry);

            var kept = new List<CountryRecord>();
            foreach (var c in data.Countries)
            {
                if (c.Continent == "europe" || patria1980Names.Contains(c.Name)) continue;
                kept.Add(c);
            }
            int removed = data.Countries.Count - kept.Count;

            // Core 1916 Patria countries mapped from m=1415 (Wulkow geometry becomes SVW base;
            // WRW & WUK are carved cleanly at state/province level in Patria1916Builder so province IDs stay identical!)
            var tagMap = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
            {
                // { TAG, ideology, fullName, adjective, leader, mapName }
                { "Holtania", new[] { "HLT", "neutrality", "Confederate States of Holtania", "Holtanian", "Antonius V", "Holtania" } },
                { "Avtruska", new[] { "AVT", "neutrality", "Kingdom of Avtruska",            "Avtruskan", "Johan II",   "Avtruska" } },
                { "Anglun",   new[] { "AGL", "democratic", "Union of Anglun",                "Anglunian", "Claus Brandt", "Anglun" } },
                { "Wulkow",   new[] { "SVW", "communism",  "Socialist People's Republic of Wulkow", "Wulkowan", "Hugo Neuner", "Wulkow" } }
            };

            data.Patria1916Countries.Clear();
            var cids = snap["countries"] as object[];
            int seed = 1;
            foreach (var cidObj in cids)
            {
                string cid = Convert.ToString(cidObj);
                var hc = histCountries[cid] as Dictionary<string, object>;
                if (hc == null) continue;
                string name = Convert.ToString(hc["name"]);
                string[] meta;
                if (!tagMap.TryGetValue(name, out meta)) continue;
                var rgb = ParseHexColor(hc.ContainsKey("color") ? Convert.ToString(hc["color"]) : null, seed++);
                if (meta[0] == "SVW") { rgb[0] = 184; rgb[1] = 74; rgb[2] = 57; } // distinct crimson-rust for SVW
                var label = hc.ContainsKey("label") ? hc["label"] as object[] : null;
                double lx = (label != null && label.Length >= 2) ? ToDouble(label[0]) : 1650;
                double ly = (label != null && label.Length >= 2) ? ToDouble(label[1]) : 380;
                var rec = new CountryRecord
                {
                    Id = cid,
                    Name = meta[0] == "SVW" ? "Socialist Wulkow" : name,
                    Tag = meta[0],
                    SafeName = meta[0] == "SVW" ? "Socialist Wulkow" : MakeSafeFileName(name),
                    R = rgb[0],
                    G = rgb[1],
                    B = rgb[2],
                    LabelX = lx,
                    LabelY = ly,
                    Wiki = hc.ContainsKey("wiki") ? Convert.ToString(hc["wiki"]) : "",
                    Polygons = ParseMultiPolygon(hc.ContainsKey("geometry") ? hc["geometry"] : null),
                    Continent = "europe",
                    Ideology = meta[1],
                    FullName = meta[2],
                    Adjective = meta[3],
                    LeaderHint = meta[4],
                    IsPatria1936 = true
                };
                data.Patria1916Countries.Add(rec);
                kept.Add(rec);
            }

            // Add the 2 additional 1916 Wulkow states.
            // WUK carries an exact wiki-verified polygon (clipped strictly to SVW/m=1415 Wulkow pixels in MapBuilder)
            // so Lüchow-Jeßnitz, Madfeld, Reichenbach, Flensburg, Bad Karlshafen, Vorstetten, Aschaffenburg, Collenberg,
            // Herne, Falkenau, and Vorra sit cleanly in WUK with zero shared Voronoi cells against SVW/WRW!
            data.Patria1916Countries.Add(new CountryRecord
            {
                Id = "override-wrw-1916", Name = "Workers' Wulkow", Tag = "WRW", SafeName = "Workers Wulkow",
                R = 217, G = 122, B = 74, Continent = "europe", Ideology = "communism",
                FullName = "Workers' Republic of Wulkow", Adjective = "Wulkowan", LeaderHint = "Paul Rorer"
            });
            var wukRec = new CountryRecord
            {
                Id = "override-wuk-1916", Name = "Kingdom of Wulkow", Tag = "WUK", SafeName = "Kingdom of Wulkow",
                R = 207, G = 148, B = 75, Continent = "europe", Ideology = "neutrality",
                FullName = "Kingdom of Wulkow", Adjective = "Royal Wulkowan", LeaderHint = "Fridrik II",
                IsPatria1936 = true
            };
            {
                // Organic wiki-verified Kingdom of Wulkow (WUK) ceasefire line (clockwise from Lüchow–Jeßnitz front):
                // Keeps Alpirsbach (1673.2,330.7), Auma-Weidatal (1677.0,333.4), Annaburg (1671.1,333.8), Coswig (1674.5,335.6) in SVW;
                // keeps Böhrigen (1755.4,332.1), Bad Camberg (1753.3,334.0), Weira (1755.0,329.0), Crostwitz (1747.1,328.4),
                // Lohr (1754.1,323.4), Döschütz (1748.7,320.6), Vreden (1759.8,320.8) in WRW;
                // keeps Desavia (1671.8,345.0), Emesa (1679.9,347.1), Zielitz (1689.0,344.6), Vigueria (1691.2,347.4) in SVW;
                // keeps Lüchow, Aurich, Jeßnitz, Madfeld, Reichenbach, Flensburg, Bad Karlshafen, Vorstetten,
                // Aschaffenburg, Collenberg, Herne, Colnrade, Vorra, Falkenau, Gärtitz, Eichardt in WUK.
                float[] ctrlX = {
                    1670.8f, 1673.0f, 1676.8f, 1680.2f, 1684.5f, 1689.0f,
                    1692.5f, 1696.0f, 1702.5f, 1711.0f, 1720.0f, 1728.0f,
                    1735.0f, 1742.5f, 1749.5f, 1756.0f, 1764.0f, 1780.0f, 1796.0f,
                    1796.0f, 1758.0f, 1735.0f, 1712.0f, 1699.0f, 1692.5f,
                    1690.2f, 1684.2f, 1679.8f, 1675.0f, 1670.6f
                };
                float[] ctrlY = {
                    337.2f, 336.9f, 336.4f, 334.6f, 334.0f, 331.8f,
                    328.0f, 323.8f, 322.0f, 323.2f, 327.0f, 331.2f,
                    334.4f, 335.4f, 335.6f, 335.8f, 336.6f, 338.8f, 340.0f,
                    356.0f, 355.0f, 355.0f, 355.0f, 354.0f, 343.6f,
                    343.5f, 343.0f, 342.0f, 340.6f, 339.4f
                };
                // Smooth closed Catmull-Rom curve + subtle organic terrain wobble (keeps cities safely inside!)
                var sx = new List<float>();
                var sy = new List<float>();
                int m = ctrlX.Length;
                const int sub = 6;
                for (int i = 0; i < m; i++)
                {
                    int i0 = (i - 1 + m) % m, i1 = i, i2 = (i + 1) % m, i3 = (i + 2) % m;
                    for (int s = 0; s < sub; s++)
                    {
                        float t = s / (float)sub, t2 = t * t, t3 = t2 * t;
                        float px = 0.5f * ((2f * ctrlX[i1]) +
                            (-ctrlX[i0] + ctrlX[i2]) * t +
                            (2f * ctrlX[i0] - 5f * ctrlX[i1] + 4f * ctrlX[i2] - ctrlX[i3]) * t2 +
                            (-ctrlX[i0] + 3f * ctrlX[i1] - 3f * ctrlX[i2] + ctrlX[i3]) * t3);
                        float py = 0.5f * ((2f * ctrlY[i1]) +
                            (-ctrlY[i0] + ctrlY[i2]) * t +
                            (2f * ctrlY[i0] - 5f * ctrlY[i1] + 4f * ctrlY[i2] - ctrlY[i3]) * t2 +
                            (-ctrlY[i0] + 3f * ctrlY[i1] - 3f * ctrlY[i2] + ctrlY[i3]) * t3);
                        // Gentle deterministic natural jitter along the ceasefire line (never alters southern AVT clip)
                        if (py < 344.5f)
                        {
                            float ph = i * 1.7f + s * 0.65f;
                            py += 0.38f * (float)Math.Sin(ph) + 0.18f * (float)Math.Cos(ph * 2.3f);
                            px += 0.25f * (float)Math.Cos(ph * 1.4f);
                        }
                        sx.Add(px);
                        sy.Add(py);
                    }
                }
                wukRec.Polygons.Add(new List<PolyRing> { new PolyRing { X = sx.ToArray(), Y = sy.ToArray() } });
            }
            data.Patria1916Countries.Add(wukRec);
            kept.Add(wukRec);

            // Provisional tags for the 3 non-Patria continents (easy to replace with real lore nations later)
            data.ProvisionalContinentCountries.Clear();
            data.ProvisionalContinentCountries.Add(new CountryRecord
            {
                Id = "prov-dnw", Name = "Northwest Desia", Tag = "DNW", SafeName = "Northwest Desia",
                R = 111, G = 135, B = 153, Continent = "north_america", Ideology = "neutrality",
                FullName = "Northwest Desia (Provisional)", Adjective = "Northwestern", LeaderHint = "Provisional Council"
            });
            data.ProvisionalContinentCountries.Add(new CountryRecord
            {
                Id = "prov-dsw", Name = "Southwest Desia", Tag = "DSW", SafeName = "Southwest Desia",
                R = 140, G = 122, B = 107, Continent = "south_america", Ideology = "neutrality",
                FullName = "Southwest Desia (Provisional)", Adjective = "Southwestern", LeaderHint = "Provisional Council"
            });
            data.ProvisionalContinentCountries.Add(new CountryRecord
            {
                Id = "prov-dsc", Name = "Southcentral Desia", Tag = "DSC", SafeName = "Southcentral Desia",
                R = 125, G = 138, B = 117, Continent = "asia", Ideology = "neutrality",
                FullName = "Southcentral Desia (Provisional)", Adjective = "Southcentral", LeaderHint = "Provisional Council"
            });

            // Reserved tags for post-1916 historical transitions (no starting territory on 1916.1.1!)
            data.Reserved1916Countries.Clear();
            data.Reserved1916Countries.Add(new CountryRecord
            {
                Id = "res-nbr", Name = "Nobrosia", Tag = "NBR", SafeName = "Nobrosia",
                R = 0, G = 148, B = 255, Continent = "europe", Ideology = "neutrality",
                FullName = "Kingdom of Nobrosia", Adjective = "Nobrosian", LeaderHint = "Servian V"
            });
            data.Reserved1916Countries.Add(new CountryRecord
            {
                Id = "res-ptm", Name = "Pattenmar", Tag = "PTM", SafeName = "Pattenmar",
                R = 191, G = 80, B = 232, Continent = "europe", Ideology = "democratic",
                FullName = "Republic of Pattenmar", Adjective = "Pattenmarian", LeaderHint = "Provisional Diet"
            });
            data.Reserved1916Countries.Add(new CountryRecord
            {
                Id = "res-put", Name = "Puteoli", Tag = "PUT", SafeName = "Puteoli",
                R = 154, G = 166, B = 213, Continent = "europe", Ideology = "neutrality",
                FullName = "Free State of Puteoli", Adjective = "Puteolian", LeaderHint = "Provisional Council"
            });
            data.Reserved1916Countries.Add(new CountryRecord
            {
                Id = "res-dnt", Name = "Duntesca", Tag = "DNT", SafeName = "Duntesca",
                R = 128, G = 128, B = 128, Continent = "europe", Ideology = "neutrality",
                FullName = "Kingdom of Duntesca", Adjective = "Duntescan", LeaderHint = "Ioannes I"
            });

            // Re-index ColorIndex 1..N (non-Patria first, 4 core Patria geometry owners last)
            for (int i = 0; i < kept.Count; i++) kept[i].ColorIndex = i + 1;
            data.Countries = kept;

            // Update all 69 Patria subdivisions to their m=1415 owner (keeping "Wulkow" consistent with SVW base record)
            int remapped = 0;
            CountryRecord svwRec = null;
            foreach (var p16 in data.Patria1916Countries) if (p16.Tag == "SVW") svwRec = p16;
            foreach (var s in data.Subdivisions)
            {
                string owner;
                if (data.SubOwner1916.TryGetValue(s.Name, out owner))
                {
                    s.ParentCountry = string.Equals(owner, "Wulkow", StringComparison.OrdinalIgnoreCase) ? "Socialist Wulkow" : owner;
                    remapped++;
                }
                // Treaty of Rusicade (1915): attach exact Puteoli & Misenum polygons to SVW (overrides AVT/HLT)
                if (svwRec != null && (string.Equals(s.Name, "Puteoli", StringComparison.OrdinalIgnoreCase) ||
                                       string.Equals(s.Name, "Misenum", StringComparison.OrdinalIgnoreCase)))
                {
                    svwRec.Polygons.AddRange(s.Polygons);
                }
            }
            // Also attach the exact Treaty of Rusicade belt across NW/N North Nobrosia (Lusitania + N Puteoli + N Misenum + Savaria)
            // matching the wiki city list & user map (Bastoria, Velzhenium, Straubenesis, Lindorfium, Vesuna, Urbacia, Geslavia,
            // Reudria, Desavia, Nacium, Emesa, Zielitz, Iculisma, Vigueria, Cidamus, Sutrium, Novaria, Carsiae, Pafca, Estarrum, Asprolium)
            // while leaving Arbeia, Navasia, Evodropolis, Lulfetia, Taparua, Blanasta, Imorentia, Binum, Sinuessa in AVT
            // and Callisum, Favala, Lupiae, Pecaia, Vellestoia, Volkmarsen in HLT.
            if (svwRec != null)
            {
                float[] rx = {
                    1641.5f, 1641.5f, 1645.2f, 1644.5f, 1648.8f, 1650.8f, 1653.4f,
                    1656.5f, 1665.2f, 1679.8f, 1684.6f, 1687.4f, 1690.5f, 1694.4f,
                    1696.0f, 1693.5f, 1693.2f, 1692.4f, 1687.3f, 1680.0f, 1673.0f,
                    1665.0f, 1659.5f, 1651.5f, 1641.5f
                };
                float[] ry = {
                    333.5f, 342.0f, 343.2f, 348.0f, 352.0f, 354.8f, 355.8f,
                    359.8f, 360.4f, 361.6f, 360.6f, 359.2f, 356.8f, 355.9f,
                    352.6f, 349.6f, 346.2f, 338.0f, 338.0f, 338.0f, 338.0f,
                    336.5f, 331.5f, 330.0f, 333.5f
                };
                svwRec.Polygons.Add(new List<PolyRing> { new PolyRing { X = rx, Y = ry } });
            }

            data.UsePatria1936 = true; // reuse Patria 1:1 crop preview + subdivision border enforcement in MapBuilder
            data.UsePatria1916 = true;
            Console.WriteLine("  Replaced {0} 1980 Patria entries with 4 core m=1415 geometries -> 6 active Patria tags + 3 continent tags + 4 reserved; remapped {1}/{2} subdivisions",
                removed, remapped, data.Subdivisions.Count);
        }

        static string AssignTag(string name, HashSet<string> used)
        {
            string asc = MakeAsciiKey(name).ToUpperInvariant().Replace("_", "");
            var candidates = new List<string>();
            if (name == "CDRC") candidates.Add("CDR");
            if (name == "Sunset Valley") candidates.Add("SSV");
            if (name == "Sierra Dorada") candidates.Add("SRD");
            if (name == "Rax Colna") candidates.Add("RXC");
            if (name == "Unverified territory") candidates.Add("UNV");
            if (name == "Pinewoods") candidates.Add("PNW");
            if (name == "Donnersta\u00DF") candidates.Add("DST");
            if (name == "Donnerland") candidates.Add("DNL");
            if (asc.Length >= 3) candidates.Add(asc.Substring(0, 3));
            if (asc.Length >= 4) candidates.Add("" + asc[0] + asc[2] + asc[3]);
            if (asc.Length >= 5) candidates.Add("" + asc[0] + asc[2] + asc[4]);
            for (int i = 0; i < 26; i++)
            {
                string pre = asc.Length >= 2 ? asc.Substring(0, 2) : asc.PadRight(2, 'X');
                candidates.Add(pre + (char)('A' + i));
            }
            foreach (var c in candidates)
            {
                if (c.Length == 3 && used.Add(c)) return c;
            }
            throw new Exception("Could not assign unique tag for " + name);
        }

        static string ClassifyContinent(double x, double y)
        {
            if (x >= 1200 && y < 580) return "europe";         // Patria
            if (x < 1050 && y < 490) return "north_america";   // Northwest
            if (x < 650 && y >= 490) return "south_america";   // Southwest
            return "asia";                                     // Southcentral
        }

        static string PickIdeology(int idx, string name)
        {
            // Balanced default distribution across HOI4's 4 ideologies; easily edited in history/countries/
            if (name == "Holtania" || name == "Anglun" || name == "Nobrosia" || name == "Valanland" || name == "Lunaura")
                return "democratic";
            if (name == "Yaraktovka" || name == "Tennaire" || name == "CDRC")
                return "communism";
            if (name == "Falkenheim" || name == "Donnersta\u00DF")
                return "neutrality";
            int m = idx % 4;
            if (m == 0) return "democratic";
            if (m == 1) return "neutrality";
            if (m == 2) return "communism";
            return "fascism";
        }

        // Fast streaming extractor for the 237 MB dw-world-data JSON without loading base64 images into memory
        public static void LoadWorldRegions(string workspaceRoot, DesiaData data)
        {
            string path = Path.Combine(workspaceRoot, "data", "world", "13_dw_world_data.part.html");
            Console.WriteLine("Streaming world physical regions from " + path + " ...");
            var js = MakeSerializer();

            using (var fs = File.OpenRead(path))
            using (var sr = new StreamReader(fs, Encoding.UTF8, false, 1 << 20))
            {
                // Skip to opening '{'
                int ch;
                while ((ch = sr.Read()) != -1 && ch != '{') { }

                // Parse top-level fields by scanning keys
                while (SkipWs(sr))
                {
                    int c = sr.Peek();
                    if (c == '}') { sr.Read(); break; }
                    if (c == ',') { sr.Read(); continue; }
                    string key = ReadJsonString(sr);
                    ExpectChar(sr, ':');
                    if (key == "regions")
                    {
                        ExpectChar(sr, '[');
                        while (SkipWs(sr))
                        {
                            int rc = sr.Peek();
                            if (rc == ']') { sr.Read(); break; }
                            if (rc == ',') { sr.Read(); continue; }
                            var reg = ReadRegionObject(sr, js);
                            if (reg != null)
                            {
                                data.Regions.Add(reg);
                                Console.WriteLine("  Loaded region {0}: {1}x{2}, bounds=[{3:F1},{4:F1},{5:F1},{6:F1}], rivers={7}",
                                    reg.Id, reg.W, reg.H, reg.Bounds[0], reg.Bounds[1], reg.Bounds[2], reg.Bounds[3], reg.Rivers.Count);
                            }
                        }
                    }
                    else if (key == "meta")
                    {
                        // Extract codes & biomes from meta, skip rest
                        ReadMetaSubset(sr, data, js);
                    }
                    else
                    {
                        SkipJsonValue(sr);
                    }
                }
            }
        }

        static void ReadMetaSubset(StreamReader sr, DesiaData data, JavaScriptSerializer js)
        {
            ExpectChar(sr, '{');
            while (SkipWs(sr))
            {
                int c = sr.Peek();
                if (c == '}') { sr.Read(); break; }
                if (c == ',') { sr.Read(); continue; }
                string key = ReadJsonString(sr);
                ExpectChar(sr, ':');
                if (key == "codes")
                {
                    string raw = ReadRawJsonValue(sr);
                    data.ClimateCodes = js.Deserialize<string[]>(raw);
                }
                else if (key == "biomes")
                {
                    string raw = ReadRawJsonValue(sr);
                    data.BiomeNames = js.Deserialize<string[]>(raw);
                }
                else
                {
                    SkipJsonValue(sr);
                }
            }
        }

        static WorldRegion ReadRegionObject(StreamReader sr, JavaScriptSerializer js)
        {
            var reg = new WorldRegion();
            ExpectChar(sr, '{');
            string waterPackedB64 = null;
            int waterFormat = 1;
            var packed = new Dictionary<string, string[]>();

            while (SkipWs(sr))
            {
                int c = sr.Peek();
                if (c == '}') { sr.Read(); break; }
                if (c == ',') { sr.Read(); continue; }
                string key = ReadJsonString(sr);
                ExpectChar(sr, ':');
                if (key == "id") reg.Id = ReadJsonString(sr);
                else if (key == "w") reg.W = int.Parse(ReadRawJsonValue(sr), CultureInfo.InvariantCulture);
                else if (key == "h") reg.H = int.Parse(ReadRawJsonValue(sr), CultureInfo.InvariantCulture);
                else if (key == "protected") reg.Protected = ReadRawJsonValue(sr) == "true";
                else if (key == "bounds") reg.Bounds = js.Deserialize<double[]>(ReadRawJsonValue(sr));
                else if (key == "waterFormat") waterFormat = int.Parse(ReadRawJsonValue(sr), CultureInfo.InvariantCulture);
                else if (key == "waterPacked") waterPackedB64 = ReadJsonString(sr);
                else if (key == "packed")
                {
                    ExpectChar(sr, '{');
                    while (SkipWs(sr))
                    {
                        int pc = sr.Peek();
                        if (pc == '}') { sr.Read(); break; }
                        if (pc == ',') { sr.Read(); continue; }
                        string pk = ReadJsonString(sr);
                        ExpectChar(sr, ':');
                        if (pk == "land" || pk == "elev" || pk == "kg" || pk == "bio" || pk == "soil" || pk == "fert" || pk == "canopy")
                        {
                            // ["uint8"|"int16"|"delta16", "<b64>"]
                            string[] pair = js.Deserialize<string[]>(ReadRawJsonValue(sr));
                            packed[pk] = pair;
                        }
                        else
                        {
                            SkipJsonValue(sr);
                        }
                    }
                }
                else
                {
                    SkipJsonValue(sr);
                }
            }

            int n = reg.W * reg.H;
            if (packed.ContainsKey("land")) reg.Land = DecodeUint8(GunzipBytes(packed["land"][1]), n);
            if (packed.ContainsKey("elev"))
            {
                byte[] raw = GunzipBytes(packed["elev"][1]);
                reg.Elev = packed["elev"][0] == "delta16" ? DecodeDelta16(raw, reg.W, reg.H) : DecodeInt16(raw, n);
            }
            if (packed.ContainsKey("kg")) reg.Kg = DecodeUint8(GunzipBytes(packed["kg"][1]), n);
            if (packed.ContainsKey("bio")) reg.Bio = DecodeUint8(GunzipBytes(packed["bio"][1]), n);
            if (packed.ContainsKey("soil")) reg.Soil = DecodeUint8(GunzipBytes(packed["soil"][1]), n);
            if (packed.ContainsKey("fert")) reg.Fert = DecodeUint8(GunzipBytes(packed["fert"][1]), n);
            if (packed.ContainsKey("canopy")) reg.Canopy = DecodeUint8(GunzipBytes(packed["canopy"][1]), n);

            // Decode rivers for non-Patria regions (Patria uses 03_hydro.part.html)
            if (!string.IsNullOrEmpty(waterPackedB64) && !reg.Protected)
            {
                try
                {
                    byte[] raw = GunzipBytes(waterPackedB64);
                    string wJson = Encoding.UTF8.GetString(raw);
                    var wl = (object[])js.DeserializeObject(wJson);
                    var rivers = wl[0] as object[];
                    if (rivers != null)
                    {
                        var segs = new List<RiverReach>();
                        foreach (var rvObj in rivers)
                        {
                            var rv = rvObj as object[];
                            if (rv == null || rv.Length < 4) continue;
                            double area = rv.Length > 7 && rv[7] != null ? ToDouble(rv[7]) : ToDouble(rv[2]);
                            double q = rv.Length > 8 && rv[8] != null ? ToDouble(rv[8]) : ToDouble(rv[3]);
                            if (area < 18000 || q < 10) continue; // keep linking segments so full rivers stitch seamlessly!
                            var ptsObj = rv[1] as object[];
                            if (ptsObj == null || ptsObj.Length < 2) continue;
                            var reach = new RiverReach
                            {
                                AreaKm2 = area,
                                Discharge = q,
                                Name = rv.Length > 9 && rv[9] != null ? Convert.ToString(rv[9]) : "",
                                RegionId = reg.Id
                            };
                            foreach (var ptObj in ptsObj)
                            {
                                var pt = ptObj as object[];
                                if (pt != null && pt.Length >= 2)
                                    reach.Points.Add(new float[] { (float)ToDouble(pt[0]), (float)ToDouble(pt[1]) });
                            }
                            if (reach.Points.Count >= 2) segs.Add(reach);
                        }
                        reg.Rivers.AddRange(StitchRiverSegments(segs));
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine("  Warning: failed to decode waterPacked for " + reg.Id + ": " + ex.Message);
                }
            }
            return reg;
        }

        // Stitches short waterPacked river segments (exact endpoint-matching directed graph)
        // into full continuous upstream->downstream mainstems + tributaries for NW/SW/SC!
        static List<RiverReach> StitchRiverSegments(List<RiverReach> segs)
        {
            if (segs.Count == 0) return segs;
            Func<float[], long> keyOf = p =>
            {
                int kx = (int)Math.Round(p[0] * 20.0); // 0.05 world-unit tolerance
                int ky = (int)Math.Round(p[1] * 20.0);
                return ((long)kx << 32) | (uint)ky;
            };

            var byStart = new Dictionary<long, List<int>>();
            var inCount = new int[segs.Count];
            for (int i = 0; i < segs.Count; i++)
            {
                long sk = keyOf(segs[i].Points[0]);
                List<int> list;
                if (!byStart.TryGetValue(sk, out list)) { list = new List<int>(2); byStart[sk] = list; }
                list.Add(i);
            }
            // Count incoming edges at each segment's start so we know true headwaters (inCount == 0)
            var outByEnd = new Dictionary<long, List<int>>();
            for (int i = 0; i < segs.Count; i++)
            {
                long ek = keyOf(segs[i].Points[segs[i].Points.Count - 1]);
                List<int> targets;
                if (byStart.TryGetValue(ek, out targets))
                    foreach (int t in targets) if (t != i) inCount[t]++;
                List<int> el;
                if (!outByEnd.TryGetValue(ek, out el)) { el = new List<int>(2); outByEnd[ek] = el; }
                el.Add(i);
            }

            // Greedy longest/largest-area mainstem extraction from upstream-most unused segments
            // Sort by lowest area first when picking headwaters? No: pick segments with inCount==0, OR start from mouth walking UPSTREAM along largest area!
            var used = new bool[segs.Count];
            var result = new List<RiverReach>();
            var order = new List<int>(segs.Count);
            for (int i = 0; i < segs.Count; i++) order.Add(i);
            // Sort largest drainage area FIRST so mouths pull their longest mainstem straight upstream!
            order.Sort((a, b) => segs[b].AreaKm2.CompareTo(segs[a].AreaKm2));

            foreach (int seed in order)
            {
                if (used[seed]) continue;
                var segChain = new List<int> { seed };
                used[seed] = true;

                // Walk UPSTREAM along largest-area incoming segment
                int cur = seed;
                while (true)
                {
                    long sk = keyOf(segs[cur].Points[0]);
                    List<int> incoming;
                    if (!outByEnd.TryGetValue(sk, out incoming)) break;
                    int best = -1; double bestArea = -1;
                    foreach (int cand in incoming)
                    {
                        if (used[cand]) continue;
                        if (segs[cand].AreaKm2 > bestArea) { bestArea = segs[cand].AreaKm2; best = cand; }
                    }
                    if (best < 0) break;
                    used[best] = true;
                    segChain.Add(best);
                    cur = best;
                }
                segChain.Reverse(); // now strictly upstream -> downstream!

                // Also walk DOWNSTREAM from seed in case an unused downstream segment continues it
                cur = seed;
                while (true)
                {
                    long ek = keyOf(segs[cur].Points[segs[cur].Points.Count - 1]);
                    List<int> outgoing;
                    if (!byStart.TryGetValue(ek, out outgoing)) break;
                    int best = -1; double bestArea = -1;
                    foreach (int cand in outgoing)
                    {
                        if (used[cand]) continue;
                        if (segs[cand].AreaKm2 > bestArea) { bestArea = segs[cand].AreaKm2; best = cand; }
                    }
                    if (best < 0) break;
                    used[best] = true;
                    segChain.Add(best);
                    cur = best;
                }

                // Stitch points seamlessly
                var merged = new RiverReach
                {
                    AreaKm2 = segs[seed].AreaKm2,
                    Discharge = segs[seed].Discharge,
                    Name = segs[seed].Name,
                    RegionId = segs[seed].RegionId,
                    IsTributary = segChain[segChain.Count - 1] != seed && byStart.ContainsKey(keyOf(segs[segChain[segChain.Count - 1]].Points[segs[segChain[segChain.Count - 1]].Points.Count - 1]))
                };
                for (int c = 0; c < segChain.Count; c++)
                {
                    var pts = segs[segChain[c]].Points;
                    int startP = (c == 0) ? 0 : 1; // avoid duplicate endpoint
                    for (int p = startP; p < pts.Count; p++) merged.Points.Add(pts[p]);
                    if (segs[segChain[c]].AreaKm2 > merged.AreaKm2) merged.AreaKm2 = segs[segChain[c]].AreaKm2;
                }
                if (merged.Points.Count >= 8) result.Add(merged);
            }
            return result;
        }

        public static void LoadPatriaDensity(string workspaceRoot, DesiaData data)
        {
            string path = Path.Combine(workspaceRoot, "data", "patria", "01_population_density.part.html");
            if (!File.Exists(path)) { Console.WriteLine("  No population density raster found at " + path); return; }
            Console.WriteLine("Loading Patria population density raster from " + path + " ...");
            string text = File.ReadAllText(path, Encoding.UTF8);
            int eq = text.IndexOf("const populationDensityModel=");
            if (eq < 0) return;
            int start = text.IndexOf('{', eq);
            int end = text.LastIndexOf('}');
            var js = MakeSerializer();
            var dm = (Dictionary<string, object>)js.DeserializeObject(text.Substring(start, end - start + 1));
            var bounds = (object[])dm["bounds"];
            data.PatriaDensityBounds = new[] { ToDouble(bounds[0]), ToDouble(bounds[1]), ToDouble(bounds[2]), ToDouble(bounds[3]) };
            int cols = Convert.ToInt32(dm["columns"]), rows = Convert.ToInt32(dm["rows"]);
            data.PatriaDensityCols = cols;
            data.PatriaDensityRows = rows;
            string b64 = Convert.ToString(dm["numeric"]);
            b64 = b64.Substring(b64.IndexOf(',') + 1);
            byte[] png = Convert.FromBase64String(b64);
            var dens = new float[cols * rows];
            int valid = 0;
            using (var ms = new MemoryStream(png))
            using (var bmp = new System.Drawing.Bitmap(ms))
            {
                var bd = bmp.LockBits(new System.Drawing.Rectangle(0, 0, bmp.Width, bmp.Height),
                    System.Drawing.Imaging.ImageLockMode.ReadOnly,
                    System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                var raw = new byte[bd.Stride * bd.Height];
                System.Runtime.InteropServices.Marshal.Copy(bd.Scan0, raw, 0, raw.Length);
                bmp.UnlockBits(bd);
                for (int y = 0; y < rows; y++)
                {
                    int rOff = y * bd.Stride;
                    int dstRow = y * cols;
                    for (int x = 0; x < cols; x++)
                    {
                        int i = rOff + x * 4;
                        if (raw[i + 3] == 0) { dens[dstRow + x] = -1f; continue; }
                        int v = (raw[i + 2] << 16) | (raw[i + 1] << 8) | raw[i];
                        dens[dstRow + x] = v / 100f;
                        valid++;
                    }
                }
            }
            data.PatriaDensity = dens;
            Console.WriteLine("  Loaded density raster {0}x{1} ({2:N0} modeled land cells)", cols, rows, valid);
        }

        public static void LoadPatriaRivers(string workspaceRoot, DesiaData data)
        {
            string path = Path.Combine(workspaceRoot, "data", "patria", "03_hydro.part.html");
            Console.WriteLine("Loading Patria rivers from " + path + " ...");
            string text = File.ReadAllText(path, Encoding.UTF8);
            int eq = text.IndexOf("const hydroModel=");
            if (eq < 0) return;
            int start = text.IndexOf('{', eq);
            int end = text.LastIndexOf('}');
            string json = text.Substring(start, end - start + 1);
            var js = MakeSerializer();
            var root = (Dictionary<string, object>)js.DeserializeObject(json);
            var bounds = root["bounds"] as object[];
            double bx = ToDouble(bounds[0]), by = ToDouble(bounds[1]), bw = ToDouble(bounds[2]), bh = ToDouble(bounds[3]);
            int cols = Convert.ToInt32(root["columns"]), rows = Convert.ToInt32(root["rows"]);
            var rivers = root["rivers"] as object[];
            if (rivers == null) return;
            foreach (var rvObj in rivers)
            {
                var rv = rvObj as object[];
                if (rv == null || rv.Length < 12) continue;
                double area = ToDouble(rv[5]);
                if (area < 40000) continue; // crisp major continuous rivers (mainstems + big tributaries)
                var seq = rv[11] as object[];
                if (seq == null || seq.Length < 12) continue;
                var reach = new RiverReach
                {
                    Name = Convert.ToString(rv[0]),
                    AreaKm2 = area,
                    Discharge = ToDouble(rv[4]),
                    IsTributary = Convert.ToInt32(rv[2]) != 0,
                    RegionId = "patria"
                };
                foreach (var idxObj in seq)
                {
                    int idx = Convert.ToInt32(idxObj);
                    int r = idx / cols, c = idx % cols;
                    float x = (float)(bx + (c + 0.5) * bw / cols);
                    float y = (float)(by + (r + 0.5) * bh / rows);
                    reach.Points.Add(new float[] { x, y });
                }
                if (reach.Points.Count >= 2) data.PatriaRivers.Add(reach);
            }
            Console.WriteLine("  Major Patria rivers kept: " + data.PatriaRivers.Count);
        }

        public static void LoadPatriaResources(string workspaceRoot, DesiaData data)
        {
            string path = Path.Combine(workspaceRoot, "data", "patria", "07_resources.part.html");
            Console.WriteLine("Loading Patria mineral districts from " + path + " ...");
            string text = File.ReadAllText(path, Encoding.UTF8);
            int idx = text.IndexOf("\"districts\":[");
            if (idx < 0) return;
            int start = text.IndexOf('[', idx);
            int depth = 0, end = start;
            bool inStr = false, esc = false;
            for (int i = start; i < text.Length; i++)
            {
                char ch = text[i];
                if (inStr)
                {
                    if (esc) esc = false;
                    else if (ch == '\\') esc = true;
                    else if (ch == '"') inStr = false;
                }
                else
                {
                    if (ch == '"') inStr = true;
                    else if (ch == '[') depth++;
                    else if (ch == ']') { depth--; if (depth == 0) { end = i; break; } }
                }
            }
            string arrJson = text.Substring(start, end - start + 1);
            var js = MakeSerializer();
            var arr = (object[])js.DeserializeObject(arrJson);
            foreach (var dObj in arr)
            {
                var d = dObj as object[];
                if (d == null || d.Length < 5) continue;
                data.PatriaResources.Add(new ResourceDistrict
                {
                    MinIdx = Convert.ToInt32(d[0]),
                    StateName = Convert.ToString(d[1]),
                    X = ToDouble(d[2]),
                    Y = ToDouble(d[3]),
                    Score = ToDouble(d[4])
                });
            }
            Console.WriteLine("  Patria resource districts loaded: " + data.PatriaResources.Count);
        }

        // Minimal streaming JSON helpers
        static bool SkipWs(StreamReader sr)
        {
            int c;
            while ((c = sr.Peek()) != -1)
            {
                if (c == ' ' || c == '\t' || c == '\r' || c == '\n') sr.Read();
                else return true;
            }
            return false;
        }

        static void ExpectChar(StreamReader sr, char expected)
        {
            SkipWs(sr);
            int c = sr.Read();
            if (c != expected) throw new InvalidDataException("Expected '" + expected + "' got '" + (char)c + "'");
        }

        static string ReadJsonString(StreamReader sr)
        {
            SkipWs(sr);
            int q = sr.Read();
            if (q != '"') throw new InvalidDataException("Expected string quote, got '" + (char)q + "'");
            var sb = new StringBuilder();
            int c;
            while ((c = sr.Read()) != -1)
            {
                if (c == '"') return sb.ToString();
                if (c == '\\')
                {
                    int e = sr.Read();
                    if (e == '"') sb.Append('"');
                    else if (e == '\\') sb.Append('\\');
                    else if (e == '/') sb.Append('/');
                    else if (e == 'b') sb.Append('\b');
                    else if (e == 'f') sb.Append('\f');
                    else if (e == 'n') sb.Append('\n');
                    else if (e == 'r') sb.Append('\r');
                    else if (e == 't') sb.Append('\t');
                    else if (e == 'u')
                    {
                        var hex = new char[4];
                        sr.Read(hex, 0, 4);
                        sb.Append((char)int.Parse(new string(hex), NumberStyles.HexNumber));
                    }
                }
                else sb.Append((char)c);
            }
            throw new EndOfStreamException("Unterminated JSON string");
        }

        static void SkipJsonString(StreamReader sr)
        {
            sr.Read(); // opening "
            int c;
            while ((c = sr.Read()) != -1)
            {
                if (c == '"') return;
                if (c == '\\') sr.Read();
            }
        }

        static void SkipJsonValue(StreamReader sr)
        {
            SkipWs(sr);
            int c = sr.Peek();
            if (c == '"') { SkipJsonString(sr); return; }
            if (c == '{' || c == '[')
            {
                char open = (char)sr.Read();
                char close = open == '{' ? '}' : ']';
                int depth = 1;
                while ((c = sr.Read()) != -1)
                {
                    if (c == '"')
                    {
                        while ((c = sr.Read()) != -1)
                        {
                            if (c == '"') break;
                            if (c == '\\') sr.Read();
                        }
                    }
                    else if (c == open) depth++;
                    else if (c == close) { depth--; if (depth == 0) return; }
                }
                return;
            }
            // number, true, false, null
            while ((c = sr.Peek()) != -1)
            {
                if (c == ',' || c == '}' || c == ']' || c == ' ' || c == '\t' || c == '\r' || c == '\n') return;
                sr.Read();
            }
        }

        static string ReadRawJsonValue(StreamReader sr)
        {
            SkipWs(sr);
            var sb = new StringBuilder();
            int c = sr.Peek();
            if (c == '"')
            {
                sb.Append((char)sr.Read());
                while ((c = sr.Read()) != -1)
                {
                    sb.Append((char)c);
                    if (c == '"') break;
                    if (c == '\\') sb.Append((char)sr.Read());
                }
                return sb.ToString();
            }
            if (c == '{' || c == '[')
            {
                char open = (char)sr.Read();
                char close = open == '{' ? '}' : ']';
                sb.Append(open);
                int depth = 1;
                while ((c = sr.Read()) != -1)
                {
                    sb.Append((char)c);
                    if (c == '"')
                    {
                        while ((c = sr.Read()) != -1)
                        {
                            sb.Append((char)c);
                            if (c == '"') break;
                            if (c == '\\') sb.Append((char)sr.Read());
                        }
                    }
                    else if (c == open) depth++;
                    else if (c == close) { depth--; if (depth == 0) break; }
                }
                return sb.ToString();
            }
            while ((c = sr.Peek()) != -1)
            {
                if (c == ',' || c == '}' || c == ']' || c == ' ' || c == '\t' || c == '\r' || c == '\n') break;
                sb.Append((char)sr.Read());
            }
            return sb.ToString();
        }
    }
}
