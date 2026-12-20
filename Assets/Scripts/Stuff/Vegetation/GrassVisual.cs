using UnityEngine;

namespace Assets.Scripts.Stuff.Vegetation
{
    // Grafika trsu travy: pri vzniku si vybere jednu ze sdilenych variant meshe z GrassSettings.
    // Objekty jsou v poolu - varianta se vybira jen v Awake a pri navratu z poolu zustava.
    // V editoru (mimo Play) se mesh generuje taky, aby byl videt nahled; ulozena reference na mesh
    // je jen docasna (HideFlags.DontSave), po nacteni sceny se mesh vygeneruje znovu.
    //
    // CutOff = utrzena trava (prefab GrassCutOff): stebla sestehovana do svazku, bez vetru.
    // Pri utrzeni predej variantu puvodni travy: cutOff.SetVariant(grass.CurrentVariant).
    [ExecuteAlways]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public class GrassVisual : MonoBehaviour
    {
        public GrassSettings Settings;
        [Tooltip("-1 = nahodna varianta, jinak index varianty")]
        public int Variant = -1;
        [Tooltip("Utrzena trava: stebla ve svazku, bez vetru")]
        public bool CutOff;

        private MeshFilter meshFilter;
        private MeshRenderer meshRenderer;

        public int CurrentVariant { get; private set; }

        private void Awake()
        {
            meshFilter = GetComponent<MeshFilter>();
            meshRenderer = GetComponent<MeshRenderer>();
            if (!Application.isPlaying)
                return;
            if (CutOff)
                StopWind();
            SetVariant(Variant >= 0 ? Variant : Random.Range(0, int.MaxValue));
        }

        public void SetVariant(int variant)
        {
            if (Settings == null)
                return;
            CurrentVariant = variant % Settings.VariantsNum;
            meshFilter.sharedMesh = Settings.GetVariant(CurrentVariant, CutOff);
        }

        public void StopWind() => meshRenderer.sharedMaterial = WindMaterials.GetStatic(meshRenderer.sharedMaterial);

        public void StartWind() => meshRenderer.sharedMaterial = WindMaterials.GetWindy(meshRenderer.sharedMaterial);

#if UNITY_EDITOR
        private void OnEnable()
        {
            if (Application.isPlaying)
                return;
            GrassSettings.Changed += OnSettingsChanged;
            EditorRefresh();
        }

        private void OnDisable() => GrassSettings.Changed -= OnSettingsChanged;

        private void OnValidate()
        {
            if (!Application.isPlaying)
                UnityEditor.EditorApplication.delayCall += EditorRefresh;
        }

        private void OnSettingsChanged(GrassSettings s)
        {
            if (s == Settings)
                UnityEditor.EditorApplication.delayCall += EditorRefresh;
        }

        // material se mimo Play nemeni - ulozil by se do prefabu/sceny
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
