using System;
using System.Collections.Generic;
using System.IO;

namespace DesiaHoi4Gen
{
    class ProvinceInfo
    {
        public int Id;
        public byte R, G, B;
        public bool IsSea;
        public bool IsLake;
        public bool IsCoastal;
        public string Terrain = "plains";
        public string Continent = "europe";
        public int CountryIdx; // 1..N (0 for sea)
        public int SubIdx;     // 1..M (0 for none/sea)
        public int PixelCount;
        public int SampleX, SampleY; // guaranteed pixel inside this province (even if concave!)
        public double SumX, SumY;
        public double SumElev;
        public double SumFert;
        public double DensitySum; // exact sum of GIS population density (inhabitants/km^2) across province pixels
        public int[] BioCounts = new int[16];
        public int[] TerrCounts = new int[10]; // 0=plains,1=forest,2=hills,3=mountain,4=desert,5=jungle,6=marsh,7=urban,8=ocean,9=lakes
        public HashSet<int> Neighbors = new HashSet<int>();
        public Dictionary<int, int> BorderLen = new Dictionary<int, int>();
        public Dictionary<int, int> RiverBorderLen = new Dictionary<int, int>();
        public List<CityRecord> Cities = new List<CityRecord>();
        public int CapitalScore;
        public int Steel, Oil, Rubber, Tungsten, Aluminium, Chromium;
        public bool IsCityUrban;
        public double CenterX { get { return PixelCount > 0 ? SumX / PixelCount : 0; } }
        public double CenterY { get { return PixelCount > 0 ? SumY / PixelCount : 0; } }
        public double AvgElev { get { return PixelCount > 0 ? SumElev / PixelCount : 0; } }
    }

    class BuiltMap
    {
        public const int W = 5632;
        public const int H = 2048;
        public const int PadX = 768; // 768 + 4096 + 768 = 5632: exact 2:1 Desia aspect ratio centered inside vanilla 5632x2048!
        public const int WorldPixW = 4096;
        public const double WorldW = 2048.0;
        public const double WorldH = 1024.0;
        public static int WxToPx(double wx) { return PadX + (int)Math.Floor(wx / WorldW * WorldPixW); }
        public static int WyToPy(double wy) { return (int)Math.Floor(wy / WorldH * H); }

        public byte[] Land;      // 1 = land, 0 = ocean
        public byte[] Height;    // 0..255 heightmap
        public byte[] Terrain;   // terrain.bmp index
        public byte[] Rivers;    // rivers.bmp index
        public short[] CountryMap; // 0 = ocean/unclaimed, 1..N = country index
        public short[] SubMap;     // 0 = none, 1..M = Patria subdivision index
        public int[] ProvMap;      // 0 = invalid, 1..P = province id
        public List<ProvinceInfo> Provinces = new List<ProvinceInfo>(); // index = id - 1
        public Dictionary<string, int> SubIdToStateId = new Dictionary<string, int>();
        public int MaxLandProvId;
    }

    static class MapBuilder
    {
        static readonly string[] TerrNames = { "plains", "forest", "hills", "mountain", "desert", "jungle", "marsh", "urban", "ocean", "lakes" };

        public static BuiltMap Build(DesiaData data, string modDir, string hoi4Dir, string previewDir)
        {
            var map = new BuiltMap();
            int n = BuiltMap.W * BuiltMap.H;
            map.Land = new byte[n];
            map.Height = new byte[n];
            map.Terrain = new byte[n];
            map.Rivers = new byte[n];
            map.CountryMap = new short[n];
            map.SubMap = new short[n];
            map.ProvMap = new int[n];

            var elevGrid = new short[n];
            var bioGrid = new byte[n];
            var kgGrid = new byte[n];
            var soilGrid = new byte[n];
            var fertGrid = new byte[n];
            var canopyGrid = new byte[n];

            Console.WriteLine("Compositing 4 regions onto {0}x{1} master grids ...", BuiltMap.W, BuiltMap.H);
            // Composite regions (non-protected first, patria last so patria dominates overlap)
            var ordered = new List<WorldRegion>(data.Regions);
            ordered.Sort((a, b) => a.Id == "patria" ? 1 : (b.Id == "patria" ? -1 : string.CompareOrdinal(a.Id, b.Id)));
            foreach (var reg in ordered)
            {
                if (reg.Land == null || reg.Bounds == null || reg.Bounds.Length < 4) continue;
                double bx = reg.Bounds[0], by = reg.Bounds[1], bw = reg.Bounds[2], bh = reg.Bounds[3];
                int x0 = Math.Max(0, BuiltMap.PadX + (int)Math.Floor(bx / BuiltMap.WorldW * BuiltMap.WorldPixW));
                int x1 = Math.Min(BuiltMap.W - 1, BuiltMap.PadX + (int)Math.Ceiling((bx + bw) / BuiltMap.WorldW * BuiltMap.WorldPixW));
                int y0 = Math.Max(0, (int)Math.Floor(by / BuiltMap.WorldH * BuiltMap.H));
                int y1 = Math.Min(BuiltMap.H - 1, (int)Math.Ceiling((by + bh) / BuiltMap.WorldH * BuiltMap.H));
                for (int y = y0; y <= y1; y++)
                {
                    double wy = (y + 0.5) * BuiltMap.WorldH / BuiltMap.H;
                    int ry = (int)((wy - by) / bh * reg.H);
                    if (ry < 0 || ry >= reg.H) continue;
                    int rowDst = y * BuiltMap.W;
                    int rowSrc = ry * reg.W;
                    for (int x = x0; x <= x1; x++)
                    {
                        double wx = (x - BuiltMap.PadX + 0.5) * BuiltMap.WorldW / BuiltMap.WorldPixW;
                        int rx = (int)((wx - bx) / bw * reg.W);
                        if (rx < 0 || rx >= reg.W) continue;
                        int si = rowSrc + rx;
                        if (reg.Land[si] == 0) continue;
                        int di = rowDst + x;
                        map.Land[di] = 1;
                        if (reg.Elev != null) elevGrid[di] = reg.Elev[si];
                        if (reg.Bio != null) bioGrid[di] = reg.Bio[si];
                        if (reg.Kg != null) kgGrid[di] = reg.Kg[si];
                        if (reg.Soil != null) soilGrid[di] = reg.Soil[si];
                        if (reg.Fert != null) fertGrid[di] = reg.Fert[si];
                        if (reg.Canopy != null) canopyGrid[di] = reg.Canopy[si];
                    }
                }
            }

            // Rasterize country & Patria subdivision polygons
            Console.WriteLine("Rasterizing {0} countries and {1} subdivisions ...", data.Countries.Count, data.Subdivisions.Count);
            int svwColorIdx = 0;
            foreach (var c in data.Countries)
            {
                if (c.Tag == "SVW") svwColorIdx = c.ColorIndex;
            }
            foreach (var c in data.Countries)
            {
                if (c.Tag == "WUK" && data.UsePatria1916 && svwColorIdx > 0)
                {
                    var tmpWuk = new short[n];
                    RasterizeMultiPolygon(c.Polygons, tmpWuk, 1);
                    for (int i = 0; i < n; i++)
                        if (tmpWuk[i] == 1 && map.CountryMap[i] == svwColorIdx) map.CountryMap[i] = (short)c.ColorIndex;
                }
                else
                {
                    RasterizeMultiPolygon(c.Polygons, map.CountryMap, (short)c.ColorIndex);
                }
            }
            // Ensure subdivisions override their parent area accurately
            foreach (var s in data.Subdivisions)
            {
                RasterizeMultiPolygon(s.Polygons, map.SubMap, (short)s.SubIndex);
            }

            // Snap land pixels cleanly:
            // Any land pixel with country == 0 gets assigned to nearest country within 28px BFS (hugs real coastlines cleanly).
            // Any country pixel that isn't covered by dw-world-data landmask stays ocean unless it's a tiny missing island (keep dw-world-data landmask authoritative for crisp coasts!).
            int rawLand = 0, rawClaimed = 0;
            for (int i = 0; i < n; i++)
            {
                if (map.Land[i] != 0)
                {
                    rawLand++;
                    if (map.CountryMap[i] != 0) rawClaimed++;
                }
                else
                {
                    // Clear stray polygon overhang over open water so coastlines match heightmap/rivers!
                    map.CountryMap[i] = 0;
                    map.SubMap[i] = 0;
                }
            }
            Console.WriteLine("  Land pixels={0:N0}, directly inside country polygons={1:N0}", rawLand, rawClaimed);
            FillUnclaimedLand(map.Land, map.CountryMap, 48);
            // Also fill tiny coastal sub-pixels in Patria inside Patria nations
            FillUnclaimedSubdivisions(map, data);
            // Second safety pass: any remaining tiny remote land without a country gets assigned to nearest country worldwide
            FillUnclaimedLand(map.Land, map.CountryMap, 256);
            // Remove any stray land pixels still unclaimed (tiny polar rock far from all countries)
            int stillUnclaimed = 0;
            for (int i = 0; i < n; i++)
            {
                if (map.Land[i] != 0 && map.CountryMap[i] == 0) { map.Land[i] = 0; stillUnclaimed++; }
            }
            if (stillUnclaimed > 0) Console.WriteLine("  Removed {0} unclaimed remote land pixels", stillUnclaimed);

            // Compute heightmap (HOI4 sea=89, shallow coast=91..94, dry land=96..235)
            Console.WriteLine("Generating heightmap, normal map, terrain, trees, rivers, colormaps ...");
            ComputeHeightmap(map.Land, elevGrid, map.Height);

            // Defer writing heightmap/normal until after province islet cleanup (so seaAbove95 == 0!)
            string mapDir = Path.Combine(modDir, "map");

            // Defer writing heightmap/terrain/rivers until after province & puddle cleanup so all BMPs match final landmask!
            int terrPalCount;
            byte[] terrPal = BmpDdsTga.ReadBmpPalette(Path.Combine(hoi4Dir, "map", "terrain.bmp"), out terrPalCount);
            ComputeTerrain(map.Land, elevGrid, bioGrid, kgGrid, canopyGrid, map.Terrain);

            // Write trees.bmp (1200x600, vanilla palette, indices 3, 4, 7, 10)
            int treePalCount;
            byte[] treePal = BmpDdsTga.ReadBmpPalette(Path.Combine(hoi4Dir, "map", "trees.bmp"), out treePalCount);
            WriteTrees(Path.Combine(mapDir, "trees.bmp"), map.Land, bioGrid, canopyGrid, elevGrid, treePal, treePalCount);

            // Compute rivers.bmp (vanilla palette: 255 land, 254 ocean, 0 source, 1 confluence, 3..9 width)
            int rivPalCount;
            byte[] rivPal = BmpDdsTga.ReadBmpPalette(Path.Combine(hoi4Dir, "map", "rivers.bmp"), out rivPalCount);
            ComputeRivers(map, data);

            // Write cities.bmp (4096x2048, vanilla palette, index 15 = western city cluster)
            int cityPalCount;
            byte[] cityPal = BmpDdsTga.ReadBmpPalette(Path.Combine(hoi4Dir, "map", "cities.bmp"), out cityPalCount);
            WriteCitiesBmp(Path.Combine(mapDir, "cities.bmp"), map, data, cityPal, cityPalCount);

            // Write map/terrain/colormap_rgb_cityemissivemask_a.dds & colormap_water_0.dds (2048x1024 32bpp BGRA)
            WriteColormaps(Path.Combine(mapDir, "terrain"), map, elevGrid, bioGrid, data);

            // Build provinces (land strictly inside country & Patria subdivision borders, plus ocean sea zones!)
            Console.WriteLine("Generating contiguous land & sea provinces ...");
            GenerateProvinces(map, data);

            // Clean up any 4-way X-intersections (Clausewitz requirement)
            int xFixed = FixXIntersections(map);
            Console.WriteLine("  Fixed {0} 4-way X-intersections", xFixed);

            // Assign unique RGB colors & gather full province stats
            AssignColorsAndStats(map, data, elevGrid, bioGrid, fertGrid, soilGrid);

            // Write provinces.bmp & definition.csv & adjacencies.csv
            Console.WriteLine("Writing provinces.bmp ({0} provinces total: {1} land, {2} sea) ...",
                map.Provinces.Count, map.MaxLandProvId, map.Provinces.Count - map.MaxLandProvId);
            WriteProvincesBmpAndDefs(mapDir, map);

            // Ensure heightmap strictly matches final provinces.bmp land/sea mask (0 seaAbove95, 0 landBelow95!)
            for (int i = 0; i < n; i++)
            {
                if (map.Land[i] == 0) { if (map.Height[i] > 94) map.Height[i] = 89; }
                else { if (map.Height[i] < 96) map.Height[i] = 96; }
            }
            // Carve smooth gentle river valleys into heightmap.bmp so 3D terrain never pokes through Clausewitz river ribbons!
            {
                var hBuf = new byte[n];
                for (int rPass = 0; rPass < 8; rPass++)
                {
                    Array.Copy(map.Height, hBuf, n);
                    for (int y = 1; y < BuiltMap.H - 1; y++)
                    {
                        int row = y * BuiltMap.W;
                        for (int x = 1; x < BuiltMap.W - 1; x++)
                        {
                            int i = row + x;
                            if (map.Land[i] == 0 || map.Rivers[i] >= 254) continue;
                            int sum = hBuf[i], cnt = 1;
                            int minH = hBuf[i];
                            int[] nbs = { i - 1, i + 1, i - BuiltMap.W, i + BuiltMap.W };
                            foreach (int nb in nbs)
                            {
                                if (map.Rivers[nb] < 254) { sum += hBuf[nb]; cnt++; if (hBuf[nb] < minH) minH = hBuf[nb]; }
                            }
                            int smoothed = (sum / cnt + minH) / 2;
                            if (smoothed < 96) smoothed = 96;
                            if (smoothed < hBuf[i]) map.Height[i] = (byte)smoothed;
                        }
                    }
                }
                // Slightly depress immediate 1px riverbanks so the terrain normal catches a crisp natural valley
                Array.Copy(map.Height, hBuf, n);
                for (int y = 1; y < BuiltMap.H - 1; y++)
                {
                    int row = y * BuiltMap.W;
                    for (int x = 1; x < BuiltMap.W - 1; x++)
                    {
                        int i = row + x;
                        if (map.Land[i] == 0 || map.Rivers[i] < 254) continue;
                        int rMin = 999;
                        int[] nbs = { i - 1, i + 1, i - BuiltMap.W, i + BuiltMap.W };
                        foreach (int nb in nbs)
                            if (map.Rivers[nb] < 254 && hBuf[nb] < rMin) rMin = hBuf[nb];
                        if (rMin < 999 && hBuf[i] > rMin + 4)
                        {
                            int nv = Math.Max(96, (int)Math.Round(hBuf[i] * 0.65 + rMin * 0.35));
                            map.Height[i] = (byte)nv;
                        }
                    }
                }
            }
            BmpDdsTga.WriteBmp8(Path.Combine(mapDir, "heightmap.bmp"), BuiltMap.W, BuiltMap.H, map.Height, BmpDdsTga.GrayscalePalette(), 256, 0);
            BmpDdsTga.WriteBmp8(Path.Combine(mapDir, "terrain.bmp"), BuiltMap.W, BuiltMap.H, map.Terrain, terrPal, terrPalCount);
            BmpDdsTga.WriteBmp8(Path.Combine(mapDir, "rivers.bmp"), BuiltMap.W, BuiltMap.H, map.Rivers, rivPal, rivPalCount, 0);
            WriteWorldNormal(Path.Combine(mapDir, "world_normal.bmp"), map.Height);

            // Write visual preview PNGs so we can inspect right away!
            if (!string.IsNullOrEmpty(previewDir))
            {
                Console.WriteLine("Rendering visual preview PNGs to " + previewDir + " ...");
                WritePreviews(previewDir, map, data, elevGrid, bioGrid);
            }

            return map;
        }

