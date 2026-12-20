using System;
using System.Diagnostics;
using System.IO;

namespace DesiaHoi4Gen
{
    class Program
    {
        static int Main(string[] args)
        {
            try
            {
                var sw = Stopwatch.StartNew();
                string workspace = args.Length > 0 ? args[0] : Directory.GetCurrentDirectory();
                string hoi4Dir = args.Length > 1 ? args[1] : @"C:\Program Files (x86)\Steam\steamapps\common\Hearts of Iron IV";
                string profile = "1980";
                if (args.Length > 2)
                {
                    if (args[2] == "--geo-only") profile = "1936";
                    else if (args[2] == "--profile" && args.Length > 3) profile = args[3];
                }
                bool is1916 = profile == "1916";
                bool is1936 = profile == "1936";
                string modName = is1916 ? "desia_1916" : (is1936 ? "desia_geo" : "desia_1980");
                string modDir = Path.Combine(workspace, "hoi4_mod", modName);
                string modFileOut = Path.Combine(workspace, "hoi4_mod", modName + ".mod");
                string previewDir = Path.Combine(workspace, "hoi4_mod", is1916 ? "previews_1916" : (is1936 ? "previews_geo" : "previews"));

                Console.WriteLine("=== Desia HOI4 Generator (profile={0}) ===", profile.ToUpperInvariant());
                Console.WriteLine("Workspace : " + workspace);
                Console.WriteLine("HOI4 dir  : " + hoi4Dir);
                Console.WriteLine("Output    : " + modDir);

                if (Directory.Exists(modDir)) Directory.Delete(modDir, true);
                Directory.CreateDirectory(modDir);

                var data = new DesiaData();
                GeoData.LoadInitial(workspace, data);
                if (is1936) GeoData.LoadPatria1936(workspace, data);
                else if (is1916) GeoData.LoadPatria1916(workspace, data);
                GeoData.LoadWorldRegions(workspace, data);
                GeoData.LoadPatriaRivers(workspace, data);
                if (is1916) GeoData.LoadPatriaDensity(workspace, data);
                if (!is1936) GeoData.LoadPatriaResources(workspace, data);

                var map = MapBuilder.Build(data, modDir, hoi4Dir, previewDir);
                if (is1916) Patria1916Builder.Build(data, map, modDir, modFileOut, hoi4Dir, previewDir);
                else if (is1936) GeoOnlyBuilder.Build(data, map, modDir, modFileOut, hoi4Dir);
                else ContentBuilder.BuildAll(data, map, modDir, modFileOut, hoi4Dir);

                sw.Stop();
                Console.WriteLine("=== DONE in {0:F1}s ===", sw.Elapsed.TotalSeconds);
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("ERROR: " + ex);
                return 1;
            }
        }
    }
}
