using Assets.Scripts.Bases;
using Assets.Scripts.Core;
using Assets.Scripts.Core.Inventory;
using Assets.Scripts.Map;
using Assets.Scripts.Utils;
using System.Collections.Generic;
using UnityEngine;

namespace Assets.Scripts.Stuff
{
    // Drzeny nastroj: mire kurzorem na bunku v dosahu a za GravelCost gravelu v ni postavi hlinu.
    // Misti marker (zeleny = volno, cerveny = blokovano) pres InputController.
    // Prednost ma premena objektu pod kurzorem (Converter).
    [RequireComponent(typeof(PlaceableSibling))]
    public class DirtBuilder : MonoBehaviour, IHandAimer, IHoldActivate, ISimpleTimerConsumer, IHasCleanup
    {
        private const int GravelCost = 12;
        private const float Reach = 1.5f;        // max vzdalenost stredu bunky od handlu (m)
        private const float Cooldown = 0.4f;   // kratka neaktivita po stavbe nebo premene

        private PlaceableSibling placeable;
        private Converter converter;
        private int activeTag;

        int ISimpleTimerConsumer.ActiveTag { get => activeTag; set => activeTag = value; }
        private bool OnCooldown => (activeTag & 1) != 0;

        private enum AimState { None, OutOfReach, NoMaterial, Free, Blocked }   // None = cooldown

        private void Awake()
        {
            placeable = GetComponent<PlaceableSibling>();
            converter = new Converter(placeable);
        }

        // Marker (i cerveny) si zabere klik. Mimo dosah nebo bez materialu zustava klik volny.
        // Cena se ukazuje jen nad bunkou, kde se da stavet.
        public void UpdateAim(Character3 character, PlayerAction action)
        {
            var ic = Game.Instance.InputController;
            if (!OnCooldown && ic.TryAimTargetAction(converter, character, action))
                return;

            var toKill = ListPool<Placeable>.Rent();
            var state = Evaluate(character, toKill, out var map, out var cell);

            if (state == AimState.Free)
            {
                action.SetMarker(ActionKind.HandActivate, ic.CellMarkerGreen, map.CellToWorld(cell));
                action.AddCost(Game.Instance.PrefabsStore.Gravel, GravelCost, true);
            }
            else if (state == AimState.Blocked)
            {
                action.SetMarker(ActionKind.HandActivate, ic.CellMarkerRed, map.CellToWorld(cell));
            }
            else if (state == AimState.NoMaterial && DirtFactory.CollectCellForDirt(map, cell, toKill))
            {
                action.AddCost(Game.Instance.PrefabsStore.Gravel, GravelCost, false);
            }
            toKill.Return();
        }

        public void Activate(Character3 character)
        {
            // Klik patri premene. Kdyz uz cil neplati, hlina se misto ni nestavi.
            var ic = Game.Instance.InputController;
            if (ic.Frame.PrimaryTarget is not null)
            {
                if (!OnCooldown && ic.TryDoTargetAction(converter, character))
                    StartCooldown();
                return;
            }

            var toKill = ListPool<Placeable>.Rent();
            // Defenzivne: test se dela znovu pri aktivaci, nespolehame na posledni vysledek z UpdateAim.
            var state = Evaluate(character, toKill, out var map, out var cell);
            switch (state)
            {
                case AimState.Free:
                    if (!character.Status.CanDo(EnergyAction.DirtBuild))
                    {
                        character.ReportNotEnoughEnergy();
                    }
                    else if (character.Inventory.TryConsume(Game.Instance.PrefabsStore.Gravel, GravelCost))
                    {
                        character.Status.Pay(EnergyAction.DirtBuild);
                        DirtFactory.BuildDirt(map, cell, placeable.LevelGroup, toKill);
                        //character.ActivateHoldAnimation(placeable.Settings.ActivityAnimation, 0.55f, 2f);
                        StartCooldown();
                    }
                    else
                    {
                        character.Announce(Announcements.NotEnoughMaterial, AnnounceStyle.Warning);
                    }
                    break;
                case AimState.Blocked:
                    character.Announce(Announcements.BuildBlocked, AnnounceStyle.Warning);
                    break;
                case AimState.OutOfReach:
                    character.Announce(Announcements.OutOfReach, AnnounceStyle.Warning);
                    break;
                case AimState.NoMaterial:
                    character.Announce(Announcements.NotEnoughMaterial, AnnounceStyle.Warning);
                    break;
            }
            toKill.Return();
        }

        private AimState Evaluate(Character3 character, List<Placeable> toKill, out Map.Map map, out Vector2Int cell)
        {
            cell = default;
            map = placeable.GetMap();
            if (OnCooldown)
                return AimState.None;

            var ic = Game.Instance.InputController;
            Vector3 mouse = ic.GetMousePosOnZPlane(transform.position.z);
            cell = map.WorldToCell(mouse);

            Vector2 handle = placeable.GetHoldHandle().position.XY();
            if ((mouse.XY() - handle).sqrMagnitude > Reach * Reach)
                return AimState.OutOfReach;

            if (character.Inventory.CountConsumable(Game.Instance.PrefabsStore.Gravel) < GravelCost)
                return AimState.NoMaterial;

            return DirtFactory.CollectCellForDirt(map, cell, toKill) ? AimState.Free : AimState.Blocked;
        }

        //// Stred double-cell bunky (z = 0.25 je stred obou z-vrstev).
        //private static Vector3 MarkerPos(Map.Map map, Vector2Int cell)
        //    => (map.CellToWorld(cell) + Map.Map.CellSize2d * 0.5f).AddZ(0.25f);

        private void StartCooldown()
        {
            if (OnCooldown)
                activeTag++;
            this.Plan(Cooldown);
        }

        void ISimpleTimerConsumer.OnTimer()
        {
            if (OnCooldown)
                activeTag++;
        }

        public void Cleanup(bool goesToInventory)
        {
            // Zrusi cekajici cooldown, aby poolnuty/znovupouzity builder startoval cisty.
            if (OnCooldown)
                activeTag++;
        }
    }
}
