using System.Text.Json.Nodes;
var text = File.ReadAllText(Args[0]).Replace("\r\n", "\n").TrimEnd();
var parts = text.Split("\n\n{");
var objs = new List<JsonObject>();
for (int i = 0; i < parts.Length; i++) objs.Add(JsonNode.Parse(i == 0 ? parts[i] : "{" + parts[i]).AsObject());
var byId = objs.ToDictionary(o => (string)o["m_ObjectId"]);
int bad = 0;
void Walk(JsonNode n, string path) {
  if (n is JsonObject o) { foreach (var kv in o) { if (kv.Key == "m_Id" && kv.Value is JsonValue v && v.TryGetValue<string>(out var s) && s != "" && !byId.ContainsKey(s)) { Console.WriteLine("missing " + s + " at " + path); bad++; } Walk(kv.Value, path + "." + kv.Key); } }
  else if (n is JsonArray a) foreach (var x in a) Walk(x, path);
}
foreach (var o in objs) Walk(o, (string)o["m_Type"]);
foreach (var e in objs[0]["m_Edges"].AsArray()) {
  foreach (var side in new[]{"m_OutputSlot","m_InputSlot"}) {
    var node = byId[(string)e[side]["m_Node"]["m_Id"]]; int sid = (int)e[side]["m_SlotId"];
    var slot = node["m_Slots"].AsArray().Select(r => byId[(string)r["m_Id"]]).FirstOrDefault(s => (int)s["m_Id"] == sid);
    if (slot == null) { Console.WriteLine($"edge bad slot {node["m_Name"]} {sid}"); bad++; }
    else if ((int)slot["m_SlotType"] != (side=="m_OutputSlot"?1:0)) { Console.WriteLine($"edge dir {node["m_Name"]} {sid}"); bad++; }
  }
}
var used = new HashSet<string>(); 
Console.WriteLine($"objs {objs.Count}, problems {bad}");
