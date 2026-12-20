#load "GraphBuilder.csx"
using System.Text.Json.Nodes;
// Branch.shadergraph: HDRP Lit, Colored Translucent, Double Sided Mirror, vitr ve vertexu.
var root = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(GetScriptPath()), "../../Assets/Materials")) + "/";
static string GetScriptPath([System.Runtime.CompilerServices.CallerFilePath] string path = null) => path;
var g = new GraphBuilder(root + "Fruit.shadergraph");
const string src = "Assets/Materials/Branch.hlsl";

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
var uv1v = g.UV(1, vx - 300, vy + 180);
var uv2v = g.UV(2, vx - 300, vy + 240);
var time = g.Time(vx - 300, vy + 300);
var windStrength = g.Float("WindStrength", 1.0, vx - 300, vy + 460, 0, 2);
var stemBend = g.Float("StemBend", 0.4, vx - 300, vy + 500, 0, 2);
var stemFreq = g.Float("StemFreq", 0.8, vx - 300, vy + 540, 0, 6);
var leafFlutter = g.Float("LeafFlutter", 2.0, vx - 300, vy + 580, 0, 6);
var leafFreq = g.Float("LeafFreq", 2.5, vx - 300, vy + 620, 0, 8);

var wind = g.CustomFunction("BranchWind", src, vx, vy,
    new[] { ("PositionOS", 3), ("NormalOS", 3), ("TangentOS", 3), ("UV1", 4), ("UV2", 4), ("Time", 1),
            ("WindStrength", 1), ("StemBend", 1), ("StemFreq", 1), ("LeafFlutter", 1), ("LeafFreq", 1) },
    new[] { ("Position", 3), ("Normal", 3), ("Tangent", 3) });
g.Connect(pos, "Out", wind, "PositionOS");
g.Connect(nrm, "Out", wind, "NormalOS");
g.Connect(tan, "Out", wind, "TangentOS");
g.Connect(uv1v, "Out", wind, "UV1");
g.Connect(uv2v, "Out", wind, "UV2");
g.Connect(time, "Time", wind, "Time");
g.Connect(windStrength, "Out", wind, "WindStrength");
g.Connect(stemBend, "Out", wind, "StemBend");
g.Connect(stemFreq, "Out", wind, "StemFreq");
g.Connect(leafFlutter, "Out", wind, "LeafFlutter");
g.Connect(leafFreq, "Out", wind, "LeafFreq");
g.ConnectToBlock(wind, "Position", "VertexDescription.Position");
g.ConnectToBlock(wind, "Normal", "VertexDescription.Normal");
g.ConnectToBlock(wind, "Tangent", "VertexDescription.Tangent");

// ---- fragment: barva ----
double fx = -700, fy = 500;
var uv0f = g.UV(0, fx - 300, fy);
var uv2f = g.UV(2, fx - 300, fy + 60);
var patternOffset = g.Vector3("PatternOffset", fx - 300, fy + 120);
var color = g.Color("Color", 0.30, 0.10, 0.40, fx - 300, fy + 160);
var color2 = g.Color("Color2", 0.42, 0.08, 0.32, fx - 300, fy + 200);
var colorVar = g.Float("ColorVariation", 0.7, fx - 300, fy + 240, 0, 1);
var edgeColor = g.Color("EdgeColor", 0.72, 0.52, 0.88, fx - 300, fy + 280);
var edgeWidth = g.Float("EdgeWidth", 0.2, fx - 300, fy + 320, 0, 1);
var veinCount = g.Float("VeinCount", 7.0, fx - 300, fy + 360, 0, 20);
var veinStrength = g.Float("VeinStrength", 0.35, fx - 300, fy + 400, 0, 1);
var stemColor = g.Color("StemColor", 0.22, 0.11, 0.16, fx - 300, fy + 440);
var transColor = g.Color("TransmissionColor", 0.85, 0.45, 0.90, fx - 300, fy + 480);
var transmission = g.Float("Transmission", 0.6, fx - 300, fy + 520, 0, 1);
var smooth = g.Float("LeafSmoothness", 0.4, fx - 300, fy + 560, 0, 1);

var branch = g.CustomFunction("Branch", src, fx, fy,
    new[] { ("UV0", 4), ("UV2", 4), ("PatternOffset", 3), ("Color", 3), ("Color2", 3), ("ColorVariation", 1),
            ("EdgeColor", 3), ("EdgeWidth", 1), ("VeinCount", 1), ("VeinStrength", 1), ("StemColor", 3),
            ("TransmissionColor", 3), ("Transmission", 1), ("SmoothnessIn", 1) },
    new[] { ("Albedo", 3), ("Smoothness", 1), ("TransmissionTint", 3), ("Occlusion", 1) });
g.Connect(uv0f, "Out", branch, "UV0");
g.Connect(uv2f, "Out", branch, "UV2");
g.Connect(patternOffset, "Out", branch, "PatternOffset");
g.Connect(color, "Out", branch, "Color");
g.Connect(color2, "Out", branch, "Color2");
g.Connect(colorVar, "Out", branch, "ColorVariation");
g.Connect(edgeColor, "Out", branch, "EdgeColor");
g.Connect(edgeWidth, "Out", branch, "EdgeWidth");
g.Connect(veinCount, "Out", branch, "VeinCount");
g.Connect(veinStrength, "Out", branch, "VeinStrength");
g.Connect(stemColor, "Out", branch, "StemColor");
g.Connect(transColor, "Out", branch, "TransmissionColor");
g.Connect(transmission, "Out", branch, "Transmission");
g.Connect(smooth, "Out", branch, "SmoothnessIn");
g.ConnectToBlock(branch, "Albedo", "SurfaceDescription.BaseColor");
g.ConnectToBlock(branch, "Smoothness", "SurfaceDescription.Smoothness");
g.ConnectToBlock(branch, "TransmissionTint", "SurfaceDescription.TransmissionTint");
g.ConnectToBlock(branch, "Occlusion", "SurfaceDescription.Occlusion");

g.Save(root + "Branch.shadergraph");
Console.WriteLine("ok: " + g.Objs.Count + " objects");
