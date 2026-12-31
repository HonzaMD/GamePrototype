using System.Collections.Generic;
using Assets.Scripts.Bases;
using Assets.Scripts.Utils;
using UnityEngine;

namespace Assets.Scripts.Core.Highlight
{
    /// <summary>
    /// Zvyrazneni objektu obrysem (kresli HighlightOutlinePass). Zdroje kazdy snimek posilaji Submit,
    /// Commit na konci Update porovna s minulym snimkem a prepne bit Highlight v renderingLayerMask.
    /// Co nikdo neposle, zhasne - objekty se neodregistrovavaji, objekt odesly do poolu prosti vypadne.
    /// </summary>
    public class HighlightManager
    {
        /// <summary>Index "Highlight" v Project Settings > Tags and Layers > Rendering Layers.</summary>
        public const int RenderingLayer = 16;
        public const uint RenderingLayerBit = 1u << RenderingLayer;

        private HashSet<Label> current = new();
        private HashSet<Label> previous = new();
        // Renderery oznacene pri Mark. Odznacuje se podle nich, ne novym hledanim, at zmena hierarchie nenecha bit viset.
        private readonly Dictionary<Label, List<Renderer>> marked = new();

        // Nahledy prefabu, ktere ve scene nejsou. HighlightOutlinePass je kresli do masky primo.
        private List<(Label Prefab, Vector3 Position)> currentPreviews = new();
        private List<(Label Prefab, Vector3 Position)> visiblePreviews = new();
        private readonly Dictionary<Label, List<PreviewMesh>> previewMeshes = new();

        public readonly struct PreviewMesh
        {
            public readonly Mesh Mesh;
            public readonly Matrix4x4 Matrix;   // vuci pozici prefabu, vcetne jeho rotace a meritka

            public PreviewMesh(Mesh mesh, Matrix4x4 matrix)
            {
                Mesh = mesh;
                Matrix = matrix;
            }
        }

        public bool HasAny => marked.Count > 0 || visiblePreviews.Count > 0;

        public List<(Label Prefab, Vector3 Position)> Previews => visiblePreviews;

        /// <summary>Spolecna barva vsech obrysu. Kdo posila Submit, nastavuje ji kazdy snimek s nim.</summary>
        public Color OutlineColor { get; set; } = Color.white;

        /// <summary>Zvyrazni label vcetne synu (ocekava KillableLabel).</summary>
        public void Submit(Label label)
        {
            if (label)
                current.Add(label);
        }

        /// <summary>Obrys prefabu na pozici, kde jeste nestoji. Umi jen MeshRenderery.</summary>
        public void SubmitPreview(Label prefab, Vector3 position)
        {
            if (prefab)
                currentPreviews.Add((prefab, position));
        }

        public void Commit()
        {
            (visiblePreviews, currentPreviews) = (currentPreviews, visiblePreviews);
            currentPreviews.Clear();

            foreach (var l in previous)
            {
                if (!current.Contains(l))
                    Unmark(l);
            }
            foreach (var l in current)
            {
                if (!previous.Contains(l))
                    Mark(l);
            }
            (previous, current) = (current, previous);
            current.Clear();
        }

        /// <summary>Meshe prefabu pro nahled. Prefab se za behu nemeni, hledaji se jen poprve.</summary>
        public List<PreviewMesh> GetPreviewMeshes(Label prefab)
        {
            if (previewMeshes.TryGetValue(prefab, out var meshes))
                return meshes;

            meshes = new List<PreviewMesh>();
            var toOrigin = Matrix4x4.Translate(-prefab.transform.position);
            var renderers = ListPool<Renderer>.Rent();
            CollectRenderers(prefab.transform, renderers, true);
            foreach (var r in renderers)
            {
                if (r is MeshRenderer && r.enabled && r.TryGetComponent(out MeshFilter filter) && filter.sharedMesh)
                    meshes.Add(new PreviewMesh(filter.sharedMesh, toOrigin * r.transform.localToWorldMatrix));
            }
            renderers.Return();
            previewMeshes.Add(prefab, meshes);
            return meshes;
        }

        private void Mark(Label label)
        {
            var renderers = ListPool<Renderer>.Rent();
            CollectRenderers(label.transform, renderers, false);
            foreach (var r in renderers)
                r.renderingLayerMask |= RenderingLayerBit;
            marked.Add(label, renderers);
        }

        // Renderery labelu a jeho synu. Do killable labelu (samostatny objekt) a IConnectable (spoj) se nesestupuje.
        // onlyActive: preskoci vypnute vetve. Podle activeSelf, prefab nema activeInHierarchy nikdy.
        private static void CollectRenderers(Transform root, List<Renderer> output, bool onlyActive)
        {
            var stack = ListPool<Transform>.Rent();
            stack.Add(root);
            while (stack.Count > 0)
            {
                var t = stack[^1];
                stack.RemoveAt(stack.Count - 1);
                if (t != root && ((t.TryGetComponent(out Label l) && l.CanBeKilled) || t.TryGetComponent(out IConnectable _)))
                    continue;
                if (onlyActive && t != root && !t.gameObject.activeSelf)
                    continue;
                if (t.TryGetComponent(out Renderer r))
                    output.Add(r);
                for (int i = 0; i < t.childCount; i++)
                    stack.Add(t.GetChild(i));
            }
            stack.Return();
        }

        private void Unmark(Label label)
        {
            if (!marked.Remove(label, out var renderers))
                return;
            foreach (var r in renderers)
            {
                if (r)
                    r.renderingLayerMask &= ~RenderingLayerBit;
            }
            renderers.Return();
        }
    }
}
