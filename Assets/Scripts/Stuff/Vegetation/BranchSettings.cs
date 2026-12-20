using System;
using UnityEngine;

namespace Assets.Scripts.Stuff.Vegetation
{
    // Parametry vetvicky s listy. Z jednoho assetu se pri prvnim pouziti vygeneruje VariantCount meshu
    // (seed = Seed + index), instance si z nich vybere nahodne. Meshe jsou sdilene, nikam se neukladaji.
    // Vetev roste z pivotu po +y; cela (vcetne listu) se vejde do kapsle Radius x Length.
    [CreateAssetMenu(fileName = "BranchSettings", menuName = "Vegetation/Branch Settings")]
    public class BranchSettings : ScriptableObject
    {
        [Header("Varianty")]
        public int Seed = 1;
        [Min(1)] public int VariantCount = 8;

        [Header("Obal")]
        [Tooltip("Delka vetve vcetne koncoveho listu = vyska kapsle kolideru")]
        public Vector2 Length = new(0.6f, 0.8f);
        [Tooltip("Polomer kapsle kolideru, listy se do ni vejdou (vetsi se zmensi)")]
        public float Radius = 0.11f;

        [Header("Stonek")]
        [Tooltip("Pocet rovnych useku stonku (vcetne obou mezi)")]
        public Vector2Int StemSegments = new(3, 5);
        [Tooltip("Zlom mezi useky [stupne], smer nahodny")]
        public Vector2 KinkAngle = new(3f, 8f);
        [Tooltip("Polomer stonku u korene (x) a na spicce (y)")]
        public Vector2 StemRadius = new(0.005f, 0.0018f);
        [Min(3)] public int StemSides = 6;
        [Tooltip("Kolikrat se kazdy usek rozdeli (plynulejsi ohyb ve vetru)")]
        [Min(1)] public int StemSubdiv = 2;

        [Header("Rozmisteni listu")]
        [Tooltip("Pocet bocnich listu (vcetne obou mezi), navic je jeden koncovy")]
        public Vector2Int LeafCount = new(10, 14);
        [Tooltip("Odkud (podil delky stonku) rostou listy")]
        [Range(0, 1)] public float LeafStart = 0.25f;
        [Tooltip("Posledni bocni list (podil delky stonku)")]
        [Range(0, 1)] public float LeafEnd = 0.93f;
        [Tooltip("< 1 = listy smerem ke spicce husteji")]
        [Range(0.2f, 2f)] public float LeafDensity = 0.75f;
        [Tooltip("Uhel mezi sousednimi listy kolem stonku [stupne]")]
        public float Phyllotaxis = 137.5f;
        [Tooltip("Nahodna odchylka uhlu kolem stonku [stupne]")]
        public float PhyllotaxisJitter = 12f;
        [Tooltip("Odklon listu od stonku smerem ke spicce [stupne]")]
        public Vector2 LeafAngle = new(30f, 50f);

        [Header("List")]
        [Tooltip("Delka listu vcetne rapiku u korene vetve")]
        public Vector2 LeafLength = new(0.10f, 0.14f);
        [Tooltip("Velikost listu u spicky (a koncoveho listu) proti listum u korene")]
        [Range(0.1f, 1f)] public float TipLeafScale = 0.6f;
        [Tooltip("Nahodna odchylka velikosti listu")]
        [Range(0, 0.5f)] public float LeafSizeJitter = 0.1f;
        [Tooltip("Delka rapiku (podil delky listu)")]
        [Range(0, 0.5f)] public float Petiole = 0.12f;
        [Tooltip("Nejvetsi sirka cepele (podil delky listu)")]
        [Range(0.05f, 1f)] public float LeafWidth = 0.38f;
        [Tooltip("Kde je cepel nejsirsi (0 = u rapiku, 1 = na spicce)")]
        [Range(0.2f, 0.8f)] public float WidestAt = 0.62f;
        [Tooltip("Pocet vln okraje na cepel")]
        public float EdgeWaves = 2.5f;
        [Tooltip("Velikost vln okraje (podil sirky)")]
        [Range(0, 0.3f)] public float EdgeWaveAmp = 0.08f;
        [Tooltip("Hloubka zlabku - okraje zvednute k lici (podil sirky)")]
        [Range(0, 1)] public float Channel = 0.25f;
        [Tooltip("Prohnuti cele cepele dolu [stupne na delku]")]
        public Vector2 Arch = new(5f, 20f);
        [Tooltip("Stoceni spicky dozadu [stupne]")]
        public Vector2 TipCurl = new(25f, 60f);
        [Tooltip("Nahodne natoceni listu kolem jeho osy [stupne]")]
        public float LeafTwist = 20f;
        [Min(2)] public int LeafSegments = 10;

        [Tooltip("Rezerva bounding boxu pro vychyleni vetrem (podil delky)")]
        [Range(0, 1)] public float WindBoundsMargin = 0.3f;

        [NonSerialized] private Mesh[] variants;
        [NonSerialized] private float[] lengths;
        [NonSerialized] private bool stale;

        public static event Action<BranchSettings> Changed;

        public int VariantsNum => Mathf.Max(1, VariantCount);

        public Mesh GetVariant(int index, out float length)
        {
            if (variants == null || stale)
                CreateVariants();
            index %= variants.Length;
            length = lengths[index];
            return variants[index];
        }

        private void CreateVariants()
        {
            DestroyVariants();
            stale = false;
            variants = new Mesh[VariantsNum];
            lengths = new float[VariantsNum];
            for (int i = 0; i < variants.Length; i++)
            {
                var m = BranchMeshGenerator.Generate(this, Seed * 7919 + i, out lengths[i]);
                m.name = $"{name} #{i}";
                m.hideFlags = HideFlags.DontSave;
                variants[i] = m;
            }
        }

        private void DestroyVariants()
        {
            if (variants != null)
            {
                foreach (var m in variants)
                {
                    if (m == null)
                        continue;
                    if (Application.isPlaying)
                        Destroy(m);
                    else
                        DestroyImmediate(m);
                }
            }
            variants = null;
            lengths = null;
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
