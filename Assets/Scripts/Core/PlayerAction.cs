using System.Collections.Generic;
using Assets.Scripts.Bases;
using UnityEngine;

namespace Assets.Scripts.Core
{
    /// <summary>Komu patri klik levym tlacitkem.</summary>
    public enum ActionKind : byte
    {
        Default,        // nikdo si ho nezabral: pouziti drzene veci nebo sbirani
        HandActivate,   // drzena vec (IHoldActivate)
        Interact,       // objekt pod mysi (IInteractive)
    }

    /// <summary>
    /// Co udela pristi klik a jak to ukazat. Plati jeden snimek: InputController ji kazdy GameUpdate vycisti,
    /// necha naplnit (IHandAimer, pak IInteractive) a vykresli. Kdo nastavi kind jiny nez Default, klik si zabral.
    /// Kazde Set* zahodi, co nastavil predchozi zdroj.
    /// Pri opakovanem testu ve FixedUpdate se plni jina instance s paprskem z okamziku kliku.
    /// </summary>
    public class PlayerAction
    {
        private readonly List<Label> outlined = new();
        private readonly List<(Label Prefab, Vector3 Position)> previews = new();
        private readonly List<(Label Material, int Count, bool Enough)> costs = new();

        public ActionKind Kind { get; private set; }
        public string Text { get; private set; }
        public Transform Marker { get; private set; }
        public Vector3 MarkerPosition { get; private set; }
        public Color OutlineColor { get; private set; }
        public List<Label> Outlined => outlined;
        public List<(Label Prefab, Vector3 Position)> Previews => previews;
        public List<(Label Material, int Count, bool Enough)> Costs => costs;

        /// <summary>Objekt pod mysi, kteremu klik patri, vyplnuje InputController. Klik ho nese do FixedUpdate.</summary>
        public Label Target { get; private set; }

        /// <summary>Mysi paprsek, pro ktery se akce vyhodnocuje.</summary>
        public Ray MouseRay { get; private set; }

        public Vector3 GetMousePosOnZPlane(float z) => MouseRay.GetPoint((z - MouseRay.origin.z) / MouseRay.direction.z);

        /// <summary>Kurzor ve svete: libovolny scenovy Transform, rozsviti se na zadane pozici.</summary>
        public void SetMarker(ActionKind kind, Transform marker, Vector3 position, string text = null)
        {
            Init(kind, text);
            Marker = marker;
            MarkerPosition = position;
        }

        /// <summary>Obrys libovolne barvy. Objekty se pridavaji pres AddOutlined.</summary>
        public void SetOutline(ActionKind kind, Color color, string text = null)
        {
            Init(kind, text);
            OutlineColor = color;
        }

        public void AddOutlined(Label label) => outlined.Add(label);

        /// <summary>Obrys prefabu, ktery ve svete jeste neni. Barva je spolecna se SetOutline.</summary>
        public void AddPreview(Label prefab, Vector3 position) => previews.Add((prefab, position));

        /// <summary>Cena v materialu, kresli se pod textem. Bez enough je cislo cervene. Volat az po Set*, to ceny maze.</summary>
        public void AddCost(Label material, int count, bool enough) => costs.Add((material, count, enough));

        /// <summary>Jen popis u mysi. S kind Default zustava klik volny pro dalsi zdroje.</summary>
        public void SetText(ActionKind kind, string text) => Init(kind, text);

        internal void SetTarget(Label target)
        {
            Debug.Assert(Kind != ActionKind.Default, "Akce s cilem si musi zabrat klik");
            Target = target;
        }

        internal void Clear(Ray mouseRay = default)
        {
            Init(ActionKind.Default, null);
            MouseRay = mouseRay;
        }

        private void Init(ActionKind kind, string text)
        {
            Kind = kind;
            Text = text;
            Marker = null;
            MarkerPosition = default;
            OutlineColor = default;
            outlined.Clear();
            previews.Clear();
            costs.Clear();
            Target = null;
        }
    }

    // Popisy u mysi jako konstanty - nealokuji.
    public static class ActionTexts
    {
        public const string Open = "Otevřít";
        public const string Close = "Zavřít";
        public const string OpenBase = "Základna";
        public const string Eat = "Sníst";
        public const string ConvertToDoor = "Předělat na dveře";
        public const string ConvertToBed = "Předělat na postel";
        public const string BuildPylon = "Postavit základnu";
    }

    public static class OutlineColors
    {
        public static readonly Color Interact = new(1f, 0.85f, 0.4f);
        public static readonly Color Allowed = new(0.3f, 1f, 0.35f);
        public static readonly Color Blocked = new(1f, 0.15f, 0.1f);
    }
}
