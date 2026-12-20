// Sestavi HDRP Lit .shadergraph: zaklad (target, bloky) z Fruit.shadergraph, zbytek se vygeneruje.
using System.Text.Json;
using System.Text.Json.Nodes;

public class GraphBuilder
{
    public List<JsonObject> Objs = new();
    public Dictionary<string, JsonObject> ById = new();
    public JsonObject Graph;
    public JsonArray Edges => Graph["m_Edges"].AsArray();
    public Dictionary<string, JsonObject> Blocks = new(); // descriptor -> block node
    public JsonObject Category;

    public static string NewId() => Guid.NewGuid().ToString("N");

    public GraphBuilder(string baseFile)
    {
        var text = File.ReadAllText(baseFile).Replace("\r\n", "\n");
        var parts = text.Split("\n\n{");
        var all = new List<JsonObject>();
        for (int i = 0; i < parts.Length; i++)
            all.Add(JsonNode.Parse(i == 0 ? parts[i] : "{" + parts[i]).AsObject());
        var byId = all.ToDictionary(o => (string)o["m_ObjectId"]);

        Graph = all[0];
        // zachovat: target + data, bloky a jejich sloty
        var keep = new HashSet<string>();
        keep.Add((string)Graph["m_ObjectId"]);
        foreach (var t in Graph["m_ActiveTargets"].AsArray())
        {
            var target = byId[(string)t["m_Id"]];
            keep.Add((string)target["m_ObjectId"]);
            keep.Add((string)target["m_ActiveSubTarget"]["m_Id"]);
            foreach (var d in target["m_Datas"].AsArray())
                keep.Add((string)d["m_Id"]);
        }
        foreach (var o in all.Where(o => ((string)o["m_Type"]).EndsWith(".BlockNode")))
        {
            keep.Add((string)o["m_ObjectId"]);
            foreach (var s in o["m_Slots"].AsArray())
                keep.Add((string)s["m_Id"]);
            Blocks[(string)o["m_SerializedDescriptor"]] = o;
        }
        foreach (var o in all.Where(o => keep.Contains((string)o["m_ObjectId"])))
            Add(o);

        Graph["m_Properties"] = new JsonArray();
        Graph["m_Nodes"] = new JsonArray();
        Graph["m_Edges"] = new JsonArray();
        foreach (var b in Blocks.Values)
            Graph["m_Nodes"].AsArray().Add(Ref(b));

        Category = new JsonObject
        {
            ["m_SGVersion"] = 0,
            ["m_Type"] = "UnityEditor.ShaderGraph.CategoryData",
            ["m_ObjectId"] = NewId(),
            ["m_Name"] = "",
            ["m_ChildObjectList"] = new JsonArray(),
        };
        Add(Category);
        Graph["m_CategoryData"] = new JsonArray(Ref(Category));
    }

    public void Add(JsonObject o)
    {
        Objs.Add(o);
        ById[(string)o["m_ObjectId"]] = o;
    }

    public void Remove(JsonObject o)
    {
        Objs.Remove(o);
        ById.Remove((string)o["m_ObjectId"]);
    }

    public static JsonObject Ref(JsonObject o) => new JsonObject { ["m_Id"] = (string)o["m_ObjectId"] };

    public JsonObject Data(string typeSuffix) => Objs.First(o => ((string)o["m_Type"]).EndsWith(typeSuffix));

    // ---- bloky ----
    public void RemoveBlock(string descriptor)
    {
        if (!Blocks.TryGetValue(descriptor, out var b))
            return;
        foreach (var s in b["m_Slots"].AsArray())
            Remove(ById[(string)s["m_Id"]]);
        Remove(b);
        Blocks.Remove(descriptor);
        RemoveRef(Graph["m_Nodes"].AsArray(), b);
        RemoveRef(Graph["m_VertexContext"]["m_Blocks"].AsArray(), b);
        RemoveRef(Graph["m_FragmentContext"]["m_Blocks"].AsArray(), b);
    }

    private static void RemoveRef(JsonArray arr, JsonObject o)
    {
        var id = (string)o["m_ObjectId"];
        for (int i = arr.Count - 1; i >= 0; i--)
            if ((string)arr[i]["m_Id"] == id)
                arr.RemoveAt(i);
    }