        static void RasterizeMultiPolygon(List<List<PolyRing>> polys, short[] target, short value)
        {
            if (polys == null || polys.Count == 0) return;
            foreach (var poly in polys)
            {
                if (poly.Count == 0) continue;
                // Bounding box in map pixels
                double minY = 1e9, maxY = -1e9;
                foreach (var ring in poly)
                {
                    for (int i = 0; i < ring.Y.Length; i++)
                    {
                        if (ring.Y[i] < minY) minY = ring.Y[i];
                        if (ring.Y[i] > maxY) maxY = ring.Y[i];
                    }
                }
                int y0 = Math.Max(0, (int)Math.Floor(minY / BuiltMap.WorldH * BuiltMap.H));
                int y1 = Math.Min(BuiltMap.H - 1, (int)Math.Ceiling(maxY / BuiltMap.WorldH * BuiltMap.H));
                var xs = new List<double>(64);

                for (int y = y0; y <= y1; y++)
                {
                    double wy = (y + 0.5) * BuiltMap.WorldH / BuiltMap.H;
                    xs.Clear();
                    foreach (var ring in poly)
                    {
                        int m = ring.X.Length;
                        for (int i = 0, j = m - 1; i < m; j = i++)
                        {
                            double yi = ring.Y[i], yj = ring.Y[j];
                            if ((yi <= wy && yj > wy) || (yj <= wy && yi > wy))
                            {
                                double x = ring.X[i] + (wy - yi) / (yj - yi) * (ring.X[j] - ring.X[i]);
                                xs.Add(x);
                            }
                        }
                    }
                    if (xs.Count < 2) continue;
                    xs.Sort();
                    int row = y * BuiltMap.W;
                    for (int k = 0; k + 1 < xs.Count; k += 2)
                    {
                        int px0 = Math.Max(0, BuiltMap.PadX + (int)Math.Ceiling(xs[k] / BuiltMap.WorldW * BuiltMap.WorldPixW - 0.5));
                        int px1 = Math.Min(BuiltMap.W - 1, BuiltMap.PadX + (int)Math.Floor(xs[k + 1] / BuiltMap.WorldW * BuiltMap.WorldPixW - 0.5));
                        for (int x = px0; x <= px1; x++)
                        {
                            target[row + x] = value;
                        }
                    }
                }
            }
        }

        static void FillUnclaimedLand(byte[] land, short[] countryMap, int maxDist)
        {
            int w = BuiltMap.W, h = BuiltMap.H, n = w * h;
            var dist = new short[n];
            var q = new Queue<int>(1 << 18);
            for (int i = 0; i < n; i++)
            {
                if (countryMap[i] != 0)
                {
                    dist[i] = 1;
                    // Only seed boundary pixels adjacent to unclaimed land
                    int x = i % w, y = i / w;
                    if ((x > 0 && land[i - 1] != 0 && countryMap[i - 1] == 0) ||
                        (x < w - 1 && land[i + 1] != 0 && countryMap[i + 1] == 0) ||
                        (y > 0 && land[i - w] != 0 && countryMap[i - w] == 0) ||
                        (y < h - 1 && land[i + w] != 0 && countryMap[i + w] == 0))
                    {
                        q.Enqueue(i);
                    }
                }
            }
            while (q.Count > 0)
            {
                int i = q.Dequeue();
                short d = dist[i];
                if (d > maxDist) continue;
                short c = countryMap[i];
                int x = i % w, y = i / w;
                if (x > 0) { int ni = i - 1; if (land[ni] != 0 && countryMap[ni] == 0) { countryMap[ni] = c; dist[ni] = (short)(d + 1); q.Enqueue(ni); } }
                if (x < w - 1) { int ni = i + 1; if (land[ni] != 0 && countryMap[ni] == 0) { countryMap[ni] = c; dist[ni] = (short)(d + 1); q.Enqueue(ni); } }
                if (y > 0) { int ni = i - w; if (land[ni] != 0 && countryMap[ni] == 0) { countryMap[ni] = c; dist[ni] = (short)(d + 1); q.Enqueue(ni); } }
                if (y < h - 1) { int ni = i + w; if (land[ni] != 0 && countryMap[ni] == 0) { countryMap[ni] = c; dist[ni] = (short)(d + 1); q.Enqueue(ni); } }
            }
        }

        static void FillUnclaimedSubdivisions(BuiltMap map, DesiaData data)
        {
            // Keep subMap strictly consistent with parent country
            var subParentIdx = new int[data.Subdivisions.Count + 1];
            var countryByName = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var patriaCountries = new HashSet<int>();
            foreach (var c in data.Countries)
            {
                countryByName[c.Name] = c.ColorIndex;
                if (c.IsPatria1936) patriaCountries.Add(c.ColorIndex);
            }
            foreach (var s in data.Subdivisions)
            {
                int pIdx;
                if (countryByName.TryGetValue(s.ParentCountry, out pIdx))
                {
                    subParentIdx[s.SubIndex] = pIdx;
                    patriaCountries.Add(pIdx);
                }
            }
            int w = BuiltMap.W, h = BuiltMap.H, n = w * h;
            int wukIdx = 0, svwIdx = 0;
            foreach (var c in data.Countries)
            {
                if (c.Tag == "WUK") wukIdx = c.ColorIndex;
                if (c.Tag == "SVW") svwIdx = c.ColorIndex;
            }
            for (int i = 0; i < n; i++)
            {
                short sv = map.SubMap[i];
                if (sv > 0)
                {
                    int expected = subParentIdx[sv];
                    if (expected > 0 && map.CountryMap[i] != expected)
                    {
                        bool wukMatchesSvw = wukIdx > 0 && svwIdx > 0 && map.CountryMap[i] == wukIdx && expected == svwIdx;
                        if (!wukMatchesSvw)
                        {
                            if (patriaCountries.Contains(map.CountryMap[i]))
                                map.SubMap[i] = 0; // avoid leaking across patria nation borders
                            else if (map.Land[i] != 0)
                                map.CountryMap[i] = (short)expected;
                        }
                    }
                }
            }
            // BFS fill coastal fringe inside patria countries
            var q = new Queue<int>(1 << 16);
            for (int i = 0; i < n; i++)
            {
                if (map.SubMap[i] > 0)
                {
                    int x = i % w, y = i / w;
                    int c = map.CountryMap[i];
                    if ((x > 0 && map.CountryMap[i - 1] == c && map.SubMap[i - 1] == 0) ||
                        (x < w - 1 && map.CountryMap[i + 1] == c && map.SubMap[i + 1] == 0) ||
                        (y > 0 && map.CountryMap[i - w] == c && map.SubMap[i - w] == 0) ||
                        (y < h - 1 && map.CountryMap[i + w] == c && map.SubMap[i + w] == 0))
                        q.Enqueue(i);
                }
            }
            while (q.Count > 0)
            {
                int i = q.Dequeue();
                short sv = map.SubMap[i];
                int c = map.CountryMap[i];
                int x = i % w, y = i / w;
                if (x > 0) { int ni = i - 1; if (map.CountryMap[ni] == c && map.SubMap[ni] == 0) { map.SubMap[ni] = sv; q.Enqueue(ni); } }
                if (x < w - 1) { int ni = i + 1; if (map.CountryMap[ni] == c && map.SubMap[ni] == 0) { map.SubMap[ni] = sv; q.Enqueue(ni); } }
                if (y > 0) { int ni = i - w; if (map.CountryMap[ni] == c && map.SubMap[ni] == 0) { map.SubMap[ni] = sv; q.Enqueue(ni); } }
                if (y < h - 1) { int ni = i + w; if (map.CountryMap[ni] == c && map.SubMap[ni] == 0) { map.SubMap[ni] = sv; q.Enqueue(ni); } }
            }
        }

        static void ComputeHeightmap(byte[] land, short[] elev, byte[] height)
        {
            int w = BuiltMap.W, h = BuiltMap.H, n = w * h;
            for (int i = 0; i < n; i++)
            {
                if (land[i] == 0)
                {
                    height[i] = 89; // exact HOI4 ocean height
                }
                else
                {
                    double e = Math.Max(0, (int)elev[i]);
                    // Smooth nonlinear curve so lowlands have subtle relief and mountains rise cleanly to ~230
                    double t = Math.Pow(Math.Min(1.0, e / 6800.0), 0.68);
                    int v = 97 + (int)Math.Round(t * 136.0);
                    if (v < 96) v = 96;
                    if (v > 235) v = 235;
                    height[i] = (byte)v;
                }
            }
            // Gentle 1px coastal shelf drop (94) on sea directly touching land for smooth shorelines
            for (int y = 1; y < h - 1; y++)
            {
                int row = y * w;
                for (int x = 1; x < w - 1; x++)
                {
                    int i = row + x;
                    if (land[i] == 0 && (land[i - 1] != 0 || land[i + 1] != 0 || land[i - w] != 0 || land[i + w] != 0))
                        height[i] = 94;
                }
            }
        }

        static void WriteWorldNormal(string path, byte[] height)
        {
            int nw = BuiltMap.W / 2, nh = BuiltMap.H / 2;
            var rgb = new byte[nw * nh * 3];
            for (int y = 0; y < nh; y++)
            {
                int sy = y * 2;
                int sy0 = Math.Max(0, sy - 1), sy1 = Math.Min(BuiltMap.H - 1, sy + 1);
                for (int x = 0; x < nw; x++)
                {
                    int sx = x * 2;
                    int sx0 = (sx - 1 + BuiltMap.W) % BuiltMap.W;
                    int sx1 = (sx + 1) % BuiltMap.W;
                    float dx = (height[sy * BuiltMap.W + sx1] - height[sy * BuiltMap.W + sx0]) * 0.14f;
                    float dy = (height[sy1 * BuiltMap.W + sx] - height[sy0 * BuiltMap.W + sx]) * 0.14f;
                    float nx = -dx, ny = -dy, nz = 1.0f;
                    float len = (float)Math.Sqrt(nx * nx + ny * ny + nz * nz);
                    nx /= len; ny /= len; nz /= len;
                    int di = (y * nw + x) * 3;
                    rgb[di + 0] = (byte)Math.Max(0, Math.Min(255, (int)Math.Round(nx * 127.5f + 127.5f)));
                    rgb[di + 1] = (byte)Math.Max(0, Math.Min(255, (int)Math.Round(ny * 127.5f + 127.5f)));
                    rgb[di + 2] = (byte)Math.Max(0, Math.Min(255, (int)Math.Round(nz * 127.5f + 127.5f)));
                }
            }
            BmpDdsTga.WriteBmp24(path, nw, nh, rgb);
        }

        static void ComputeTerrain(byte[] land, short[] elev, byte[] bio, byte[] kg, byte[] canopy, byte[] terr)
        {
            // Uses exact vanilla HOI4 terrain.bmp palette indices measured from v1.20.2.1:
            // 0=plains, 1=forest(temp), 2=hills, 3=desert, 4=forest(boreal), 7=sand desert,
            // 8=arid mountain, 9=marsh, 11=alpine mountain, 15=ocean, 16=snow/ice, 17=highland hills, 20=mountain, 22=jungle
            int n = BuiltMap.W * BuiltMap.H;
            for (int i = 0; i < n; i++)
            {
                if (land[i] == 0) { terr[i] = 15; continue; }
                int e = elev[i];
                int b = bio[i];
                int can = canopy[i];
                if (b == 13 || e >= 3400) terr[i] = 16; // permanent ice / high snow peak
                else if (e >= 1750) terr[i] = (b == 3 || b == 4) ? (byte)8 : (byte)11; // mountain
                else if (e >= 1050) terr[i] = (b == 14 || b == 10) ? (byte)20 : (byte)2; // mountain/hills
                else if (e >= 600) terr[i] = 17; // hills
                else if (b == 0 || b == 1) terr[i] = 22; // jungle
                else if (b == 3) terr[i] = 7; // hot desert
                else if (b == 4) terr[i] = 3; // cold desert
                else if (b == 10 || b == 11) terr[i] = 4; // boreal forest / tundra
                else if (b == 7 || b == 8 || b == 9 || can >= 45) terr[i] = 1; // forest
                else if (b == 12) terr[i] = 9; // tundra / marsh
                else terr[i] = 0; // plains
            }
        }

        static void WriteTrees(string path, byte[] land, byte[] bio, byte[] canopy, short[] elev, byte[] pal, int palCount)
        {
            int tw = 1650, th = 600; // exact vanilla trees.bmp dimensions!
            var pix = new byte[tw * th];
            for (int y = 0; y < th; y++)
            {
                int sy = Math.Min(BuiltMap.H - 1, (int)((y + 0.5) * BuiltMap.H / th));
                for (int x = 0; x < tw; x++)
                {
                    int sx = Math.Min(BuiltMap.W - 1, (int)((x + 0.5) * BuiltMap.W / tw));
                    int si = sy * BuiltMap.W + sx;
                    if (land[si] == 0) { pix[y * tw + x] = 0; continue; }
                    int can = canopy[si];
                    int b = bio[si];
                    int e = elev[si];
                    if (e >= 2400 || can < 20 || b == 3 || b == 4 || b == 13) { pix[y * tw + x] = 0; continue; }
                    // Default.map tree = { 3 4 7 10 }
                    if (b == 0 || b == 1) pix[y * tw + x] = 10; // jungle
                    else if (b == 10 || b == 11) pix[y * tw + x] = 4; // pine/boreal
                    else if (can >= 55) pix[y * tw + x] = 3; // dense forest
                    else pix[y * tw + x] = 7; // sparse woodland
                }
            }
            BmpDdsTga.WriteBmp8(path, tw, th, pix, pal, palCount);
        }

