using System;
using UnityEngine;

namespace Assets.Scripts.Stuff.Vegetation
{
    // Parametry trsu travy. Z jednoho assetu se pri prvnim pouziti vygeneruje VariantCount meshu
    // (seed = Seed + index), instance si z nich vybere nahodne. Meshe jsou sdilene, nikam se neukladaji.
    [CreateAssetMenu(fileName = "GrassSettings", menuName = "Vegetation/Grass Settings")]
    public class GrassSettings : ScriptableObject
    {
        [Header("Varianty")]
        public int Seed = 1;
        [Min(1)] public int VariantCount = 8;

        [Header("Rozmisteni")]
        [Tooltip("Velikost obdelniku, ze ktereho stebla rostou (x, z), stred v pivotu")]
        public Vector2 Footprint = new(0.5f, 0.5f);
        [Tooltip("Pocet stebel podel x (do sirky obrazovky)")]
        [Min(1)] public int CountX = 9;
        [Tooltip("Pocet stebel podel z (do hloubky)")]
        [Min(1)] public int CountZ = 3;
        [Tooltip("Nahodny posun stebla v ramci sve bunky mrizky (0 = pravidelna mrizka, 1 = cela bunka)")]
        [Range(0, 1)] public float Jitter = 0.9f;
        [Tooltip("Pravdepodobnost, ze steblo v bunce chybi")]
        [Range(0, 1)] public float Gaps = 0.1f;

        [Header("Steblo")]
        public Vector2 Height = new(0.25f, 0.45f);
        [Tooltip("Nejvetsi sirka stebla")]
        public Vector2 Width = new(0.015f, 0.03f);
        [Tooltip("Sirka podel stebla (x = 0 koren .. 1 spicka), nasobi Width")]
        public AnimationCurve WidthProfile = new(
            new Keyframe(0f, 0.6f), new Keyframe(0.25f, 1f), new Keyframe(0.8f, 0.6f), new Keyframe(1f, 0f));
        [Min(1)] public int Segments = 4;

        [Header("Tvar")]
        [Tooltip("Naklon stebla od svisle u korene [stupne]")]
        public Vector2 Lean = new(2f, 20f);
        [Tooltip("Jak moc se steblo smerem ke spicce ohyba dal (stupne na celou delku)")]
        public Vector2 Curvature = new(5f, 45f);
        [Tooltip("Stebla u okraje se vic naklani ven (0 = nahodny smer naklonu, 1 = vzdy ven od stredu)")]
        [Range(0, 1)] public float LeanOutwards = 0.6f;
        [Tooltip("Natoceni plochy stebla k ose z (ke kamere). 0 = nahodne, 1 = vsechna stebla celem ke kamere")]
        [Range(0, 1)] public float FacingCamera = 0.5f;
        [Tooltip("Zakriveni normal napric steblem - steblo pusobi oble")]
        [Range(0, 1)] public float Roundness = 0.4f;

        [Tooltip("Rezerva bounding boxu pro vychyleni vetrem (podil vysky)")]
        [Range(0, 1)] public float WindBoundsMargin = 0.5f;

        // Utrzena varianta i ma stejna stebla (vyska, sirka, barva) jako rostouci varianta i,
        // jen sestehovana do svazku. Lean, Curvature a LeanOutwards se pro ni nepouzivaji.
        [Header("Utrzena trava")]
        [Tooltip("Polomer svazku (odpovida kolideru utrzene travy)")]
        public float CutOffRadius = 0.08f;
        [Tooltip("Jak daleko od stredu jsou koreny (podil CutOffRadius)")]
        [Range(0, 1)] public float CutOffRootSpread = 0.6f;
        [Tooltip("Ohyb u korene [stupne]")]
        public Vector2 CutOffRootBend = new(3f, 12f);
        [Tooltip("Ohyb u spicky [stupne]")]
        public Vector2 CutOffTipBend = new(5f, 25f);
        [Tooltip("Ohyby miri spis pres stred svazku (0 = nahodny smer, 1 = vzdy ke stredu)")]
        [Range(0, 1)] public float CutOffBendInwards = 0.5f;
        [Tooltip("Kolik smi steblo vybocit z CutOffRadius (1 = vubec); vetsi vychyleni se zmensi")]
        [Range(1, 2)] public float CutOffRadiusTolerance = 1.15f;
        [Min(1)] public int CutOffSegments = 6;

        [NonSerialized] private Mesh[] variants;
        [NonSerialized] private Mesh[] cutOffVariants;
        [NonSerialized] private bool stale;

        public static event Action<GrassSettings> Changed;

        public int VariantsNum => Mathf.Max(1, VariantCount);

        public Mesh GetVariant(int index, bool cutOff = false)
        {
            if (variants == null || stale)
                CreateVariants();
            var arr = cutOff ? cutOffVariants : variants;
            return arr[index % arr.Length];
        }

        private void CreateVariants()
        {
            DestroyVariants();
            stale = false;
            variants = new Mesh[VariantsNum];
            cutOffVariants = new Mesh[VariantsNum];
            for (int i = 0; i < variants.Length; i++)
            {
                variants[i] = CreateMesh(i, false);
                cutOffVariants[i] = CreateMesh(i, true);
            }
        }

        private Mesh CreateMesh(int index, bool cutOff)
        {
            var m = GrassMeshGenerator.Generate(this, Seed * 7919 + index, cutOff);
            m.name = cutOff ? $"{name} cut #{index}" : $"{name} #{index}";
            m.hideFlags = HideFlags.DontSave;
            return m;
        }

        private void DestroyVariants()
        {
            DestroyMeshes(variants);
            DestroyMeshes(cutOffVariants);
            variants = null;
            cutOffVariants = null;
        }

        private static void DestroyMeshes(Mesh[] meshes)
        {
            if (meshes == null)
                return;
            foreach (var m in meshes)
            {
                if (m == null)
                    continue;
                if (Application.isPlaying)
                    Destroy(m);
                else
                    DestroyImmediate(m);
            }
        }

        private void OnValidate()
        {
            // OnValidate muze prijit i behem importu - meshe znicime az pri dalsim pouziti
            stale = true;
            Changed?.Invoke(this);
        }

        private void OnDisable() => DestroyVariants();
    }
}