    // novy fragment blok s jednim slotem (slot = hotovy objekt slotu)
    public JsonObject AddFragmentBlock(string descriptor, JsonObject slot)
    {
        var b = NodeBase("UnityEditor.ShaderGraph.BlockNode", 0, descriptor, 0, 0, 200, 41);
        b["m_Slots"] = new JsonArray(Ref(slot));
        b["m_SerializedDescriptor"] = descriptor;
        Add(slot);
        Add(b);
        Blocks[descriptor] = b;
        Graph["m_Nodes"].AsArray().Add(Ref(b));
        Graph["m_FragmentContext"]["m_Blocks"].AsArray().Add(Ref(b));
        return b;
    }

    // ---- sloty ----
    public static JsonNode Vec(int n, params double[] v)
    {
        var o = new JsonObject();
        string[] k = { "x", "y", "z", "w" };
        for (int i = 0; i < n; i++)
            o[k[i]] = i < v.Length ? v[i] : 0.0;
        return o;
    }

    // dim: 1..4; slotType 0 = vstup, 1 = vystup
    public static JsonObject Slot(int dim, int id, string name, int slotType, string outName = null, string typeOverride = null)
    {
        string type = typeOverride ?? dim switch
        {
            1 => "UnityEditor.ShaderGraph.Vector1MaterialSlot",
            2 => "UnityEditor.ShaderGraph.Vector2MaterialSlot",
            3 => "UnityEditor.ShaderGraph.Vector3MaterialSlot",
            _ => "UnityEditor.ShaderGraph.Vector4MaterialSlot",
        };
        var s = new JsonObject
        {
            ["m_SGVersion"] = 0,
            ["m_Type"] = type,
            ["m_ObjectId"] = NewId(),
            ["m_Id"] = id,
            ["m_DisplayName"] = name,
            ["m_SlotType"] = slotType,
            ["m_Hidden"] = false,
            ["m_ShaderOutputName"] = outName ?? name,
            ["m_StageCapability"] = 3,
        };
        if (dim == 1)
        {
            s["m_Value"] = 0.0;
            s["m_DefaultValue"] = 0.0;
        }
        else
        {
            s["m_Value"] = Vec(dim);
            s["m_DefaultValue"] = Vec(dim);
        }
        s["m_Labels"] = new JsonArray();
        return s;
    }

    // ---- uzly ----
    public static JsonObject NodeBase(string type, int sgVersion, string name, double x, double y, double w = 208, double h = 300)
    {
        return new JsonObject
        {
            ["m_SGVersion"] = sgVersion,
            ["m_Type"] = type,
            ["m_ObjectId"] = NewId(),
            ["m_Group"] = new JsonObject { ["m_Id"] = "" },
            ["m_Name"] = name,
            ["m_DrawState"] = new JsonObject
            {
                ["m_Expanded"] = true,
                ["m_Position"] = new JsonObject
                {
                    ["serializedVersion"] = "2",
                    ["x"] = x,
                    ["y"] = y,
                    ["width"] = w,
                    ["height"] = h,
                },
            },
            ["m_Slots"] = new JsonArray(),
            ["synonyms"] = new JsonArray(),
            ["m_Precision"] = 0,
            ["m_PreviewExpanded"] = false,
            ["m_DismissedVersion"] = 0,
            ["m_PreviewMode"] = 0,
            ["m_CustomColors"] = new JsonObject { ["m_SerializableColors"] = new JsonArray() },
        };
    }

    public JsonObject AddNode(JsonObject node, params JsonObject[] slots)
    {
        foreach (var s in slots)
        {
            Add(s);
            node["m_Slots"].AsArray().Add(Ref(s));
        }
        Add(node);
        Graph["m_Nodes"].AsArray().Add(Ref(node));
        return node;
    }

    // vystupni slot uzlu podle m_Id slotu
    public JsonObject SlotOf(JsonObject node, int slotId)
        => node["m_Slots"].AsArray().Select(r => ById[(string)r["m_Id"]]).First(s => (int)s["m_Id"] == slotId);