        static void ComputeRivers(BuiltMap map, DesiaData data)
        {
            int w = BuiltMap.W, h = BuiltMap.H, n = w * h;
            for (int i = 0; i < n; i++) map.Rivers[i] = map.Land[i] == 0 ? (byte)254 : (byte)255;

            // Process EACH continent separately with its own budget so Patria's huge area numbers never starve NW/SW/SC!
            var byRegion = new Dictionary<string, List<RiverReach>>(StringComparer.OrdinalIgnoreCase);
            foreach (var r in data.Regions)
            {
                if (r.Rivers == null || r.Rivers.Count == 0) continue;
                byRegion[r.Id] = new List<RiverReach>(r.Rivers);
            }
            byRegion["patria"] = new List<RiverReach>(data.PatriaRivers);

            var budgets = new Dictionary<string, int[]>(StringComparer.OrdinalIgnoreCase)
            {
                // { maxMainstems, maxTributaries }
                { "patria",       new[] { 200, 400 } },
                { "northwest",    new[] { 80,  100 } },
                { "southwest",    new[] { 60,   80 } },
                { "southcentral", new[] { 100, 140 } }
            };

            int totalMain = 0, totalTrib = 0, totalSkip = 0;
            var chain = new List<int>(1024);
            var visited = new HashSet<int>();
            var rOrder = new[] { "patria", "northwest", "southwest", "southcentral" };

            foreach (string regId in rOrder)
            {
                List<RiverReach> reaches;
                if (!byRegion.TryGetValue(regId, out reaches)) continue;
                int maxM = budgets[regId][0], maxT = budgets[regId][1];
                int regM = 0, regT = 0;

                // Mainstems first, largest drainage area first
                reaches.Sort((a, b) =>
                {
                    if (a.IsTributary != b.IsTributary) return a.IsTributary ? 1 : -1;
                    return b.AreaKm2.CompareTo(a.AreaKm2);
                });

                var drawnReach = new bool[reaches.Count];
                int maxPasses = regId == "patria" ? 6 : 1;
                for (int pass = 0; pass < maxPasses; pass++)
                {
                    int addedThisPass = 0;
                    for (int ri = 0; ri < reaches.Count; ri++)
                    {
                        if (drawnReach[ri]) continue;
                        if (regM >= maxM && regT >= maxT) break;
                        var reach = reaches[ri];
                        if (reach.Points.Count < 6) { drawnReach[ri] = true; totalSkip++; continue; }

                        // Build strictly simple, 4-connected orthogonal pixel chain on land (no loops, no self-touching 2x2!)
                        chain.Clear();
                        visited.Clear();
                        int prevPx = -1, prevPy = -1;
                        bool hitSea = false;
                        for (int k = 0; k < reach.Points.Count; k++)
                        {
                            int tx = Clamp(BuiltMap.PadX + (int)Math.Round(reach.Points[k][0] / BuiltMap.WorldW * BuiltMap.WorldPixW), 0, w - 1);
                            int ty = Clamp((int)Math.Round(reach.Points[k][1] / BuiltMap.WorldH * h), 0, h - 1);
                            if (prevPx < 0)
                            {
                                if (map.Land[ty * w + tx] == 0) continue;
                                int idx = ty * w + tx;
                                chain.Add(idx); visited.Add(idx);
                                prevPx = tx; prevPy = ty;
                                continue;
                            }
                            int cx = prevPx, cy = prevPy;
                            while (cx != tx || cy != ty)
                            {
                                int dx = tx - cx, dy = ty - cy;
                                if (Math.Abs(dx) >= Math.Abs(dy)) cx += dx > 0 ? 1 : -1;
                                else cy += dy > 0 ? 1 : -1;
                                int ci = cy * w + cx;
                                if (map.Land[ci] == 0) { hitSea = true; break; }
                                if (visited.Add(ci)) chain.Add(ci);
                                else
                                {
                                    int pos = chain.IndexOf(ci);
                                    if (pos >= 0 && pos < chain.Count - 1)
                                    {
                                        for (int r = pos + 1; r < chain.Count; r++) visited.Remove(chain[r]);
                                        chain.RemoveRange(pos + 1, chain.Count - pos - 1);
                                    }
                                }
                            }
                            if (hitSea) break;
                            prevPx = tx; prevPy = ty;
                        }
                        if (chain.Count < 14) { drawnReach[ri] = true; totalSkip++; continue; }

                        // Simplify any self-adjacent U-turn inside chain (eliminates internal 2x2 corners without creating any gap!)
                        for (int i = 0; i < chain.Count - 2; i++)
                        {
                            int u = chain[i];
                            int ux = u % w, uy = u / w;
                            for (int j = chain.Count - 1; j >= i + 2; j--)
                            {
                                int v = chain[j];
                                int vx = v % w, vy = v / w;
                                if (Math.Abs(ux - vx) + Math.Abs(uy - vy) == 1)
                                {
                                    chain.RemoveRange(i + 1, j - i - 1);
                                    break;
                                }
                            }
                        }
                        if (chain.Count < 14) { drawnReach[ri] = true; totalSkip++; continue; }

                        // Ensure downstream order (higher -> lower) if not already hitting sea at tail
                        if (!hitSea && map.Height[chain[0]] < map.Height[chain[chain.Count - 1]] - 3)
                            chain.Reverse();

                        // Note: DesiaGIS tributary sequences often run [source -> confluence -> ocean], overlapping their parent
                        // mainstem downstream of the confluence! Only check overlap against the *undrawn upstream prefix*
                        // before the first pixel touching an existing river!
                        int joinIdx = -1;
                        for (int i = 0; i < chain.Count; i++)
                        {
                            if (map.Rivers[chain[i]] < 200 || TouchesRiver(map.Rivers, chain[i], w, h))
                            {
                                joinIdx = i;
                                break;
                            }
                        }
                        // If it starts on/beside a river (rare orientation flip), skip any already-drawn head pixels
                        if (joinIdx >= 0 && joinIdx < 12)
                        {
                            int sSkip = 0;
                            while (sSkip < chain.Count - 12 && (map.Rivers[chain[sSkip]] < 200 || TouchesRiver(map.Rivers, chain[sSkip], w, h) || TouchesSea(map.Rivers, chain[sSkip], w, h)))
                                sSkip++;
                            if (chain.Count - sSkip >= 14)
                            {
                                chain.RemoveRange(0, sSkip);
                                joinIdx = -1;
                                for (int i = 0; i < chain.Count; i++)
                                    if (map.Rivers[chain[i]] < 200 || TouchesRiver(map.Rivers, chain[i], w, h)) { joinIdx = i; break; }
                            }
                        }
                        if (joinIdx >= 0 && joinIdx < 12) { drawnReach[ri] = true; continue; }

                        bool isTrib = joinIdx >= 12;
                        int drawEnd = isTrib ? (map.Rivers[chain[joinIdx]] < 200 ? joinIdx : joinIdx + 1) : chain.Count;
                        // STRICT HYDROLOGY: never draw disconnected inland-only rivers that don't reach sea or a drawn mainstem!
                        if (!isTrib && !hitSea) continue;
                        if (!isTrib && regM >= maxM) continue;
                        if (isTrib && regT >= maxT) continue;

                        int startIdx = 0;
                        while (startIdx < drawEnd - 12 && (TouchesSea(map.Rivers, chain[startIdx], w, h) || TouchesRiver(map.Rivers, chain[startIdx], w, h)))
                            startIdx++;
                        if (drawEnd - startIdx < 12) continue;

                        // Build final pixel chain (if blocked by 2x2/source near confluence, route perpendicularly with mini-BFS!)
                        var finalChain = new List<int>();
                        bool abort = false;
                        for (int i = startIdx; i < drawEnd; i++)
                        {
                            int u = chain[i];
                            if (map.Rivers[u] < 200) { isTrib = true; break; }
                            if (i == drawEnd - 1 && isTrib)
                            {
                                if (!Creates2x2(map.Rivers, u, w, h) && !TouchesSource(map.Rivers, u, w, h))
                                    finalChain.Add(u);
                                else
                                    abort = true;
                                break;
                            }
                            if (Creates2x2(map.Rivers, u, w, h))
                            {
                                if (finalChain.Count >= 12 && TouchesRiver(map.Rivers, u, w, h) && !TouchesSource(map.Rivers, u, w, h))
                                {
                                    isTrib = true;
                                    break;
                                }
                                // Back up slightly and try clean orthogonal BFS connector to nearby river
                                isTrib = true;
                                abort = true;
                                break;
                            }
                            finalChain.Add(u);
                        }
                        if (abort && isTrib && finalChain.Count >= 10)
                        {
                            // Back off up to 4 pixels from the jammed corner, then BFS up to 12px to a valid non-2x2 confluence!
                            int backLimit = Math.Min(4, finalChain.Count - 8);
                            bool repaired = false;
                            for (int back = 0; back <= backLimit && !repaired; back++)
                            {
                                int take = finalChain.Count - back;
                                if (take < 8) break;
                                var blocked = new HashSet<int>();
                                for (int bi = 0; bi < take; bi++) blocked.Add(finalChain[bi]);
                                int tip = finalChain[take - 1];
                                var bPrev = new Dictionary<int, int>();
                                var bDist = new Dictionary<int, int>();
                                var bq = new Queue<int>();
                                bPrev[tip] = -1; bDist[tip] = 0; bq.Enqueue(tip);
                                int found = -1;
                                while (bq.Count > 0 && found < 0)
                                {
                                    int cur = bq.Dequeue(); int d = bDist[cur];
                                    if (d >= 12) continue;
                                    int cx = cur % w, cy = cur / w;
                                    int[] cnbs = { cx > 0 ? cur - 1 : -1, cx + 1 < w ? cur + 1 : -1, cy > 0 ? cur - w : -1, cy + 1 < h ? cur + w : -1 };
                                    foreach (int nb in cnbs)
                                    {
                                        if (nb < 0 || bPrev.ContainsKey(nb)) continue;
                                        if (map.Rivers[nb] < 200 && map.Rivers[nb] != 0 && !blocked.Contains(nb))
                                        {
                                            if (!Creates2x2(map.Rivers, cur, w, h) && !TouchesSource(map.Rivers, cur, w, h) && cur != tip)
                                            { found = cur; break; }
                                        }
                                        if (map.Land[nb] != 0 && map.Rivers[nb] == 255 && !blocked.Contains(nb) && !Creates2x2(map.Rivers, nb, w, h))
                                        {
                                            bPrev[nb] = cur; bDist[nb] = d + 1; bq.Enqueue(nb);
                                        }
                                    }
                                }
                                if (found >= 0)
                                {
                                    var conn = new List<int>();
                                    for (int cur = found; cur != -1 && cur != tip; cur = bPrev[cur]) conn.Add(cur);
                                    conn.Reverse();
                                    finalChain.RemoveRange(take, finalChain.Count - take);
                                    finalChain.AddRange(conn);
                                    // Simplify any U-turn
                                    for (int ii = 0; ii < finalChain.Count - 2; ii++)
                                    {
                                        int ux = finalChain[ii] % w, uy = finalChain[ii] / w;
                                        for (int jj = finalChain.Count - 1; jj >= ii + 2; jj--)
                                            if (Math.Abs(ux - finalChain[jj] % w) + Math.Abs(uy - finalChain[jj] / w) == 1) { finalChain.RemoveRange(ii + 1, jj - ii - 1); break; }
                                    }
                                    if (finalChain.Count >= 12 && !TouchesRiver(map.Rivers, finalChain[0], w, h) && !TouchesSea(map.Rivers, finalChain[0], w, h))
                                    {
                                        int last = finalChain[finalChain.Count - 1];
                                        if (!Creates2x2(map.Rivers, last, w, h) && !TouchesSource(map.Rivers, last, w, h) && TouchesRiver(map.Rivers, last, w, h))
                                        { abort = false; repaired = true; }
                                    }
                                }
                            }
                        }
                        if (abort || finalChain.Count < 12) continue;
                        if (isTrib)
                        {
                            int last = finalChain[finalChain.Count - 1];
                            if (Creates2x2(map.Rivers, last, w, h) || TouchesSource(map.Rivers, last, w, h) || !TouchesRiver(map.Rivers, last, w, h)) continue;
                            if (TouchesRiver(map.Rivers, finalChain[0], w, h) || TouchesSea(map.Rivers, finalChain[0], w, h)) continue;
                        }
                        else if (!TouchesSea(map.Rivers, finalChain[finalChain.Count - 1], w, h)) continue;

                        // Final safety check: zero 2x2 overlap anywhere along finalChain
                        bool safe = true;
                        for (int i = 0; i < finalChain.Count; i++)
                            if (map.Rivers[finalChain[i]] < 200 || Creates2x2(map.Rivers, finalChain[i], w, h)) { safe = false; break; }
                        if (!safe) continue;

                        // Stamp unbroken river chain with vanilla-HOI4-visible widths (6/9/11 for major basins!) & exact 0/1 markers!
                        for (int i = 0; i < finalChain.Count; i++)
                        {
                            int u = finalChain[i];
                            double t = (double)i / Math.Max(1, finalChain.Count - 1);
                            byte widthIdx;
                            if (regId == "patria")
                            {
                                if (reach.AreaKm2 >= 900000) widthIdx = t < 0.15 ? (byte)6 : t < 0.45 ? (byte)9 : (byte)11;
                                else if (reach.AreaKm2 >= 300000) widthIdx = t < 0.2 ? (byte)4 : t < 0.5 ? (byte)6 : t < 0.8 ? (byte)9 : (byte)11;
                                else if (reach.AreaKm2 >= 100000) widthIdx = t < 0.25 ? (byte)3 : t < 0.6 ? (byte)4 : t < 0.85 ? (byte)6 : (byte)9;
                                else widthIdx = t < 0.4 ? (byte)3 : t < 0.75 ? (byte)4 : (byte)6;
                            }
                            else
                            {
                                if (reach.AreaKm2 >= 250000) widthIdx = t < 0.25 ? (byte)4 : t < 0.6 ? (byte)6 : (byte)9;
                                else widthIdx = t < 0.4 ? (byte)3 : (byte)4;
                            }
                            if (i == 0) map.Rivers[u] = 0;
                            else if (isTrib && i == finalChain.Count - 1) map.Rivers[u] = 1;
                            else map.Rivers[u] = widthIdx;
                        }
                        drawnReach[ri] = true;
                        addedThisPass++;
                        if (isTrib) { regT++; totalTrib++; } else { regM++; totalMain++; }
                    }
                    if (addedThisPass == 0) break;
                }
                Console.WriteLine("    [{0}] mainstems={1}, tributaries={2}", regId, regM, regT);
            }

            // Second pass: bridge any remaining major Patria river (>=40k km2) whose downstream tip stops within 24px
            // of an existing ocean-connected river or the ocean, running iteratively so secondary tributaries unlock too!
            if (byRegion.ContainsKey("patria"))
            {
                var pList = byRegion["patria"];
                int bridged = 0;
                for (int bPass = 0; bPass < 4; bPass++)
                {
                    int added = 0;
                    foreach (var reach in pList)
                    {
                        if (bridged >= 250 || reach.AreaKm2 < 40000 || reach.Points.Count < 10) continue;
                        chain.Clear(); visited.Clear();
                        int prevPx = -1, prevPy = -1; bool hitSea = false;
                        for (int k = 0; k < reach.Points.Count; k++)
                        {
                            int tx = Clamp(BuiltMap.PadX + (int)Math.Round(reach.Points[k][0] / BuiltMap.WorldW * BuiltMap.WorldPixW), 0, w - 1);
                            int ty = Clamp((int)Math.Round(reach.Points[k][1] / BuiltMap.WorldH * h), 0, h - 1);
                            if (prevPx < 0) { if (map.Land[ty * w + tx] == 0) continue; int id = ty * w + tx; chain.Add(id); visited.Add(id); prevPx = tx; prevPy = ty; continue; }
                            int cx = prevPx, cy = prevPy;
                            while (cx != tx || cy != ty)
                            {
                                int dx = tx - cx, dy = ty - cy;
                                if (Math.Abs(dx) >= Math.Abs(dy)) cx += dx > 0 ? 1 : -1; else cy += dy > 0 ? 1 : -1;
                                int ci = cy * w + cx;
                                if (map.Land[ci] == 0) { hitSea = true; break; }
                                if (visited.Add(ci)) chain.Add(ci);
                            }
                            if (hitSea) break;
                            prevPx = tx; prevPy = ty;
                        }
                        if (chain.Count < 14 || hitSea) continue;
                        // Skip if upstream start is already drawn (only truncate at first confluence so shared parent tails never suppress tributaries!)
                        int firstHit = -1;
                        for (int i = 0; i < chain.Count; i++) if (map.Rivers[chain[i]] < 200 || TouchesRiver(map.Rivers, chain[i], w, h)) { firstHit = i; break; }
                        if (firstHit >= 0 && firstHit < 14) continue;
                        if (firstHit >= 14) chain.RemoveRange(firstHit, chain.Count - firstHit);
                        // Ensure start isn't already touching river/sea
                        int s0 = 0;
                        while (s0 < chain.Count - 12 && (TouchesSea(map.Rivers, chain[s0], w, h) || TouchesRiver(map.Rivers, chain[s0], w, h))) s0++;
                        if (chain.Count - s0 < 14) continue;
                        // BFS from downstream tip (max 24 steps on land) to reach existing river or sea!
                        int tip = chain[chain.Count - 1];
                        var bPrev = new Dictionary<int, int>();
                        var bDist = new Dictionary<int, int>();
                        var bq = new Queue<int>();
                        bPrev[tip] = -1; bDist[tip] = 0; bq.Enqueue(tip);
                        int found = -1; bool foundSea = false;
                        while (bq.Count > 0 && found < 0)
                        {
                            int u = bq.Dequeue(); int d = bDist[u];
                            if (d >= 24) continue;
                            int ux = u % w, uy = u / w;
                            int[] unbs = { ux > 0 ? u - 1 : -1, ux + 1 < w ? u + 1 : -1, uy > 0 ? u - w : -1, uy + 1 < h ? u + w : -1 };
                            foreach (int nb in unbs)
                            {
                                if (nb < 0 || bPrev.ContainsKey(nb)) continue;
                                if (map.Rivers[nb] == 254) { found = u; foundSea = true; break; }
                                if (map.Rivers[nb] < 200 && map.Rivers[nb] != 0 && !visited.Contains(nb)) { found = u; foundSea = false; break; }
                                if (map.Land[nb] != 0 && !visited.Contains(nb) && !Creates2x2(map.Rivers, nb, w, h))
                                {
                                    bPrev[nb] = u; bDist[nb] = d + 1; bq.Enqueue(nb);
                                }
                            }
                        }
                        if (found < 0) continue;
                        var bridge = new List<int>();
                        for (int cur = found; cur != -1 && cur != tip; cur = bPrev[cur]) bridge.Add(cur);
                        bridge.Reverse();
                        var full = new List<int>();
                        for (int i = s0; i < chain.Count; i++) full.Add(chain[i]);
                        foreach (int b in bridge) full.Add(b);
                        for (int i = 0; i < full.Count - 2; i++)
                        {
                            int ux = full[i] % w, uy = full[i] / w;
                            for (int j = full.Count - 1; j >= i + 2; j--)
                                if (Math.Abs(ux - full[j] % w) + Math.Abs(uy - full[j] / w) == 1) { full.RemoveRange(i + 1, j - i - 1); break; }
                        }
                        if (full.Count < 14) continue;
                        if (TouchesRiver(map.Rivers, full[0], w, h) || TouchesSea(map.Rivers, full[0], w, h)) continue;
                        bool ok2 = true;
                        for (int i = 0; i < full.Count; i++)
                        {
                            if (map.Rivers[full[i]] < 200 || Creates2x2(map.Rivers, full[i], w, h)) { ok2 = false; break; }
                            if (!foundSea && i == full.Count - 1 && TouchesSource(map.Rivers, full[i], w, h)) { ok2 = false; break; }
                        }
                        if (!ok2) continue;
                        for (int i = 0; i < full.Count; i++)
                        {
                            double t = (double)i / Math.Max(1, full.Count - 1);
                            byte wIdx = reach.AreaKm2 >= 300000 ? (t < 0.25 ? (byte)4 : t < 0.65 ? (byte)6 : (byte)9) :
                                        reach.AreaKm2 >= 100000 ? (t < 0.35 ? (byte)3 : t < 0.7 ? (byte)4 : (byte)6) :
                                        (t < 0.5 ? (byte)3 : (byte)4);
                            if (i == 0) map.Rivers[full[i]] = 0;
                            else if (!foundSea && i == full.Count - 1) map.Rivers[full[i]] = 1;
                            else map.Rivers[full[i]] = wIdx;
                        }
                        bridged++; added++; totalTrib++;
                    }
                    if (added == 0) break;
                }
                Console.WriteLine("    [patria-bridge] connected={0} additional gapless tributaries", bridged);
            }

            // Clean any 2x2 river blocks iteratively (always keeping 0/1 markers and preserving connectivity!)
            for (int kPass = 0; kPass < 8; kPass++)
            {
                int fixed2x2 = 0;
                for (int y = 0; y < h - 1; y++)
                {
                    for (int x = 0; x < w - 1; x++)
                    {
                        int i00 = y * w + x, i10 = i00 + 1, i01 = i00 + w, i11 = i01 + 1;
                        if (map.Rivers[i00] >= 254 || map.Rivers[i10] >= 254 || map.Rivers[i01] >= 254 || map.Rivers[i11] >= 254) continue;
                        int[] qs = { i00, i10, i01, i11 };
                        int bestDrop = -1, bestExt = 99, bestW = 99;
                        foreach (int qIdx in qs)
                        {
                            byte qv = map.Rivers[qIdx];
                            if (qv <= 1) continue;
                            int qx = qIdx % w, qy = qIdx / w;
                            int ext = 0;
                            if (qx > 0 && map.Rivers[qIdx - 1] < 254 && Array.IndexOf(qs, qIdx - 1) < 0) ext++;
                            if (qx + 1 < w && map.Rivers[qIdx + 1] < 254 && Array.IndexOf(qs, qIdx + 1) < 0) ext++;
                            if (qy > 0 && map.Rivers[qIdx - w] < 254 && Array.IndexOf(qs, qIdx - w) < 0) ext++;
                            if (qy + 1 < h && map.Rivers[qIdx + w] < 254 && Array.IndexOf(qs, qIdx + w) < 0) ext++;
                            if (ext < bestExt || (ext == bestExt && qv < bestW)) { bestExt = ext; bestW = qv; bestDrop = qIdx; }
                        }
                        if (bestDrop >= 0 && bestExt == 0) { map.Rivers[bestDrop] = 255; fixed2x2++; }
                        else if (bestDrop >= 0 && bestExt == 1 && kPass >= 2)
                        {
                            // Only drop if the single external neighbor already connects back through the rest of the 2x2? No, simply skip unless safe:
                            // Check if removing bestDrop turns a tributary into a 1px shorter branch (still 0 gaps if ext stays connected!)
                            int qx = bestDrop % w, qy = bestDrop / w;
                            bool adjSea = (qx > 0 && map.Rivers[bestDrop - 1] == 254) || (qx + 1 < w && map.Rivers[bestDrop + 1] == 254) ||
                                          (qy > 0 && map.Rivers[bestDrop - w] == 254) || (qy + 1 < h && map.Rivers[bestDrop + w] == 254);
                            if (!adjSea) { map.Rivers[bestDrop] = 255; fixed2x2++; }
                        }
                    }
                }
                if (fixed2x2 == 0) break;
            }

            // Repair any dead-end inland river tips (deg==1, not sea, not 0) -> promote to valid source (0) so ZERO broken tips exist!
            for (int y = 1; y < h - 1; y++)
            {
                for (int x = 1; x < w - 1; x++)
                {
                    int i = y * w + x;
                    byte v = map.Rivers[i];
                    if (v == 0 || v >= 254) continue;
                    int[] nbs = { i - 1, i + 1, i - w, i + w };
                    int degR = 0, nSea = 0, nSrc = 0;
                    foreach (int nb in nbs) { byte nv = map.Rivers[nb]; if (nv < 254) { degR++; if (nv == 0) nSrc++; } else if (nv == 254) nSea++; }
                    if (degR == 1 && nSea == 0 && nSrc == 0) map.Rivers[i] = 0;
                    else if (degR == 1 && nSea == 0 && nSrc > 0) map.Rivers[i] = 255;
                }
            }

            // Ensure every deg>=3 junction has an explicit Clausewitz flow-in (1) marker on its smallest incoming tributary branch!
            int addedFlow = 0;
            for (int y = 1; y < h - 1; y++)
            {
                for (int x = 1; x < w - 1; x++)
                {
                    int i = y * w + x;
                    byte v = map.Rivers[i];
                    if (v < 3 || v >= 254) continue;
                    int[] nbs = { i - 1, i + 1, i - w, i + w };
                    int degR = 0, nFlow = 0;
                    foreach (int nb in nbs) { byte nv = map.Rivers[nb]; if (nv < 254) { degR++; if (nv == 1 || nv == 2) nFlow++; } }
                    if (degR < 3 || nFlow > 0) continue;
                    int pick = -1; byte pickW = 255;
                    foreach (int nb in nbs)
                    {
                        byte nv = map.Rivers[nb];
                        if (nv < 3 || nv >= 254) continue;
                        int nx = nb % w, ny = nb / w;
                        if (nx <= 0 || nx + 1 >= w || ny <= 0 || ny + 1 >= h) continue;
                        int[] nnbs = { nb - 1, nb + 1, nb - w, nb + w };
                        int ndeg = 0; bool nBad = false;
                        foreach (int nnb in nnbs)
                        {
                            byte nnv = map.Rivers[nnb];
                            if (nnv < 254) { ndeg++; if (nnv == 0 || nnv == 1) nBad = true; }
                            else if (nnv == 254) nBad = true;
                        }
                        if (ndeg == 2 && !nBad && nv < pickW) { pickW = nv; pick = nb; }
                    }
                    if (pick >= 0) { map.Rivers[pick] = 1; addedFlow++; }
                }
            }
            if (addedFlow > 0) Console.WriteLine("    [river-junctions] marked {0} missing flow-in (1) confluences", addedFlow);

            // STRICT CLEANUP: remove ANY connected river component that does NOT reach sea (254) -> GUARANTEES 0 floating inland rivers!
            var cVis = new byte[n];
            var cQ = new Queue<int>(1024);
            var compPx = new List<int>(1024);
            int removedInland = 0;
            for (int i = 0; i < n; i++)
            {
                if (cVis[i] != 0 || map.Rivers[i] >= 254) continue;
                compPx.Clear(); bool touchesSea = false;
                cVis[i] = 1; cQ.Enqueue(i);
                while (cQ.Count > 0)
                {
                    int u = cQ.Dequeue(); compPx.Add(u);
                    int ux = u % w, uy = u / w;
                    if (ux > 0) { byte v = map.Rivers[u - 1]; if (v == 254) touchesSea = true; else if (v < 254 && cVis[u - 1] == 0) { cVis[u - 1] = 1; cQ.Enqueue(u - 1); } }
                    if (ux + 1 < w) { byte v = map.Rivers[u + 1]; if (v == 254) touchesSea = true; else if (v < 254 && cVis[u + 1] == 0) { cVis[u + 1] = 1; cQ.Enqueue(u + 1); } }
                    if (uy > 0) { byte v = map.Rivers[u - w]; if (v == 254) touchesSea = true; else if (v < 254 && cVis[u - w] == 0) { cVis[u - w] = 1; cQ.Enqueue(u - w); } }
                    if (uy + 1 < h) { byte v = map.Rivers[u + w]; if (v == 254) touchesSea = true; else if (v < 254 && cVis[u + w] == 0) { cVis[u + w] = 1; cQ.Enqueue(u + w); } }
                }
                if (!touchesSea)
                {
                    foreach (int u in compPx) map.Rivers[u] = 255;
                    removedInland++;
                }
            }
            if (removedInland > 0) Console.WriteLine("  Removed {0} disconnected inland-only river components (0 floating rivers!)", removedInland);

            // Final strict topology check & cleanup of any rare 2x2 pixel without disconnecting
            int srcCount = 0, badSrc = 0, flowInCount = 0, blocks = 0;
            for (int y = 1; y < h - 1; y++)
            {
                int row = y * w;
                for (int x = 1; x < w - 1; x++)
                {
                    int i = row + x;
                    byte v = map.Rivers[i];
                    if (v >= 254) continue;
                    int deg = 0;
                    if (map.Rivers[i - 1] < 254) deg++;
                    if (map.Rivers[i + 1] < 254) deg++;
                    if (map.Rivers[i - w] < 254) deg++;
                    if (map.Rivers[i + w] < 254) deg++;
                    if (v == 0) { srcCount++; if (deg != 1) badSrc++; }
                    else if (v == 1) flowInCount++;
                    if (map.Rivers[i + 1] < 254 && map.Rivers[i + w] < 254 && map.Rivers[i + w + 1] < 254) blocks++;
                }
            }
            Console.WriteLine("  Rivers TOTAL (continuous, 0 gaps!): mainstems={0}, tributaries={1}, skipped={2}, src={3} (bad={4}), flowIn={5}, 2x2={6}",
                totalMain, totalTrib, totalSkip, srcCount, badSrc, flowInCount, blocks);
        }

