using UnityEngine;

namespace Assets.Scripts.Stuff.Vegetation
{
    // Grafika vetvicky s listy: pri vzniku si vybere jednu ze sdilenych variant meshe z BranchSettings.
    // Objekty jsou v poolu - varianta se vybira jen v Awake a pri navratu z poolu zustava.
    // V editoru (mimo Play) se mesh generuje taky, aby byl videt nahled.
    //
    // Collider (volitelny): kapsle se v Play nastavi na delku varianty. Musi byt ve stejnem
    // prostoru jako mesh (na stejnem objektu, nebo na rodici s timto objektem v identite).
    // Po upadnuti vetve StopWind().
    [ExecuteAlways]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public class BranchVisual : MonoBehaviour
    {
        public BranchSettings Settings;
        [Tooltip("-1 = nahodna varianta, jinak index varianty")]
        public int Variant = -1;
        [Tooltip("Kapsle, ktera se nastavi na delku varianty (smi byt prazdne)")]
        public CapsuleCollider Collider;

        private MeshFilter meshFilter;
        private MeshRenderer meshRenderer;

        public int CurrentVariant { get; private set; }
        public float Length { get; private set; }

        private void Awake()
        {
            meshFilter = GetComponent<MeshFilter>();
            meshRenderer = GetComponent<MeshRenderer>();
            if (!Application.isPlaying)
                return;
            SetVariant(Variant >= 0 ? Variant : Random.Range(0, int.MaxValue));
        }

        public void SetVariant(int variant)
        {
            if (Settings == null)
                return;
            CurrentVariant = variant % Settings.VariantsNum;
            meshFilter.sharedMesh = Settings.GetVariant(CurrentVariant, out float length);
            Length = length;
            if (Collider != null && Application.isPlaying)
            {
                Collider.direction = 1;
                Collider.radius = Settings.Radius;
                Collider.height = length;
                Collider.center = new Vector3(0f, length * 0.5f, 0f);
            }
        }

        public void StopWind() => meshRenderer.sharedMaterial = WindMaterials.GetStatic(meshRenderer.sharedMaterial);

        public void StartWind() => meshRenderer.sharedMaterial = WindMaterials.GetWindy(meshRenderer.sharedMaterial);

#if UNITY_EDITOR
        private void OnEnable()
        {
            if (Application.isPlaying)
                return;
            BranchSettings.Changed += OnSettingsChanged;
            EditorRefresh();
        }

        private void OnDisable() => BranchSettings.Changed -= OnSettingsChanged;

        private void OnValidate()
        {
            if (!Application.isPlaying)
                UnityEditor.EditorApplication.delayCall += EditorRefresh;
        }

        private void OnSettingsChanged(BranchSettings s)
        {
            if (s == Settings)
                UnityEditor.EditorApplication.delayCall += EditorRefresh;
        }

        // material ani collider se mimo Play nemeni - ulozily by se do prefabu/sceny
        private void EditorRefresh()
        {
            if (this == null || Application.isPlaying)
                return;
            meshFilter = GetComponent<MeshFilter>();
            meshRenderer = GetComponent<MeshRenderer>();
            SetVariant(Variant >= 0 ? Variant : (GetInstanceID() & 0x7fffffff));
        }
#endif
    }
}