    public JsonObject SlotOf(JsonObject node, string name)
        => node["m_Slots"].AsArray().Select(r => ById[(string)r["m_Id"]]).First(s => (string)s["m_ShaderOutputName"] == name || (string)s["m_DisplayName"] == name);

    public void Connect(JsonObject fromNode, int fromSlot, JsonObject toNode, int toSlot)
    {
        Edges.Add(new JsonObject
        {
            ["m_OutputSlot"] = new JsonObject { ["m_Node"] = Ref(fromNode), ["m_SlotId"] = fromSlot },
            ["m_InputSlot"] = new JsonObject { ["m_Node"] = Ref(toNode), ["m_SlotId"] = toSlot },
        });
    }

    public void Connect(JsonObject fromNode, string fromSlot, JsonObject toNode, string toSlot)
        => Connect(fromNode, (int)SlotOf(fromNode, fromSlot)["m_Id"], toNode, (int)SlotOf(toNode, toSlot)["m_Id"]);

    public void ConnectToBlock(JsonObject fromNode, string fromSlot, string descriptor)
        => Connect(fromNode, (int)SlotOf(fromNode, fromSlot)["m_Id"], Blocks[descriptor], 0);

    public JsonObject Position(double x, double y)
    {
        var n = NodeBase("UnityEditor.ShaderGraph.PositionNode", 1, "Position", x, y);
        n["synonyms"] = new JsonArray("location");
        n["m_Precision"] = 1;
        n["m_PreviewMode"] = 2;
        n["m_Space"] = 0;
        n["m_PositionSource"] = 0;
        return AddNode(n, Slot(3, 0, "Out", 1));
    }

    public JsonObject NormalVector(double x, double y)
    {
        var n = NodeBase("UnityEditor.ShaderGraph.NormalVectorNode", 0, "Normal Vector", x, y);
        n["synonyms"] = new JsonArray("surface direction");
        n["m_PreviewMode"] = 2;
        n["m_Space"] = 0;
        return AddNode(n, Slot(3, 0, "Out", 1));
    }

    public JsonObject TangentVector(double x, double y)
    {
        var n = NodeBase("UnityEditor.ShaderGraph.TangentVectorNode", 0, "Tangent Vector", x, y);
        n["m_PreviewMode"] = 2;
        n["m_Space"] = 0;
        var s = Slot(3, 0, "Out", 1);
        s["m_Labels"] = new JsonArray("X", "Y", "Z");
        return AddNode(n, s);
    }

    public JsonObject UV(int channel, double x, double y)
    {
        var n = NodeBase("UnityEditor.ShaderGraph.UVNode", 0, "UV", x, y);
        n["synonyms"] = new JsonArray("texcoords", "coords", "coordinates");
        n["m_OutputChannel"] = channel;
        return AddNode(n, Slot(4, 0, "Out", 1));
    }

    public JsonObject Time(double x, double y)
    {
        var n = NodeBase("UnityEditor.ShaderGraph.TimeNode", 0, "Time", x, y);
        return AddNode(n,
            Slot(1, 0, "Time", 1), Slot(1, 1, "Sine Time", 1), Slot(1, 2, "Cosine Time", 1),
            Slot(1, 3, "Delta Time", 1), Slot(1, 4, "Smooth Delta", 1));
    }

    // inputs/outputs: (jmeno, dimenze)
    public JsonObject CustomFunction(string function, string source, double x, double y,
        (string name, int dim)[] inputs, (string name, int dim)[] outputs)
    {
        var n = NodeBase("UnityEditor.ShaderGraph.CustomFunctionNode", 1, function + " (Custom Function)", x, y, 260, 40 + 22 * (inputs.Length + outputs.Length));
        n["synonyms"] = new JsonArray("code", "HLSL");
        n["m_PreviewExpanded"] = false;
        n["m_SourceType"] = 0;
        n["m_FunctionName"] = function;
        n["m_FunctionSource"] = source;
        n["m_FunctionSourceUsePragmas"] = true;
        n["m_FunctionBody"] = "Enter function body here...";
        var slots = new List<JsonObject>();
        int id = 0;
        foreach (var (name, dim) in inputs)
            slots.Add(Slot(dim, id++, name, 0));
        foreach (var (name, dim) in outputs)
            slots.Add(Slot(dim, id++, name, 1));
        return AddNode(n, slots.ToArray());
    }