        static bool TouchesSource(byte[] riv, int u, int w, int h)
        {
            int x = u % w, y = u / w;
            return (x > 0 && riv[u - 1] == 0) || (x + 1 < w && riv[u + 1] == 0) ||
                   (y > 0 && riv[u - w] == 0) || (y + 1 < h && riv[u + w] == 0);
        }

        static bool TouchesRiver(byte[] riv, int u, int w, int h)
        {
            int x = u % w, y = u / w;
            return (x > 0 && riv[u - 1] < 200) || (x + 1 < w && riv[u + 1] < 200) ||
                   (y > 0 && riv[u - w] < 200) || (y + 1 < h && riv[u + w] < 200);
        }

        static bool TouchesSea(byte[] riv, int u, int w, int h)
        {
            int x = u % w, y = u / w;
            return (x > 0 && riv[u - 1] == 254) || (x + 1 < w && riv[u + 1] == 254) ||
                   (y > 0 && riv[u - w] == 254) || (y + 1 < h && riv[u + w] == 254);
        }

        static bool Creates2x2(byte[] riv, int u, int w, int h)
        {
            int x = u % w, y = u / w;
            if (x > 0 && y > 0 && riv[u - 1] < 200 && riv[u - w] < 200 && riv[u - w - 1] < 200) return true;
            if (x + 1 < w && y > 0 && riv[u + 1] < 200 && riv[u - w] < 200 && riv[u - w + 1] < 200) return true;
            if (x > 0 && y + 1 < h && riv[u - 1] < 200 && riv[u + w] < 200 && riv[u + w - 1] < 200) return true;
            if (x + 1 < w && y + 1 < h && riv[u + 1] < 200 && riv[u + w] < 200 && riv[u + w + 1] < 200) return true;
            return false;
        }

