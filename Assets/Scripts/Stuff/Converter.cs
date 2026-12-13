using Assets.Scripts.Bases;
using Assets.Scripts.Core;
using Assets.Scripts.Core.Inventory;
using Assets.Scripts.Utils;
using System.Collections.Generic;
using UnityEngine;

namespace Assets.Scripts.Stuff
{
    /// <summary>
    /// Premena objektu ve svete (Ksid.Convertable) na jine, pouziva ho DirtBuilder. Recepty jsou natvrdo v kodu,
    /// zatim jediny: zebrik -> posuvne dvere (Docs/dvere.md).
    /// </summary>
    public class Converter : ITargetAction
    {
        private const float Reach = 1.5f;           // od handlu nastroje ke kurzoru, v XY
        private const float LadderRadius = 1.2f;    // od kurzoru ke stredu segmentu zebriku, v XY
        private const float ChainTolerance = 0.1f;  // o kolik smi segment zebriku uhnout z rady
        private const int TrunksPerSegment = 2;     // cena dveri v kusech TreeTrunk

        // Novy recept: hodnota tady, podminka v GetConversion, vetev v CanDo a Do.
        private enum Conversion { None, LadderToDoor }

        private readonly Placeable tool;
        private readonly List<Placeable> ladder = new();    // vysledek CanDo pro Do, segmenty v poradi

        public Converter(Placeable tool) => this.tool = tool;

        Ksid ITargetAction.TargetKsid => Ksid.Convertable;

        bool ITargetAction.CanDo(Label target, Character3 character, PlayerAction action)
        {
            switch (GetConversion(target))
            {
                case Conversion.LadderToDoor: return CanConvertLadder((Placeable)target, character, action);
                default: return false;
            }
        }

        bool ITargetAction.Do(Label target, Character3 character)
        {
            switch (GetConversion(target))
            {
                case Conversion.LadderToDoor: return TryConvertLadder(character);
                default: return false;
            }
        }

        private static Conversion GetConversion(Label target)
        {
            if (target.KsidGet.IsChildOfOrEq(Ksid.Ladder))
                return Conversion.LadderToDoor;
            return Conversion.None;
        }

        // Zaplati material a energii, nebo ohlasi, co chybi, a nevezme nic.
        private static bool TryPay(Character3 character, Label material, int count)
        {
            // Material prvni: cerveny obrys hlasi prave jeho nedostatek.
            if (!HasMaterial(character, material, count))
            {
                character.Announce(Announcements.NotEnoughMaterial, AnnounceStyle.Warning);
                return false;
            }
            if (!character.Status.TryDo(EnergyAction.Convert))
            {
                character.ReportNotEnoughEnergy();
                return false;
            }

            character.Inventory.TryConsume(material, count);
            return true;
        }

        private static bool HasMaterial(Character3 character, Label material, int count)
            => character.Inventory.CountConsumable(material) >= count;

        private static Label DoorMaterial => Game.Instance.PrefabsStore.TreeTrunk;
        private int DoorCost => ladder.Count * TrunksPerSegment;

        private bool TryConvertLadder(Character3 character)
        {
            if (!TryPay(character, DoorMaterial, DoorCost))
                return false;

            ConvertLadder();
            return true;
        }

        // Bez materialu si klik taky zabere, obrys je cerveny a Do ohlasi duvod.
        private bool CanConvertLadder(Placeable target, Character3 character, PlayerAction action)
        {
            Vector2 cursor = action.GetMousePosOnZPlane(target.transform.position.z).XY();
            if ((cursor - tool.GetHoldHandle().position.XY()).sqrMagnitude > Reach * Reach)
                return false;

            FindLadder(target, cursor);

            var color = HasMaterial(character, DoorMaterial, DoorCost) ? OutlineColors.Allowed : OutlineColors.Blocked;
            action.SetOutline(ActionKind.HandActivate, color, ActionTexts.ConvertToDoor);
            foreach (var segment in ladder)
                action.AddOutlined(segment);
            return true;
        }

        // Souvisla rada segmentu kolem target, do LadderRadius od kurzoru.
        private void FindLadder(Placeable target, Vector2 cursor)
        {
            ladder.Clear();
            ladder.Add(target);

            Vector3 step = target.transform.up * Game.Instance.PrefabsStore.LadderSegment.Size.y;
            ExtendLadder(step, cursor);
            ladder.Reverse();
            ExtendLadder(-step, cursor);
        }

        // Pridava za posledni segment. step: od jeho stredu ke stredu dalsiho.
        private void ExtendLadder(Vector3 step, Vector2 cursor)
        {
            while (TryFindNextSegment(ladder[^1], ref step, out var next)
                && (next.Center - cursor).sqrMagnitude <= LadderRadius * LadderRadius)
            {
                ladder.Add(next);
            }
        }

        // Joint sam nestaci, spojuje i zebriky vedle sebe. Soused musi navazovat v ose.
        private static bool TryFindNextSegment(Placeable segment, ref Vector3 step, out Placeable next)
        {
            var expected = segment.Center3D + step;
            var parent = segment.ParentForConnections;
            for (int i = 0; i < parent.childCount; i++)
            {
                if (!parent.GetChild(i).TryGetComponent(out RbJoint rbj) || !rbj.IsConnected)
                    continue;
                var other = rbj.OtherObj;
                if (!other.Ksid.IsChildOfOrEq(Ksid.Ladder) || (other.Center3D - expected).sqrMagnitude > ChainTolerance * ChainTolerance)
                    continue;

                var up = other.transform.up * step.magnitude;
                step = Vector3.Dot(up, step) >= 0 ? up : -up;
                next = other;
                return true;
            }

            next = null;
            return false;
        }

        private void ConvertLadder()
        {
            var map = ladder[0].GetMap();
            var parent = ladder[0].LevelGroup;
            var saved = ListPool<SavedJoint>.Rent();
            var poses = ListPool<Pose>.Rent();
            var doors = ListPool<Placeable>.Rent();

            SpConnectionFinder.SaveJoints(ladder, saved);
            foreach (var segment in ladder)
                poses.Add(new Pose(segment.transform.position, segment.transform.rotation));

            foreach (var segment in ladder)
                segment.Kill();
            ladder.Clear();

            foreach (var pose in poses)
            {
                Placeable door = Game.Instance.PrefabsStore.DoorSegment.CreateWithotInit(parent);
                door.transform.SetPositionAndRotation(pose.position, pose.rotation);
                doors.Add(door);
                door.Init(map);
            }
            Physics.SyncTransforms();

            var connector = new SpConnectionFinder(doors, map, saved);
            connector.TryConnect();
            DoorSegment.LinkSegments(doors);

            saved.Return();
            poses.Return();
            doors.Return();
        }
    }
}
