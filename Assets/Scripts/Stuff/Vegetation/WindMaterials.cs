using System.Collections.Generic;
using UnityEngine;

namespace Assets.Scripts.Stuff.Vegetation
{
    // Varianta materialu bez vetru (_WindStrength = 0) pro odtrzenou vegetaci.
    // Zvlastni material misto MaterialPropertyBlocku - ten by v HDRP rozbil SRP Batcher.
    public static class WindMaterials
    {
        public static readonly int WindStrengthId = Shader.PropertyToID("_WindStrength");

        private static readonly Dictionary<Material, Material> toStatic = new();
        private static readonly Dictionary<Material, Material> toWindy = new();

        public static Material GetStatic(Material windy)
        {
            if (windy == null || toWindy.ContainsKey(windy))
                return windy; // uz je staticky
            if (!toStatic.TryGetValue(windy, out var stat))
            {
                stat = new Material(windy) { name = windy.name + " (static)" };
                stat.SetFloat(WindStrengthId, 0f);
                toStatic[windy] = stat;
                toWindy[stat] = windy;
            }
            return stat;
        }

        public static Material GetWindy(Material material)
            => material != null && toWindy.TryGetValue(material, out var windy) ? windy : material;
    }
}