        static void WriteCitiesBmp(string path, BuiltMap map, DesiaData data, byte[] pal, int palCount)
        {
            var pix = new byte[BuiltMap.W * BuiltMap.H];
            for (int i = 0; i < pix.Length; i++) pix[i] = map.Land[i] == 0 ? (byte)1 : (byte)0;
            // Mark major Patria cities (>250k) & country capitals with cluster index 15
            foreach (var c in data.Countries)
            {
                StampCity(pix, map.Land, c.LabelX, c.LabelY, 3);
            }
            foreach (var city in data.Cities)
            {
                if (city.Population >= 250000)
                {
                    int rad = city.Population >= 2000000 ? 4 : city.Population >= 800000 ? 3 : 2;
                    StampCity(pix, map.Land, city.X, city.Y, rad);
                }
            }
            BmpDdsTga.WriteBmp8(path, BuiltMap.W, BuiltMap.H, pix, pal, palCount);
        }

        static void StampCity(byte[] pix, byte[] land, double wx, double wy, int rad)
        {
            int cx = Clamp(BuiltMap.PadX + (int)(wx / BuiltMap.WorldW * BuiltMap.WorldPixW), 0, BuiltMap.W - 1);
            int cy = Clamp((int)(wy / BuiltMap.WorldH * BuiltMap.H), 0, BuiltMap.H - 1);
            for (int dy = -rad; dy <= rad; dy++)
            {
                int y = cy + dy;
                if (y < 0 || y >= BuiltMap.H) continue;
                for (int dx = -rad; dx <= rad; dx++)
                {
                    if (dx * dx + dy * dy > rad * rad) continue;
                    int x = cx + dx;
                    if (x < 0 || x >= BuiltMap.W) continue;
                    int i = y * BuiltMap.W + x;
                    if (land[i] != 0) pix[i] = 15;
                }
            }
        }

        static void WriteColormaps(string terrainDir, BuiltMap map, short[] elev, byte[] bio, DesiaData data)
        {
            int cw = BuiltMap.W / 2, ch = BuiltMap.H / 2;
            var bgra = new byte[cw * ch * 4];
            var water = new byte[cw * ch * 4];
            // Biome base colors (RGB)
            int[][] bioCol = new int[][] {
                new[]{38,94,58},   // 0 tropical rainforest
                new[]{66,118,62},  // 1 tropical seasonal
                new[]{134,152,82}, // 2 savanna
                new[]{196,166,112},// 3 hot desert
                new[]{176,158,126},// 4 cold desert
                new[]{148,158,98}, // 5 steppe
                new[]{126,138,88}, // 6 mediterranean
                new[]{82,124,74},  // 7 temperate broadleaf
                new[]{88,122,82},  // 8 temperate mixed
                new[]{58,112,86},  // 9 temperate rainforest
                new[]{72,100,82},  // 10 boreal
                new[]{126,136,116},// 11 forest tundra
                new[]{156,158,142},// 12 tundra
                new[]{224,230,234},// 13 permanent ice
                new[]{112,122,96}  // 14 montane
            };
            for (int y = 0; y < ch; y++)
            {
                int sy = y * 2;
                int sy0 = Math.Max(0, sy - 2), sy1 = Math.Min(BuiltMap.H - 1, sy + 2);
                for (int x = 0; x < cw; x++)
                {
                    int sx = x * 2;
                    int si = sy * BuiltMap.W + sx;
                    int di = (y * cw + x) * 4;
                    // Water colormap
                    water[di + 0] = 112; // B
                    water[di + 1] = 66;  // G
                    water[di + 2] = 28;  // R
                    water[di + 3] = 255; // A

                    if (map.Land[si] == 0)
                    {
                        bool nearLand = (map.Height[si] > 90);
                        bgra[di + 0] = nearLand ? (byte)158 : (byte)118;
                        bgra[di + 1] = nearLand ? (byte)112 : (byte)70;
                        bgra[di + 2] = nearLand ? (byte)64 : (byte)32;
                        bgra[di + 3] = 0; // no city light
                    }
                    else
                    {
                        int b = Math.Min(14, (int)bio[si]);
                        double e = Math.Max(0, (int)elev[si]);
                        double r = bioCol[b][0], g = bioCol[b][1], bl = bioCol[b][2];
                        if (e > 1600)
                        {
                            double t = Math.Min(1.0, (e - 1600.0) / 2800.0);
                            r = r * (1 - t) + 185 * t;
                            g = g * (1 - t) + 178 * t;
                            bl = bl * (1 - t) + 172 * t;
                        }
                        // Subtle hillshade
                        int sx0 = Math.Max(0, sx - 2), sx1 = Math.Min(BuiltMap.W - 1, sx + 2);
                        double gx = map.Height[sy * BuiltMap.W + sx1] - map.Height[sy * BuiltMap.W + sx0];
                        double gy = map.Height[sy1 * BuiltMap.W + sx] - map.Height[sy0 * BuiltMap.W + sx];
                        double shade = 1.0 + ClampD((-gx - gy) * 0.012, -0.25, 0.25);
                        bgra[di + 0] = (byte)Clamp((int)(bl * shade), 0, 255);
                        bgra[di + 1] = (byte)Clamp((int)(g * shade), 0, 255);
                        bgra[di + 2] = (byte)Clamp((int)(r * shade), 0, 255);
                        bgra[di + 3] = 0;
                    }
                }
            }
            // Add city lights alpha in Patria major cities & world capitals
            foreach (var c in data.Countries)
            {
                int cx = Clamp((BuiltMap.PadX + (int)(c.LabelX / BuiltMap.WorldW * BuiltMap.WorldPixW)) / 2, 0, cw - 1);
                int cy = Clamp((int)(c.LabelY / BuiltMap.WorldH * ch), 0, ch - 1);
                bgra[(cy * cw + cx) * 4 + 3] = 200;
            }
            foreach (var city in data.Cities)
            {
                if (city.Population >= 500000)
                {
                    int cx = Clamp((BuiltMap.PadX + (int)(city.X / BuiltMap.WorldW * BuiltMap.WorldPixW)) / 2, 0, cw - 1);
                    int cy = Clamp((int)(city.Y / BuiltMap.WorldH * ch), 0, ch - 1);
                    bgra[(cy * cw + cx) * 4 + 3] = (byte)Math.Min(255, 110 + (int)(city.Population / 80000));
                }
            }
            BmpDdsTga.WriteDdsBgra32(Path.Combine(terrainDir, "colormap_rgb_cityemissivemask_a.dds"), cw, ch, bgra);
            BmpDdsTga.WriteDdsBgra32(Path.Combine(terrainDir, "colormap_water_0.dds"), cw, ch, water);
            // Write matching _1 and _2 water mip-level files & fow_rgb_waterspec_a.dds (all matching 2048x1024 base size!)
            WriteSolidWaterDds(Path.Combine(terrainDir, "colormap_water_1.dds"), cw / 2, ch / 2);
            WriteSolidWaterDds(Path.Combine(terrainDir, "colormap_water_2.dds"), cw / 4, ch / 4);
            WriteSolidFowDds(Path.Combine(terrainDir, "fow_rgb_waterspec_a.dds"), cw, ch, map);
        }

        static void WriteSolidFowDds(string path, int w, int h, BuiltMap map)
        {
            var buf = new byte[w * h * 4];
            for (int y = 0; y < h; y++)
            {
                int sy = y * 2;
                for (int x = 0; x < w; x++)
                {
                    int sx = x * 2;
                    bool isSea = map.Land[sy * BuiltMap.W + sx] == 0;
                    int di = (y * w + x) * 4;
                    buf[di + 0] = 64;
                    buf[di + 1] = 64;
                    buf[di + 2] = 64;
                    buf[di + 3] = isSea ? (byte)200 : (byte)0; // water specular in alpha
                }
            }
            BmpDdsTga.WriteDdsBgra32(path, w, h, buf);
        }

        static void WriteSolidWaterDds(string path, int w, int h)
        {
            var buf = new byte[w * h * 4];
            for (int i = 0; i < w * h; i++)
            {
                buf[i * 4 + 0] = 112;
                buf[i * 4 + 1] = 66;
                buf[i * 4 + 2] = 28;
                buf[i * 4 + 3] = 255;
            }
            BmpDdsTga.WriteDdsBgra32(path, w, h, buf);
        }

        static void GenerateProvinces(BuiltMap map, DesiaData data)
        {
            int w = BuiltMap.W, h = BuiltMap.H, n = w * h;
            int nextId = 1;

            // Group land pixels by region key: (countryIdx << 16) | subIdx
            // So EVERY province is strictly inside 1 country AND (in Patria) strictly inside 1 subdivision!
            var zonePixels = new Dictionary<int, List<int>>();
            var zoneCountry = new Dictionary<int, int>();
            var zoneSub = new Dictionary<int, int>();
            var patriaCountries = new HashSet<int>();
            var countryByName = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var c in data.Countries)
            {
                countryByName[c.Name] = c.ColorIndex;
                if (c.IsPatria1936) patriaCountries.Add(c.ColorIndex);
            }
            foreach (var s in data.Subdivisions)
            {
                int pi;
                if (countryByName.TryGetValue(s.ParentCountry, out pi)) patriaCountries.Add(pi);
            }

            for (int i = 0; i < n; i++)
            {
                if (map.Land[i] == 0) continue;
                int ci = map.CountryMap[i];
                int si = patriaCountries.Contains(ci) ? map.SubMap[i] : 0;
                int key = (ci << 16) | si;
                List<int> list;
                if (!zonePixels.TryGetValue(key, out list))
                {
                    list = new List<int>(1024);
                    zonePixels[key] = list;
                    zoneCountry[key] = ci;
                    zoneSub[key] = si;
                }
                list.Add(i);
            }

            // First, find connected components per zone and seed Voronoi provinces inside each component
            // Target ~600 px/province for normal land (~3,500–4,200 land provinces total worldwide!)
            var visited = new int[n];
            int stamp = 0;
            var q = new Queue<int>(4096);
            var rng = new Random(19800101);
            var bfsQ = new Queue<int>(16384);

            // Sort zone keys deterministically
            var keys = new List<int>(zonePixels.Keys);
            keys.Sort();

