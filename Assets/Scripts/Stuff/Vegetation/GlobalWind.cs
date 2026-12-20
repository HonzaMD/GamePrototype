using UnityEngine;

namespace Assets.Scripts.Stuff.Vegetation
{
    // Globalni vitr pro vegetacni shadery (Wind.hlsl). Poryvy a trepetani pocita shader z casu,
    // tady se nastavuji jen parametry - zadna prace za snimek.
    [ExecuteAlways]
    public class GlobalWind : MonoBehaviour
    {
        private static readonly int WindDirectionId = Shader.PropertyToID("_WindDirection");
        private static readonly int WindGustId = Shader.PropertyToID("_WindGust");

        [Tooltip("Smer, kam vitr fouka, ve stupnich od +x k +z (0 = doprava, 90 = od kamery)")]
        public float Direction = 0f;
        [Tooltip("Vychyleni spicky v pomeru k delce (~0.1 vanek, ~0.5 silny vitr)")]
        [Range(0, 1)] public float Strength = 0.15f;
        [Tooltip("Rychlost postupu poryvu [m/s]")]
        public float GustSpeed = 3f;
        [Tooltip("Velikost poryvu [m]")]
        public float GustSize = 4f;
        [Tooltip("Podil sily, ktery delaji poryvy (0 = staly vitr, 1 = jen poryvy)")]
        [Range(0, 1)] public float GustAmount = 0.6f;
        [Tooltip("Sila trepetani v pomeru k sile vetru")]
        [Range(0, 2)] public float Flutter = 0.3f;

        private void OnEnable() => Apply();

        private void OnValidate() => Apply();

        public void Set(float direction, float strength)
        {
            Direction = direction;
            Strength = strength;
            Apply();
        }

        private void Apply()
        {
            float a = Direction * Mathf.Deg2Rad;
            Shader.SetGlobalVector(WindDirectionId, new Vector4(Mathf.Cos(a), 0f, Mathf.Sin(a), Strength));
            Shader.SetGlobalVector(WindGustId, new Vector4(GustSpeed, GustSize, GustAmount, Flutter));
        }
    }
}
