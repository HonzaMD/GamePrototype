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
    /// </summary>
    public class PlayerAction
    {
        private readonly List<Label> outlined = new();

        public ActionKind Kind { get; private set; }
        public string Text { get; private set; }
        public Transform Marker { get; private set; }
        public Vector3 MarkerPosition { get; private set; }
        public Color OutlineColor { get; private set; }
        public List<Label> Outlined => outlined;

        /// <summary>Objekt pro Interact, vyplnuje InputController.</summary>
        public Label Target { get; private set; }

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

        /// <summary>Jen popis u mysi. S kind Default zustava klik volny pro dalsi zdroje.</summary>
        public void SetText(ActionKind kind, string text) => Init(kind, text);

        internal void SetInteractTarget(Label target)
        {
            if (Kind != ActionKind.Interact)
                Init(ActionKind.Interact, null);
            Target = target;
        }

        internal void Clear() => Init(ActionKind.Default, null);

        private void Init(ActionKind kind, string text)
        {
            Kind = kind;
            Text = text;
            Marker = null;
            MarkerPosition = default;
            OutlineColor = default;
            outlined.Clear();
            Target = null;
        }
    }

    // Popisy u mysi jako konstanty - nealokuji.
    public static class ActionTexts
    {
        public const string Open = "Otevřít";
        public const string Close = "Zavřít";
        public const string Eat = "Sníst";
    }

    public static class OutlineColors
    {
        public static readonly Color Interact = new(1f, 0.85f, 0.4f);
        public static readonly Color Blocked = new(1f, 0.15f, 0.1f);
    }
}