            foreach (int key in keys)
            {
                var pixels = zonePixels[key];
                int ci = zoneCountry[key];
                int si = zoneSub[key];
                int targetArea = si > 0 ? 190 : 360; // crisp HOI4-scale provinces (finer in Patria!)
                if (pixels.Count < 80)
                {
                    // Tiny enclave/zone: make it 1 province (or split later if multi-island)
                }

                // Collect major connected components of this zone
                var comps = new List<List<int>>();
                stamp++;
                foreach (int start in pixels)
                {
                    if (visited[start] == stamp) continue;
                    var comp = new List<int>();
                    visited[start] = stamp;
                    q.Enqueue(start);
                    while (q.Count > 0)
                    {
                        int u = q.Dequeue();
                        comp.Add(u);
                        int ux = u % w, uy = u / w;
                        if (ux > 0) { int v = u - 1; if (visited[v] != stamp && map.Land[v] != 0 && ((map.CountryMap[v] << 16) | (patriaCountries.Contains(map.CountryMap[v]) ? map.SubMap[v] : 0)) == key) { visited[v] = stamp; q.Enqueue(v); } }
                        if (ux < w - 1) { int v = u + 1; if (visited[v] != stamp && map.Land[v] != 0 && ((map.CountryMap[v] << 16) | (patriaCountries.Contains(map.CountryMap[v]) ? map.SubMap[v] : 0)) == key) { visited[v] = stamp; q.Enqueue(v); } }
                        if (uy > 0) { int v = u - w; if (visited[v] != stamp && map.Land[v] != 0 && ((map.CountryMap[v] << 16) | (patriaCountries.Contains(map.CountryMap[v]) ? map.SubMap[v] : 0)) == key) { visited[v] = stamp; q.Enqueue(v); } }
                        if (uy < h - 1) { int v = u + w; if (visited[v] != stamp && map.Land[v] != 0 && ((map.CountryMap[v] << 16) | (patriaCountries.Contains(map.CountryMap[v]) ? map.SubMap[v] : 0)) == key) { visited[v] = stamp; q.Enqueue(v); } }
                    }
                    comps.Add(comp);
                }

                // Sort largest component first; merge tiny offshore islets (<12 px) into the nearest big province of the same zone if possible, or keep >=12 px islands as provinces
                comps.Sort((a, b) => b.Count.CompareTo(a.Count));
                var bigComps = new List<List<int>>();
                var tinyIslets = new List<List<int>>();
                for (int k = 0; k < comps.Count; k++)
                {
                    if (k == 0 || comps[k].Count >= 20) bigComps.Add(comps[k]);
                    else tinyIslets.Add(comps[k]);
                }

                int firstZoneProvId = nextId;
                foreach (var comp in bigComps)
                {
                    int desired = Math.Max(1, (int)Math.Round(comp.Count / (double)targetArea));
                    // Ensure small nations still get at least 2 provinces if big enough
                    if (comp.Count >= 400 && desired < 2) desired = 2;
                        if (desired == 1 && !(si > 0 && data.PatriaDensity != null && comp.Count >= 120))
                        {
                            int pid = nextId++;
                            foreach (int u in comp) map.ProvMap[u] = pid;
                            map.Provinces.Add(new ProvinceInfo { Id = pid, IsSea = false, CountryIdx = ci, SubIdx = si });
                        }
                        else
                        {
                            var seeds = new List<int>();
                            if (si > 0 && data.PatriaDensity != null)
                            {
                                // Density-weighted Poisson-disc seeding inside Patria:
                                //   >=300/km2 (metros)  -> ~6.5px spacing (~60-80px/prov: crisp small tactical provinces!)
                                //   100-300/km2 (urban) -> ~8.5px spacing (~95-125px/prov)
                                //   40-100/km2 (dense)  -> ~11px spacing  (~150px/prov)
                                //   15-40/km2 (rural)   -> ~14px spacing  (~220px/prov)
                                //   5-15/km2 (sparse)   -> ~18px spacing  (~360px/prov)
                                //   <5/km2 (wilderness) -> ~22px spacing  (~500px/prov: sweeping open provinces!)
                                var cands = new List<KeyValuePair<double, int>>(comp.Count / 4 + 8);
                                var localDistMap = new Dictionary<int, double>();
                                for (int idx = 0; idx < comp.Count; idx++)
                                {
                                    int u = comp[idx];
                                    int ux = u % w, uy = u / w;
                                    if (((ux + uy) & 1) != 0 && comp.Count > 200) continue;
                                    double wx = (ux - BuiltMap.PadX + 0.5) * BuiltMap.WorldW / BuiltMap.WorldPixW;
                                    double wy = (uy + 0.5) * BuiltMap.WorldH / BuiltMap.H;
                                    double d = data.SampleDensity(wx, wy);
                                    if (d < 0) d = 1.0;
                                    // Deterministic tiny jitter prevents rigid rows in uniform countryside
                                    double jitter = ((unchecked((uint)u * 2654435761u) >> 20) / 4096.0) * 0.6;
                                    cands.Add(new KeyValuePair<double, int>(Math.Log(1.0 + d) + jitter, u));
                                }
                                cands.Sort((a, b) => b.Key.CompareTo(a.Key));

                                const int gridCell = 24;
                                var grid = new Dictionary<long, List<int>>();
                                Func<int, double> getMinDist = pxIdx =>
                                {
                                    double md;
                                    if (localDistMap.TryGetValue(pxIdx, out md)) return md;
                                    int gx = pxIdx % w, gy = pxIdx / w;
                                    double wx = (gx - BuiltMap.PadX + 0.5) * BuiltMap.WorldW / BuiltMap.WorldPixW;
                                    double wy = (gy + 0.5) * BuiltMap.WorldH / BuiltMap.H;
                                    double d = data.SampleDensity(wx, wy);
                                    if (d >= 300) md = 7.5;
                                    else if (d >= 100) md = 9.0;
                                    else if (d >= 40) md = 11.0;
                                    else if (d >= 15) md = 14.0;
                                    else if (d >= 5) md = 18.0;
                                    else md = 22.0;
                                    localDistMap[pxIdx] = md;
                                    return md;
                                };
                                foreach (var cand in cands)
                                {
                                    int u = cand.Value;
                                    int ux = u % w, uy = u / w;
                                    double ud = getMinDist(u);
                                    int gcx = ux / gridCell, gcy = uy / gridCell;
                                    bool tooClose = false;
                                    for (int dy = -1; dy <= 1 && !tooClose; dy++)
                                    {
                                        for (int dx = -1; dx <= 1 && !tooClose; dx++)
                                        {
                                            List<int> cell;
                                            if (!grid.TryGetValue(((long)(gcy + dy) << 32) | (uint)(gcx + dx), out cell)) continue;
                                            for (int j = 0; j < cell.Count; j++)
                                            {
                                                int f = cell[j];
                                                int fx = f % w, fy = f / w;
                                                double fd = getMinDist(f);
                                                double rMin = Math.Min(ud, fd);
                                                double ddx = ux - fx, ddy = uy - fy;
                                                if (ddx * ddx + ddy * ddy < rMin * rMin) { tooClose = true; break; }
                                            }
                                        }
                                    }
                                    if (!tooClose)
                                    {
                                        seeds.Add(u);
                                        long gk = ((long)gcy << 32) | (uint)gcx;
                                        List<int> cell;
                                        if (!grid.TryGetValue(gk, out cell)) { cell = new List<int>(8); grid[gk] = cell; }
                                        cell.Add(u);
                                    }
                                }
                                if (seeds.Count == 0) seeds.Add(comp[0]);
                            }
                            else
                            {
                                // Organic jittered seeding inside component for non-Patria continents
                                int minX = w, maxX = 0, minY = h, maxY = 0;
                                foreach (int u in comp)
                                {
                                    int ux = u % w, uy = u / w;
                                    if (ux < minX) minX = ux; if (ux > maxX) maxX = ux;
                                    if (uy < minY) minY = uy; if (uy > maxY) maxY = uy;
                                }
                                int step = Math.Max(10, (int)Math.Sqrt(targetArea * 1.15));
                                var bucketLists = new Dictionary<long, List<int>>();
                                foreach (int u in comp)
                                {
                                    int ux = u % w, uy = u / w;
                                    int gx = (ux - minX) / step;
                                    int gy = (uy - minY) / step;
                                    long bk = ((long)gy << 32) | (uint)gx;
                                    List<int> bl;
                                    if (!bucketLists.TryGetValue(bk, out bl)) { bl = new List<int>(8); bucketLists[bk] = bl; }
                                    if ((ux + uy) % 3 == 0 || bl.Count == 0) bl.Add(u);
                                }
                                var seedUsed = new HashSet<int>();
                                foreach (var kv in bucketLists)
                                {
                                    var bl = kv.Value;
                                    int pick = bl[rng.Next(bl.Count)];
                                    if (seedUsed.Add(pick)) seeds.Add(pick);
                                }
                                if (seeds.Count == 0) seeds.Add(comp[rng.Next(comp.Count)]);

                                // Enforce minimum spacing between seeds so no sliver provinces appear
                                int minSeedDist2 = (int)(step * step * 0.28);
                                var filteredSeeds = new List<int>();
                                foreach (int s in seeds)
                                {
                                    int sx = s % w, sy = s / w;
                                    bool tooClose = false;
                                    for (int j = 0; j < filteredSeeds.Count; j++)
                                    {
                                        int fx = filteredSeeds[j] % w, fy = filteredSeeds[j] / w;
                                        int dx = sx - fx, dy = sy - fy;
                                        if (dx * dx + dy * dy < minSeedDist2) { tooClose = true; break; }
                                    }
                                    if (!tooClose) filteredSeeds.Add(s);
                                }
                                if (filteredSeeds.Count > 0) seeds = filteredSeeds;
                            }

                        // Organic weighted BFS (Dial's bucket queue) strictly inside this connected component!
                        // Guarantees 100% 4-connectivity AND natural curved borders following rivers & terrain!
                        foreach (int u in comp) map.ProvMap[u] = -1;
                        var seedPids = new List<int>(seeds.Count);
                        var buckets = new Queue<int>[512];
                        int curCost = 0;
                        foreach (int s in seeds)
                        {
                            if (map.ProvMap[s] != -1) continue;
                            int pid = nextId++;
                            map.ProvMap[s] = pid;
                            map.Provinces.Add(new ProvinceInfo { Id = pid, IsSea = false, CountryIdx = ci, SubIdx = si });
                            seedPids.Add(pid);
                            if (buckets[0] == null) buckets[0] = new Queue<int>();
                            buckets[0].Enqueue(s);
                        }
                        var remaining = seeds.Count;
                        while (remaining > 0)
                        {
                            while (buckets[curCost & 511] == null || buckets[curCost & 511].Count == 0) curCost++;
                            int u = buckets[curCost & 511].Dequeue();
                            remaining--;
                            int pid = map.ProvMap[u];
                            int ux = u % w, uy = u / w;
                            int[] nbs = { ux > 0 ? u - 1 : -1, ux < w - 1 ? u + 1 : -1, uy > 0 ? u - w : -1, uy < h - 1 ? u + w : -1 };
                            for (int k = 0; k < 4; k++)
                            {
                                int v = nbs[k];
                                if (v < 0 || map.ProvMap[v] != -1) continue;
                                // Organic step cost: gentle noise + river/ridge barrier so borders hug natural geography!
                                int hv = unchecked((int)(((uint)v * 73856093u) ^ ((uint)pid * 19349663u)) & 3);
                                int stepC = 2 + hv;
                                if (map.Rivers[v] < 200) stepC += 5; // encourage borders to hug rivers!
                                if (Math.Abs(map.Height[v] - map.Height[u]) >= 4) stepC += 3; // hug ridges!
                                int nc = curCost + stepC;
                                map.ProvMap[v] = pid;
                                int bi = nc & 511;
                                if (buckets[bi] == null) buckets[bi] = new Queue<int>();
                                buckets[bi].Enqueue(v);
                                remaining++;
                            }
                        }
                    }
                }

                // Assign tiny islets (<20 px) as belonging to the first province of the same zone — actually Clausewitz allows islets OR better: absorb into nearest land if touching? They don't touch land, so make each island pixel <=20 part of a single small islet province ONLY if >=6px, else make ocean so no 1-pixel glitch!
                foreach (var islet in tinyIslets)
                {
                    if (islet.Count >= 14)
                    {
                        int pid = nextId++;
                        foreach (int u in islet) map.ProvMap[u] = pid;
                        map.Provinces.Add(new ProvinceInfo { Id = pid, IsSea = false, CountryIdx = ci, SubIdx = si });
                    }
                    else
                    {
                        foreach (int u in islet) { map.Land[u] = 0; map.CountryMap[u] = 0; map.SubMap[u] = 0; map.Height[u] = 89; map.Terrain[u] = 15; map.Rivers[u] = 254; }
                    }
                }
                // Suppress unused warning
                if (firstZoneProvId < 0) rng.Next();
            }

            map.MaxLandProvId = nextId - 1;
            Console.WriteLine("  Land provinces created: {0}", map.MaxLandProvId);

