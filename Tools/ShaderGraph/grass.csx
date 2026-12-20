#load "GraphBuilder.csx"
using System.Text.Json.Nodes;
// Grass.shadergraph: HDRP Lit, Colored Translucent, Double Sided Mirror, vitr ve vertexu.
var root = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(GetScriptPath()), "../../Assets/Materials")) + "/";
static string GetScriptPath([System.Runtime.CompilerServices.CallerFilePath] string path = null) => path;
var g = new GraphBuilder(root + "Fruit.shadergraph");
const string src = "Assets/Materials/Grass.hlsl";

// nastaveni targetu
g.Data(".HDLitData")["m_MaterialTypeMask"] = 64; // ColoredTranslucent
var sys = g.Data(".SystemData");
sys["m_DoubleSidedMode"] = 3; // MirroredNormals
sys["m_MaterialNeedsUpdateHash"] = 0;
g.Graph["m_Path"] = "Shader Graphs";

g.RemoveBlock("SurfaceDescription.Metallic");
g.RemoveBlock("SurfaceDescription.NormalTS");
g.RemoveBlock("SurfaceDescription.BentNormal");
var tint = GraphBuilder.Slot(3, 0, "Transmission Tint", 0, "TransmissionTint", "UnityEditor.ShaderGraph.ColorRGBMaterialSlot");
tint["m_StageCapability"] = 2;
tint["m_Value"] = GraphBuilder.Vec(3, 1, 1, 1);
tint["m_DefaultValue"] = GraphBuilder.Vec(3, 1, 1, 1);
tint["m_ColorMode"] = 0;
tint["m_DefaultColor"] = new JsonObject { ["r"] = 1.0, ["g"] = 1.0, ["b"] = 1.0, ["a"] = 1.0 };
g.AddFragmentBlock("SurfaceDescription.TransmissionTint", tint);

// ---- vertex: vitr ----
double vx = -700, vy = -300;
var pos = g.Position(vx - 300, vy);
var nrm = g.NormalVector(vx - 300, vy + 60);
var tan = g.TangentVector(vx - 300, vy + 120);
var uv0v = g.UV(0, vx - 300, vy + 180);
var uv1v = g.UV(1, vx - 300, vy + 240);
var time = g.Time(vx - 300, vy + 300);
var windStrength = g.Float("WindStrength", 1.0, vx - 300, vy + 460, 0, 2);
var flutterFreq = g.Float("FlutterFreq", 1.5, vx - 300, vy + 500, 0, 6);

var wind = g.CustomFunction("GrassWind", src, vx, vy,
    new[] { ("PositionOS", 3), ("NormalOS", 3), ("TangentOS", 3), ("UV0", 2), ("UV1", 4), ("Time", 1),
            ("WindStrength", 1), ("FlutterFreq", 1) },
    new[] { ("Position", 3), ("Normal", 3), ("Tangent", 3) });
g.Connect(pos, "Out", wind, "PositionOS");
g.Connect(nrm, "Out", wind, "NormalOS");
g.Connect(tan, "Out", wind, "TangentOS");
g.Connect(uv0v, "Out", wind, "UV0");
g.Connect(uv1v, "Out", wind, "UV1");
g.Connect(time, "Time", wind, "Time");
g.Connect(windStrength, "Out", wind, "WindStrength");
g.Connect(flutterFreq, "Out", wind, "FlutterFreq");
g.ConnectToBlock(wind, "Position", "VertexDescription.Position");
g.ConnectToBlock(wind, "Normal", "VertexDescription.Normal");
g.ConnectToBlock(wind, "Tangent", "VertexDescription.Tangent");

// ---- fragment: barva ----
double fx = -700, fy = 400;
var uv0f = g.UV(0, fx - 300, fy);
var uv1f = g.UV(1, fx - 300, fy + 60);
var patternOffset = g.Vector3("PatternOffset", fx - 300, fy + 120);
var color = g.Color("Color", 0.16, 0.30, 0.10, fx - 300, fy + 160);
var color2 = g.Color("Color2", 0.30, 0.34, 0.08, fx - 300, fy + 200);
var colorVar = g.Float("ColorVariation", 0.7, fx - 300, fy + 240, 0, 1);
var tipColor = g.Color("TipColor", 0.55, 0.22, 0.30, fx - 300, fy + 280);
var tipStart = g.Float("TipStart", 0.6, fx - 300, fy + 320, 0, 1);
var rootDark = g.Float("RootDark", 0.5, fx - 300, fy + 360, 0, 1);
var midrib = g.Float("MidribStrength", 0.4, fx - 300, fy + 400, 0, 1);
var transColor = g.Color("TransmissionColor", 0.75, 0.9, 0.35, fx - 300, fy + 440);
var transmission = g.Float("Transmission", 0.7, fx - 300, fy + 480, 0, 1);
var smooth = g.Float("BladeSmoothness", 0.35, fx - 300, fy + 520, 0, 1);

var grass = g.CustomFunction("Grass", src, fx, fy,
    new[] { ("UV0", 2), ("UV1", 4), ("PatternOffset", 3), ("Color", 3), ("Color2", 3), ("ColorVariation", 1),
            ("TipColor", 3), ("TipStart", 1), ("RootDark", 1), ("MidribStrength", 1),
            ("TransmissionColor", 3), ("Transmission", 1), ("SmoothnessIn", 1) },
    new[] { ("Albedo", 3), ("Smoothness", 1), ("TransmissionTint", 3), ("Occlusion", 1) });
g.Connect(uv0f, "Out", grass, "UV0");
g.Connect(uv1f, "Out", grass, "UV1");
g.Connect(patternOffset, "Out", grass, "PatternOffset");
g.Connect(color, "Out", grass, "Color");
g.Connect(color2, "Out", grass, "Color2");
g.Connect(colorVar, "Out", grass, "ColorVariation");
g.Connect(tipColor, "Out", grass, "TipColor");
g.Connect(tipStart, "Out", grass, "TipStart");
g.Connect(rootDark, "Out", grass, "RootDark");
g.Connect(midrib, "Out", grass, "MidribStrength");
g.Connect(transColor, "Out", grass, "TransmissionColor");
g.Connect(transmission, "Out", grass, "Transmission");
g.Connect(smooth, "Out", grass, "SmoothnessIn");
g.ConnectToBlock(grass, "Albedo", "SurfaceDescription.BaseColor");
g.ConnectToBlock(grass, "Smoothness", "SurfaceDescription.Smoothness");
g.ConnectToBlock(grass, "TransmissionTint", "SurfaceDescription.TransmissionTint");
g.ConnectToBlock(grass, "Occlusion", "SurfaceDescription.Occlusion");

g.Save(root + "Grass.shadergraph");
Console.WriteLine("ok: " + g.Objs.Count + " objects");