    // ---- properties ----
    private JsonObject PropertyBase(string type, int sgVersion, string name)
    {
        var p = new JsonObject
        {
            ["m_SGVersion"] = sgVersion,
            ["m_Type"] = type,
            ["m_ObjectId"] = NewId(),
            ["m_Guid"] = new JsonObject { ["m_GuidSerialized"] = Guid.NewGuid().ToString() },
            ["m_Name"] = name,
            ["m_DefaultRefNameVersion"] = 1,
            ["m_RefNameGeneratedByDisplayName"] = name,
            ["m_DefaultReferenceName"] = "_" + name,
            ["m_OverrideReferenceName"] = "",
            ["m_GeneratePropertyBlock"] = true,
            ["m_UseCustomSlotLabel"] = false,
            ["m_CustomSlotLabel"] = "",
            ["m_DismissedVersion"] = 0,
            ["m_Precision"] = 0,
            ["overrideHLSLDeclaration"] = false,
            ["hlslDeclarationOverride"] = 0,
            ["m_Hidden"] = false,
        };
        return p;
    }

    private void RegisterProperty(JsonObject p)
    {
        Add(p);
        Graph["m_Properties"].AsArray().Add(Ref(p));
        Category["m_ChildObjectList"].AsArray().Add(Ref(p));
    }

    // vlozi uzel property a vrati ho (vystupni slot m_Id = 0)
    private JsonObject PropertyNode(JsonObject p, int dim, double x, double y)
    {
        var n = NodeBase("UnityEditor.ShaderGraph.PropertyNode", 0, "Property", x, y, 150, 34);
        n["m_Property"] = Ref(p);
        var s = Slot(dim, 0, (string)p["m_Name"], 1, "Out");
        return AddNode(n, s);
    }

    public JsonObject Float(string name, double value, double x, double y, double? min = null, double? max = null)
    {
        var p = PropertyBase("UnityEditor.ShaderGraph.Internal.Vector1ShaderProperty", 1, name);
        p["m_Value"] = value;
        p["m_FloatType"] = min.HasValue ? 1 : 0;
        p["m_RangeValues"] = new JsonObject { ["x"] = min ?? 0.0, ["y"] = max ?? 1.0 };
        RegisterProperty(p);
        return PropertyNode(p, 1, x, y);
    }

    public JsonObject Color(string name, double r, double g, double b, double x, double y, bool hdr = false)
    {
        var p = PropertyBase("UnityEditor.ShaderGraph.Internal.ColorShaderProperty", 3, name);
        p["m_Value"] = new JsonObject { ["r"] = r, ["g"] = g, ["b"] = b, ["a"] = 1.0 };
        p["isMainColor"] = name == "Color";
        p["m_ColorMode"] = hdr ? 1 : 0;
        RegisterProperty(p);
        return PropertyNode(p, 4, x, y);
    }

    public JsonObject Vector3(string name, double x, double y)
    {
        var p = PropertyBase("UnityEditor.ShaderGraph.Internal.Vector3ShaderProperty", 1, name);
        p["m_Value"] = Vec(4);
        RegisterProperty(p);
        return PropertyNode(p, 3, x, y);
    }

    // ---- zapis ----
    public void Save(string file)
    {
        var opts = new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        var sb = new System.Text.StringBuilder();
        // GraphData prvni, pak ostatni podle ObjectId (jako Unity)
        var rest = Objs.Where(o => o != Graph).OrderBy(o => (string)o["m_ObjectId"], StringComparer.Ordinal);
        sb.Append(Graph.ToJsonString(opts).Replace("  ", "    "));
        foreach (var o in rest)
        {
            sb.Append("\n\n");
            sb.Append(o.ToJsonString(opts).Replace("  ", "    "));
        }
        sb.Append("\n\n");
        File.WriteAllText(file, sb.ToString().Replace("\n", "\r\n"));
    }
}