            // Generate compact organic ocean sea zones (seaStep=80, NO horizontal wrap so ZERO provinces have TOO LARGE BOX!)
            int seaStep = 80;
            var seaSeeds = new List<int>();
            for (int gy = 0; gy < h; gy += seaStep)
            {
                for (int gx = 0; gx < w; gx += seaStep)
                {
                    int jx = Clamp(gx + 10 + rng.Next(Math.Max(1, seaStep - 20)), 0, w - 1);
                    int jy = Clamp(gy + 10 + rng.Next(Math.Max(1, seaStep - 20)), 0, h - 1);
                    int found = -1;
                    if (map.Land[jy * w + jx] == 0) found = jy * w + jx;
                    else
                    {
                        int yEnd = Math.Min(h, gy + seaStep), xEnd = Math.Min(w, gx + seaStep);
                        for (int y = gy; y < yEnd && found < 0; y += 8)
                            for (int x = gx; x < xEnd && found < 0; x += 8)
                                if (map.Land[y * w + x] == 0) found = y * w + x;
                    }
                    if (found >= 0) seaSeeds.Add(found);
                }
            }
            // Mark all ocean pixels -1
            for (int i = 0; i < n; i++) if (map.Land[i] == 0) map.ProvMap[i] = -1;
            var seaBuckets = new Queue<int>[256];
            seaBuckets[0] = new Queue<int>();
            int seaRemaining = 0;
            foreach (int s in seaSeeds)
            {
                if (map.ProvMap[s] != -1) continue;
                int pid = nextId++;
                map.ProvMap[s] = pid;
                map.Provinces.Add(new ProvinceInfo { Id = pid, IsSea = true, Terrain = "ocean", Continent = "europe" });
                seaBuckets[0].Enqueue(s);
                seaRemaining++;
            }
            int seaCost = 0;
            while (seaRemaining > 0)
            {
                while (seaBuckets[seaCost & 255] == null || seaBuckets[seaCost & 255].Count == 0) seaCost++;
                int u = seaBuckets[seaCost & 255].Dequeue();
                seaRemaining--;
                int pid = map.ProvMap[u];
                int ux = u % w, uy = u / w;
                // No horizontal wrap: prevents Clausewitz "TOO LARGE BOX" warning on dateline provinces!
                int[] nbs = { ux > 0 ? u - 1 : -1, ux < w - 1 ? u + 1 : -1, uy > 0 ? u - w : -1, uy < h - 1 ? u + w : -1 };
                for (int k = 0; k < 4; k++)
                {
                    int v = nbs[k];
                    if (v < 0 || map.ProvMap[v] != -1) continue;
                    int sc = 2 + (unchecked((int)((uint)(v * 2246822519u) ^ (uint)(pid * 3266489917u)) & 3));
                    int nc = seaCost + sc;
                    map.ProvMap[v] = pid;
                    int bi = nc & 255;
                    if (seaBuckets[bi] == null) seaBuckets[bi] = new Queue<int>();
                    seaBuckets[bi].Enqueue(v);
                    seaRemaining++;
                }
            }
            // Any enclosed inland lake/bay not reached by ocean seeds becomes a lake province ONLY if >= 24 px; tiny <=23 px puddles become land!
            for (int i = 0; i < n; i++)
            {
                if (map.ProvMap[i] != -1) continue;
                var puddle = new List<int>();
                bfsQ.Clear();
                map.ProvMap[i] = -2;
                bfsQ.Enqueue(i);
                while (bfsQ.Count > 0)
                {
                    int u = bfsQ.Dequeue(); puddle.Add(u);
                    int ux = u % w, uy = u / w;
                    if (ux > 0) { int v = u - 1; if (map.ProvMap[v] == -1) { map.ProvMap[v] = -2; bfsQ.Enqueue(v); } }
                    if (ux < w - 1) { int v = u + 1; if (map.ProvMap[v] == -1) { map.ProvMap[v] = -2; bfsQ.Enqueue(v); } }
                    if (uy > 0) { int v = u - w; if (map.ProvMap[v] == -1) { map.ProvMap[v] = -2; bfsQ.Enqueue(v); } }
                    if (uy < h - 1) { int v = u + w; if (map.ProvMap[v] == -1) { map.ProvMap[v] = -2; bfsQ.Enqueue(v); } }
                }
                if (puddle.Count < 24)
                {
                    // Absorb tiny puddle into nearest neighboring land province so zero 3-4 px micro-lakes exist!
                    int fillPid = 0;
                    foreach (int u in puddle)
                    {
                        int ux = u % w, uy = u / w;
                        if (ux > 0 && map.ProvMap[u - 1] > 0 && map.ProvMap[u - 1] <= map.MaxLandProvId) { fillPid = map.ProvMap[u - 1]; break; }
                        if (ux < w - 1 && map.ProvMap[u + 1] > 0 && map.ProvMap[u + 1] <= map.MaxLandProvId) { fillPid = map.ProvMap[u + 1]; break; }
                        if (uy > 0 && map.ProvMap[u - w] > 0 && map.ProvMap[u - w] <= map.MaxLandProvId) { fillPid = map.ProvMap[u - w]; break; }
                        if (uy < h - 1 && map.ProvMap[u + w] > 0 && map.ProvMap[u + w] <= map.MaxLandProvId) { fillPid = map.ProvMap[u + w]; break; }
                    }
                    if (fillPid > 0)
                    {
                        int fci = map.Provinces[fillPid - 1].CountryIdx;
                        int fsi = map.Provinces[fillPid - 1].SubIdx;
                        foreach (int u in puddle)
                        {
                            map.ProvMap[u] = fillPid;
                            map.Land[u] = 1;
                            map.CountryMap[u] = (short)fci;
                            map.SubMap[u] = (short)fsi;
                            if (map.Height[u] < 96) map.Height[u] = 96;
                            if (map.Terrain[u] == 15) map.Terrain[u] = 0;
                            if (map.Rivers[u] == 254) map.Rivers[u] = 255;
                        }
                        continue;
                    }
                }
                int pid = nextId++;
                foreach (int u in puddle) map.ProvMap[u] = pid;
                bool isLake = puddle.Count < 500;
                map.Provinces.Add(new ProvinceInfo { Id = pid, IsSea = !isLake, IsLake = isLake, Terrain = isLake ? "lakes" : "ocean", Continent = "europe" });
            }
            Console.WriteLine("  Sea/lake provinces created: {0}", map.Provinces.Count - map.MaxLandProvId);
        }

        static int FixXIntersections(BuiltMap map)
        {
            int w = BuiltMap.W, h = BuiltMap.H, fixedCount = 0;
            // Loop until 0 4-way pixel corners remain anywhere on the map!
            for (int pass = 0; pass < 24; pass++)
            {
                int changed = 0;
                for (int y = 0; y < h - 1; y++)
                {
                    int row = y * w;
                    for (int x = 0; x < w - 1; x++)
                    {
                        int i00 = row + x, i10 = i00 + 1, i01 = i00 + w, i11 = i01 + 1;
                        int a = map.ProvMap[i00], b = map.ProvMap[i10], c = map.ProvMap[i01], d = map.ProvMap[i11];
                        if (a != b && a != c && a != d && b != c && b != d && c != d)
                        {
                            // First prefer same-land/sea AND same-country; on later passes prefer same-land/sea to eliminate ALL X-corners
                            if (map.Land[i00] == map.Land[i10] && map.CountryMap[i00] == map.CountryMap[i10]) map.ProvMap[i10] = a;
                            else if (map.Land[i00] == map.Land[i01] && map.CountryMap[i00] == map.CountryMap[i01]) map.ProvMap[i01] = a;
                            else if (map.Land[i11] == map.Land[i10] && map.CountryMap[i11] == map.CountryMap[i10]) map.ProvMap[i11] = b;
                            else if (pass >= 2 && map.Land[i00] == map.Land[i10]) map.ProvMap[i10] = a;
                            else if (pass >= 2 && map.Land[i00] == map.Land[i01]) map.ProvMap[i01] = a;
                            else if (pass >= 2 && map.Land[i11] == map.Land[i10]) map.ProvMap[i11] = b;
                            else if (pass >= 2 && map.Land[i01] == map.Land[i11]) map.ProvMap[i11] = c;
                            else if (pass >= 3)
                            {
                                // Diagonal land/sea checkerboard: flip one sea corner to match adjacent land so 0 X-crossings exist!
                                if (map.Land[i00] != 0)
                                {
                                    map.ProvMap[i10] = a; map.Land[i10] = 1; map.CountryMap[i10] = map.CountryMap[i00]; map.SubMap[i10] = map.SubMap[i00];
                                    if (map.Height[i10] < 96) map.Height[i10] = 96;
                                    if (map.Terrain[i10] == 15) map.Terrain[i10] = 0;
                                    if (map.Rivers[i10] == 254) map.Rivers[i10] = 255;
                                }
                                else
                                {
                                    map.ProvMap[i00] = b; map.Land[i00] = 1; map.CountryMap[i00] = map.CountryMap[i10]; map.SubMap[i00] = map.SubMap[i10];
                                    if (map.Height[i00] < 96) map.Height[i00] = 96;
                                    if (map.Terrain[i00] == 15) map.Terrain[i00] = 0;
                                    if (map.Rivers[i00] == 254) map.Rivers[i00] = 255;
                                }
                            }
                            else continue;
                            changed++;
                            fixedCount++;
                        }
                    }
                }
                if (changed == 0 && pass >= 5) break;
            }
            return fixedCount;
        }

        static void AssignColorsAndStats(BuiltMap map, DesiaData data, short[] elev, byte[] bio, byte[] fert, byte[] soil)
        {
            int w = BuiltMap.W, h = BuiltMap.H, n = w * h;
            var used = new HashSet<int>();
            used.Add(0); // reserve black (0,0,0)

            var countryByIdx = new Dictionary<int, CountryRecord>();
            foreach (var c in data.Countries) countryByIdx[c.ColorIndex] = c;

            // Deterministic distinct RGB colors (land avoids deep blue, sea leans blue-cyan for visual clarity in provinces.bmp!)
            var rng = new Random(421980);
            foreach (var p in map.Provinces)
            {
                int key;
                byte r, g, b;
                do
                {
                    if (p.IsSea || p.IsLake)
                    {
                        r = (byte)rng.Next(1, 110);
                        g = (byte)rng.Next(20, 175);
                        b = (byte)rng.Next(120, 255);
                    }
                    else
                    {
                        r = (byte)rng.Next(45, 255);
                        g = (byte)rng.Next(25, 245);
                        b = (byte)rng.Next(10, 215);
                    }
                    key = (r << 16) | (g << 8) | b;
                } while (!used.Add(key));
                p.R = r; p.G = g; p.B = b;
                CountryRecord cr;
                if (!p.IsSea && !p.IsLake && countryByIdx.TryGetValue(p.CountryIdx, out cr))
                    p.Continent = cr.Continent;
            }

            // Accumulate pixel stats & adjacencies
            for (int y = 0; y < h; y++)
            {
                int row = y * w;
                for (int x = 0; x < w; x++)
                {
                    int i = row + x;
                    int pid = map.ProvMap[i];
                    if (pid <= 0 || pid > map.Provinces.Count) continue;
                    var p = map.Provinces[pid - 1];
                    p.PixelCount++;
                    if (p.PixelCount == 1) { p.SampleX = x; p.SampleY = y; }
                    p.SumX += x;
                    p.SumY += y;
                    if (!p.IsSea && !p.IsLake)
                    {
                        p.SumElev += elev[i];
                        p.SumFert += fert[i];
                        if (data.PatriaDensity != null)
                        {
                            double dwx = (x - BuiltMap.PadX + 0.5) * BuiltMap.WorldW / BuiltMap.WorldPixW;
                            double dwy = (y + 0.5) * BuiltMap.WorldH / BuiltMap.H;
                            double dv = data.SampleDensity(dwx, dwy);
                            if (dv > 0) p.DensitySum += dv;
                        }
                        int bv = Math.Min(15, (int)bio[i]);
                        p.BioCounts[bv]++;
                        byte tv = map.Terrain[i];
                        if (tv == 1 || tv == 4) p.TerrCounts[1]++;
                        else if (tv == 2 || tv == 17) p.TerrCounts[2]++;
                        else if (tv == 8 || tv == 10 || tv == 11 || tv == 16 || tv == 20) p.TerrCounts[3]++;
                        else if (tv == 3 || tv == 7) p.TerrCounts[4]++;
                        else if (tv == 22) p.TerrCounts[5]++;
                        else if (tv == 9) p.TerrCounts[6]++;
                        else p.TerrCounts[0]++;
                    }

                    // 4-neighbor adjacency & coastal check
                    if (x + 1 < w)
                    {
                        int np = map.ProvMap[i + 1];
                        if (np != pid && np > 0 && np <= map.Provinces.Count)
                        {
                            var q = map.Provinces[np - 1];
                            p.Neighbors.Add(np);
                            q.Neighbors.Add(pid);
                            int bl1; p.BorderLen.TryGetValue(np, out bl1); p.BorderLen[np] = bl1 + 1;
                            q.BorderLen[pid] = bl1 + 1;
                            if (map.Rivers[i] < 254 || map.Rivers[i + 1] < 254)
                            {
                                int rl1; p.RiverBorderLen.TryGetValue(np, out rl1); p.RiverBorderLen[np] = rl1 + 1;
                                q.RiverBorderLen[pid] = rl1 + 1;
                            }
                            if (p.IsSea != q.IsSea && !p.IsLake && !q.IsLake)
                            {
                                p.IsCoastal = true;
                                q.IsCoastal = true;
                            }
                        }
                    }
                    if (y + 1 < h)
                    {
                        int np = map.ProvMap[i + w];
                        if (np != pid && np > 0 && np <= map.Provinces.Count)
                        {
                            var q = map.Provinces[np - 1];
                            p.Neighbors.Add(np);
                            q.Neighbors.Add(pid);
                            int bl2; p.BorderLen.TryGetValue(np, out bl2); p.BorderLen[np] = bl2 + 1;
                            q.BorderLen[pid] = bl2 + 1;
                            if (map.Rivers[i] < 254 || map.Rivers[i + w] < 254)
                            {
                                int rl2; p.RiverBorderLen.TryGetValue(np, out rl2); p.RiverBorderLen[np] = rl2 + 1;
                                q.RiverBorderLen[pid] = rl2 + 1;
                            }
                            if (p.IsSea != q.IsSea && !p.IsLake && !q.IsLake)
                            {
                                p.IsCoastal = true;
                                q.IsCoastal = true;
                            }
                        }
                    }
                }
            }

            // Pick interior pixel closest to each province's centroid (fixes unitstacks "too far away from center" warnings!)
            var bestDist = new double[map.Provinces.Count];
            for (int k = 0; k < bestDist.Length; k++) bestDist[k] = 1e18;
            for (int y = 0; y < h; y++)
            {
                int row = y * w;
                for (int x = 0; x < w; x++)
                {
                    int pid = map.ProvMap[row + x];
                    if (pid <= 0 || pid > map.Provinces.Count) continue;
                    var p = map.Provinces[pid - 1];
                    double dx = x - p.CenterX, dy = y - p.CenterY;
                    double d2 = dx * dx + dy * dy;
                    if (d2 < bestDist[pid - 1])
                    {
                        bestDist[pid - 1] = d2;
                        p.SampleX = x;
                        p.SampleY = y;
                    }
                }
            }

            // Determine dominant terrain category per land province
            foreach (var p in map.Provinces)
            {
                if (p.IsSea) { p.Terrain = "ocean"; continue; }
                if (p.IsLake) { p.Terrain = "lakes"; continue; }
                int best = 0, bestCount = -1;
                for (int k = 0; k < 7; k++)
                {
                    if (p.TerrCounts[k] > bestCount) { bestCount = p.TerrCounts[k]; best = k; }
                }
                p.Terrain = TerrNames[best];
            }

            // Attach all 4,980 Patria cities to their exact province!
            int attached = 0;
            foreach (var city in data.Cities)
            {
                int px = Clamp(BuiltMap.PadX + (int)Math.Round(city.X / BuiltMap.WorldW * BuiltMap.WorldPixW), 0, w - 1);
                int py = Clamp((int)Math.Round(city.Y / BuiltMap.WorldH * h), 0, h - 1);
                int pid = FindNearestLandProv(map, px, py, 10);
                if (pid > 0)
                {
                    map.Provinces[pid - 1].Cities.Add(city);
                    attached++;
                    if (city.Population >= 1200000)
                    {
                        map.Provinces[pid - 1].Terrain = "urban";
                        map.Provinces[pid - 1].IsCityUrban = true;
                    }
                }
            }
            Console.WriteLine("  Attached {0}/{1} Patria cities to provinces", attached, data.Cities.Count);

            // Assign real Patria mineral districts to HOI4 resources
            int resAttached = 0;
            foreach (var rd in data.PatriaResources)
            {
                int px = Clamp(BuiltMap.PadX + (int)Math.Round(rd.X / BuiltMap.WorldW * BuiltMap.WorldPixW), 0, w - 1);
                int py = Clamp((int)Math.Round(rd.Y / BuiltMap.WorldH * h), 0, h - 1);
                int pid = FindNearestLandProv(map, px, py, 12);
                if (pid <= 0) continue;
                var p = map.Provinces[pid - 1];
                int amt = Math.Max(2, (int)Math.Round(rd.Score / 10.0));
                switch (rd.MinIdx)
                {
                    case 0: case 1: p.Steel += amt; break;           // Coal, Iron ore
                    case 2: case 6: case 7: p.Tungsten += Math.Max(1, amt / 2); break; // Copper, Pb-Zn-Ag, Nickel
                    case 3: p.Aluminium += amt; break;               // Bauxite
                    case 8: p.Chromium += amt; break;                // Chromite / Mn
                    case 10: case 11: p.Oil += amt; break;           // Crude oil, Natural gas
                }
                resAttached++;
            }
            Console.WriteLine("  Mapped {0} Patria mineral districts to HOI4 resources", resAttached);

            // Add geology/biome-informed procedural resources outside Patria (plus rubber in tropical rainforests worldwide!)
            foreach (var p in map.Provinces)
            {
                if (p.IsSea || p.IsLake || p.PixelCount == 0) continue;
                int hash = unchecked((int)((uint)p.Id * 2654435761u) & 0x7FFFFFFF);
                int tropCount = p.BioCounts[0] + p.BioCounts[1];
                if (tropCount > p.PixelCount * 0.45 && (hash % 5 == 0))
                    p.Rubber += 4 + (hash % 12);
                if (p.SubIdx == 0) // outside Patria
                {
                    double avgElev = p.SumElev / p.PixelCount;
                    double avgFert = p.SumFert / p.PixelCount;
                    if (avgElev > 900 && (hash % 7 == 0)) p.Steel += 4 + (hash % 16);
                    if (avgElev > 1500 && (hash % 11 == 0)) p.Tungsten += 2 + (hash % 8);
                    if (avgElev > 1300 && (hash % 13 == 0)) p.Chromium += 2 + (hash % 9);
                    if (avgElev < 400 && (p.Terrain == "desert" || p.Terrain == "plains") && (hash % 14 == 0)) p.Oil += 4 + (hash % 14);
                    if (avgFert > 40 && tropCount > p.PixelCount * 0.25 && (hash % 12 == 0)) p.Aluminium += 3 + (hash % 10);
                    if (p.Terrain == "hills" && (hash % 9 == 0)) p.Steel += 3 + (hash % 10);
                }
            }
        }

        static int FindNearestLandProv(BuiltMap map, int px, int py, int maxRad)
        {
            int w = BuiltMap.W, h = BuiltMap.H;
            int id0 = map.ProvMap[py * w + px];
            if (id0 > 0 && id0 <= map.MaxLandProvId) return id0;
            for (int r = 1; r <= maxRad; r++)
            {
                for (int dy = -r; dy <= r; dy++)
                {
                    int y = py + dy;
                    if (y < 0 || y >= h) continue;
                    for (int dx = -r; dx <= r; dx++)
                    {
                        if (Math.Abs(dx) != r && Math.Abs(dy) != r) continue;
                        int x = px + dx;
                        if (x < 0 || x >= w) continue;
                        int id = map.ProvMap[y * w + x];
                        if (id > 0 && id <= map.MaxLandProvId) return id;
                    }
                }
            }
            return 0;
        }

        static void WriteProvincesBmpAndDefs(string mapDir, BuiltMap map)
        {
            int n = BuiltMap.W * BuiltMap.H;
            var rgb = new byte[n * 3];
            for (int i = 0; i < n; i++)
            {
                int pid = map.ProvMap[i];
                if (pid <= 0 || pid > map.Provinces.Count) continue;
                var p = map.Provinces[pid - 1];
                rgb[i * 3 + 0] = p.R;
                rgb[i * 3 + 1] = p.G;
                rgb[i * 3 + 2] = p.B;
            }
            BmpDdsTga.WriteBmp24(Path.Combine(mapDir, "provinces.bmp"), BuiltMap.W, BuiltMap.H, rgb);

            using (var sw = new StreamWriter(Path.Combine(mapDir, "definition.csv"), false, new System.Text.UTF8Encoding(false)))
            {
                sw.WriteLine("0;0;0;0;land;false;unknown;0");
                foreach (var p in map.Provinces)
                {
                    string type = p.IsLake ? "lake" : (p.IsSea ? "sea" : "land");
                    string coastal = p.IsCoastal ? "true" : "false";
                    int contIdx = p.IsSea ? 0 : ContinentIndex(p.Continent);
                    sw.WriteLine("{0};{1};{2};{3};{4};{5};{6};{7}", p.Id, p.R, p.G, p.B, type, coastal, p.Terrain, contIdx);
                }
            }

            using (var sw = new StreamWriter(Path.Combine(mapDir, "adjacencies.csv"), false, new System.Text.UTF8Encoding(false)))
            {
                sw.WriteLine("From;To;Type;Through;start_x;start_y;stop_x;stop_y;adjacency_rule_name;Comment");
                sw.WriteLine("-1;-1;;-1;-1;-1;-1;-1;-1 ");
                sw.WriteLine("#Start province ID;End province ID;Adjacency type;Through province ID;Starting X position;Starting Y position;Ending X position;Ending Y position;Adjacency rule;Comment");
            }
        }

        static int ContinentIndex(string c)
        {
            switch (c)
            {
                case "europe": return 1;
                case "north_america": return 2;
                case "south_america": return 3;
                case "australia": return 4;
                case "africa": return 5;
                case "asia": return 6;
                case "middle_east": return 7;
                default: return 1;
            }
        }

        static void WritePreviews(string dir, BuiltMap map, DesiaData data, short[] elev, byte[] bio)
        {
            Directory.CreateDirectory(dir);
            int pw = 2816, ph = 1024;
            var pol = new byte[pw * ph * 3];
            var hmp = new byte[pw * ph * 3];
            var prv = new byte[pw * ph * 3];
            var cCol = new byte[data.Countries.Count + 1, 3];
            foreach (var c in data.Countries)
            {
                cCol[c.ColorIndex, 0] = c.R;
                cCol[c.ColorIndex, 1] = c.G;
                cCol[c.ColorIndex, 2] = c.B;
            }
            for (int y = 0; y < ph; y++)
            {
                int sy = y * 2;
                for (int x = 0; x < pw; x++)
                {
                    int sx = x * 2;
                    int si = sy * BuiltMap.W + sx;
                    int di = (y * pw + x) * 3;
                    byte hv = map.Height[si];
                    hmp[di] = hv; hmp[di + 1] = hv; hmp[di + 2] = hv;

                    int pid = map.ProvMap[si];
                    if (pid > 0 && pid <= map.Provinces.Count)
                    {
                        var p = map.Provinces[pid - 1];
                        prv[di] = p.R; prv[di + 1] = p.G; prv[di + 2] = p.B;
                    }

                    if (map.Land[si] == 0)
                    {
                        pol[di] = 38; pol[di + 1] = 74; pol[di + 2] = 112;
                    }
                    else
                    {
                        int ci = map.CountryMap[si];
                        byte r = cCol[ci, 0], g = cCol[ci, 1], b = cCol[ci, 2];
                        if (data.UsePatria1936 && (ci <= 0 || ci > data.Countries.Count || !data.Countries[ci - 1].IsPatria1936))
                        {
                            r = 126; g = 132; b = 128; // GER placeholder outside Patria
                        }
                        // Subtle border darkening
                        bool border = (sx > 1 && map.CountryMap[si - 2] != ci) || (sy > 1 && map.CountryMap[si - BuiltMap.W * 2] != ci);
                        if (border) { r = (byte)(r * 0.45); g = (byte)(g * 0.45); b = (byte)(b * 0.45); }
                        else if (map.Rivers[si] < 200) { r = 45; g = 110; b = 175; }
                        pol[di] = r; pol[di + 1] = g; pol[di + 2] = b;
                    }
                }
            }
            BmpDdsTga.WritePngRgb(Path.Combine(dir, "preview_political.png"), pw, ph, pol);
            BmpDdsTga.WritePngRgb(Path.Combine(dir, "preview_heightmap.png"), pw, ph, hmp);
            BmpDdsTga.WritePngRgb(Path.Combine(dir, "preview_provinces.png"), pw, ph, prv);

            // Dedicated continuous rivers preview (sources=bright green, confluences=bright red, streams=bright cyan-blue)
            var rivPng = new byte[pw * ph * 3];
            for (int y = 0; y < ph; y++)
            {
                int sy = y * 2;
                for (int x = 0; x < pw; x++)
                {
                    int sx = x * 2, di = (y * pw + x) * 3;
                    byte v = 255;
                    bool isSea = true;
                    // Max-priority sample inside 2x2 block so 1px rivers never drop out of preview
                    for (int dy = 0; dy < 2; dy++)
                        for (int dx = 0; dx < 2; dx++)
                        {
                            int si = (sy + dy) * BuiltMap.W + (sx + dx);
                            if (map.Land[si] != 0) isSea = false;
                            byte rv = map.Rivers[si];
                            if (rv < 200 && (v >= 200 || rv < v)) v = rv;
                        }
                    if (v == 0) { rivPng[di] = 0; rivPng[di + 1] = 255; rivPng[di + 2] = 0; }
                    else if (v == 1) { rivPng[di] = 255; rivPng[di + 1] = 40; rivPng[di + 2] = 40; }
                    else if (v < 200) { rivPng[di] = 30; rivPng[di + 1] = 175; rivPng[di + 2] = 255; }
                    else if (isSea) { rivPng[di] = 26; rivPng[di + 1] = 46; rivPng[di + 2] = 74; }
                    else { rivPng[di] = 205; rivPng[di + 1] = 208; rivPng[di + 2] = 198; }
                }
            }
            BmpDdsTga.WritePngRgb(Path.Combine(dir, "preview_rivers.png"), pw, ph, rivPng);

            // Dedicated 1:1 zoomed preview of 1936 Patria for exact border verification
            if (data.UsePatria1936)
            {
                var isP = new bool[data.Countries.Count + 1];
                foreach (var c in data.Countries) if (c.IsPatria1936) isP[c.ColorIndex] = true;
                int minX = BuiltMap.W, maxX = 0, minY = BuiltMap.H, maxY = 0;
                for (int y = 0; y < BuiltMap.H; y++)
                {
                    int row = y * BuiltMap.W;
                    for (int x = 0; x < BuiltMap.W; x++)
                    {
                        int ci = map.CountryMap[row + x];
                        if (ci > 0 && ci < isP.Length && isP[ci])
                        {
                            if (x < minX) minX = x; if (x > maxX) maxX = x;
                            if (y < minY) minY = y; if (y > maxY) maxY = y;
                        }
                    }
                }
                if (maxX > minX && maxY > minY)
                {
                    minX = Math.Max(0, minX - 48); maxX = Math.Min(BuiltMap.W - 1, maxX + 48);
                    minY = Math.Max(0, minY - 48); maxY = Math.Min(BuiltMap.H - 1, maxY + 48);
                    int zw = maxX - minX + 1, zh = maxY - minY + 1;
                    var zoom = new byte[zw * zh * 3];
                    for (int y = 0; y < zh; y++)
                    {
                        int sy = minY + y;
                        int srow = sy * BuiltMap.W;
                        for (int x = 0; x < zw; x++)
                        {
                            int sx = minX + x;
                            int si = srow + sx;
                            int di = (y * zw + x) * 3;
                            if (map.Land[si] == 0)
                            {
                                zoom[di] = 148; zoom[di + 1] = 169; zoom[di + 2] = 180;
                            }
                            else
                            {
                                int ci = map.CountryMap[si];
                                int sv = map.SubMap[si];
                                bool inPatria = ci > 0 && ci < isP.Length && isP[ci];
                                byte r = inPatria ? cCol[ci, 0] : (byte)160;
                                byte g = inPatria ? cCol[ci, 1] : (byte)165;
                                byte b = inPatria ? cCol[ci, 2] : (byte)168;
                                bool cBorder = (sx > 0 && map.CountryMap[si - 1] != ci && map.Land[si - 1] != 0) ||
                                               (sx + 1 < BuiltMap.W && map.CountryMap[si + 1] != ci && map.Land[si + 1] != 0) ||
                                               (sy > 0 && map.CountryMap[si - BuiltMap.W] != ci && map.Land[si - BuiltMap.W] != 0) ||
                                               (sy + 1 < BuiltMap.H && map.CountryMap[si + BuiltMap.W] != ci && map.Land[si + BuiltMap.W] != 0);
                                bool coast = (sx > 0 && map.Land[si - 1] == 0) || (sx + 1 < BuiltMap.W && map.Land[si + 1] == 0) ||
                                             (sy > 0 && map.Land[si - BuiltMap.W] == 0) || (sy + 1 < BuiltMap.H && map.Land[si + BuiltMap.W] == 0);
                                bool sBorder = inPatria && ((sx > 0 && map.SubMap[si - 1] != sv && map.CountryMap[si - 1] == ci) ||
                                                            (sy > 0 && map.SubMap[si - BuiltMap.W] != sv && map.CountryMap[si - BuiltMap.W] == ci));
                                if (cBorder) { r = 20; g = 20; b = 20; }
                                else if (coast) { r = (byte)(r * 0.55); g = (byte)(g * 0.55); b = (byte)(b * 0.55); }
                                else if (map.Rivers[si] < 200) { r = 75; g = 135; b = 185; }
                                else if (sBorder) { r = (byte)(r * 0.78); g = (byte)(g * 0.78); b = (byte)(b * 0.78); }
                                zoom[di] = r; zoom[di + 1] = g; zoom[di + 2] = b;
                            }
                        }
                    }
                    BmpDdsTga.WritePngRgb(Path.Combine(dir, "preview_patria_1936.png"), zw, zh, zoom);
                    Console.WriteLine("  Wrote preview_patria_1936.png ({0}x{1}, crop x={2}..{3} y={4}..{5})", zw, zh, minX, maxX, minY, maxY);
                }
            }
        }

        static int Clamp(int v, int lo, int hi) { return v < lo ? lo : (v > hi ? hi : v); }
        static double ClampD(double v, double lo, double hi) { return v < lo ? lo : (v > hi ? hi : v); }
    }
}
