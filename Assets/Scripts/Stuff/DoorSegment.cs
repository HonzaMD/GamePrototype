using Assets.Scripts.Bases;
using Assets.Scripts.Core;
using Assets.Scripts.Map;
using Assets.Scripts.Utils;
using System.Collections.Generic;
using UnityEngine;

namespace Assets.Scripts.Stuff
{
    /// <summary>
    /// Segment posuvnych dveri (Docs/dvere.md). Dvere = spojovy seznam segmentu (Prev/Next), ridici segment neni:
    /// kazdy segment drzi svuj stav pohybu a vsechny se hybou synchronne. Posouvaji se po Z ven z mapy
    /// (rovina 0 do zaporu, rovina 0.5 na 1), jen kdyz jsou vsechny segmenty ve StaticPhysics.
    /// </summary>
    public class DoorSegment : PlaceableSibling, IInteractive, IActiveObject, IHasRbJointCleanup
    {
        private const float OpenDistance = 0.5f;
        private const float OpenDuration = 0.4f;
        private const float InteractReach = 1.5f;   // od stredu ArmSphere k segmentu pod mysi, v XY

        private DoorSegment prev;
        private DoorSegment next;

        private float closedZ;
        private float progress;         // 0 = zavreno, 1 = otevreno
        private bool opening;           // cil pohybu
        private bool isMoving;          // registrovan jako IActiveObject a drzi connection v kinematickem RbLabel

        public bool PendingRemove { get; set; }

        private bool IsFullyOpen => progress >= 1f;
        private float OpenZ => closedZ + (closedZ < 0.25f ? -OpenDistance : OpenDistance);

        /// <summary>
        /// Rada segmentu od start do end propojena do jednech dveri.
        /// </summary>
        internal static void AddToMap(Map.Map map, Transform parent, Vector3 start, Vector3 end)
        {
            var segments = ListPool<Placeable>.Rent();
            PlankSegment.AddToMap(map, Game.Instance.PrefabsStore.DoorSegment, parent, start, end, segments);
            LinkSegments(segments);
            segments.Return();
        }

        /// <summary>
        /// Udela z rady segmentu jedny dvere. Sousedni segmenty uz musi byt propojene jointem (SpConnectionFinder).
        /// </summary>
        internal static void LinkSegments(List<Placeable> segments)
        {
            for (int i = 0; i + 1 < segments.Count; i++)
            {
                var a = (DoorSegment)segments[i];
                var b = (DoorSegment)segments[i + 1];
                a.next = b;
                b.prev = a;

                // CreateRbJoint vrati existujici joint
                var j = a.CreateRbJoint(b);
                j.EnableRbjCleanup(a);
                j.OtherConnectable.EnableRbjCleanup(b);
            }
        }

        public override void RefreshCoordinates()
        {
            base.RefreshCoordinates();
            // otevrene dvere jsou mimo mapu, nesmi blokovat ani drzet pisek; zavrene blokuji castecne
            CellBlocking = CellUtils.Combine(IsFullyOpen ? SubCellFlags.Free : SubCellFlags.Part, CellBlocking, transform.position.z);
        }

        private DoorSegment First
        {
            get
            {
                var first = this;
                while (first.prev != null)
                    first = first.prev;
                return first;
            }
        }

        bool IInteractive.CanInteract(Character3 character, PlayerAction action)
        {
            var center = character.ArmSphere.transform.position;
            if ((GetClosestPoint(center).XY() - center.XY()).sqrMagnitude > InteractReach * InteractReach)
                return false;

            var first = First;
            for (var s = first; s != null; s = s.next)
            {
                if (s.SpNodeIndex == 0)
                    return false;
            }

            action.SetOutline(ActionKind.Interact, OutlineColors.Interact, opening ? ActionTexts.Close : ActionTexts.Open);
            for (var s = first; s != null; s = s.next)
                action.AddOutlined(s);
            return true;
        }

        // Ze vsechny segmenty jsou v SP, overil CanInteract.
        void IInteractive.Interact(Character3 character)
        {
            bool open = !opening;
            for (var s = First; s != null; s = s.next)
                s.SetTarget(open);
        }

        private void SetTarget(bool open)
        {
            opening = open;
            if (open ? progress < 1f : progress > 0f)
                StartMoving();
        }

        // Kinematicke RB jen po dobu pohybu, aby MovePosition odtlacoval okoli. Stojici dvere (i otevrene) RB nemaji.
        private void StartMoving()
        {
            if (isMoving)
                return;
            if (progress <= 0f)
                closedZ = transform.position.z;
            AttachRigidBody(false, true);
            isMoving = true;
            Game.Instance.ActivateObject(this);
        }

        private void StopMoving()
        {
            if (!isMoving)
                return;
            DetachRigidBody(false, true);
            isMoving = false;
            Game.Instance.DeactivateObject(this);
        }

        public void GameUpdate() { }

        public void GameFixedUpdate()
        {
            if (!isMoving)
                return;

            DisconnectRbJoints();

            bool wasFullyOpen = IsFullyOpen;
            float step = Time.fixedDeltaTime / OpenDuration;
            progress = opening ? Mathf.Min(1f, progress + step) : Mathf.Max(0f, progress - step);

            if (progress <= 0f || IsFullyOpen)
            {
                // MovePosition by se projevil az v pristi simulaci, RB se ale uvolni hned
                SetZ(IsFullyOpen ? OpenZ : closedZ);
                StopMoving();
            }
            else
            {
                var rb = Rigidbody;
                rb.MovePosition(rb.position.WithZ(Mathf.Lerp(closedZ, OpenZ, progress)));
            }

            // zmena blokovani: zacatek zavirani ho vraci, plne otevreni ho rusi (+ test pisku v Map.Move)
            if (wasFullyOpen != IsFullyOpen)
                GetMap().Move(this);
        }

        // Cizi RB spoje (lano, bomba, ...) by kinematicky pohyb tahl proti zamcene ose Z. SP jointy zustavaji.
        private void DisconnectRbJoints()
        {
            var rbjs = ListPool<RbJoint>.Rent();
            ParentForConnections.GetComponentsInLevel1Children(rbjs);
            foreach (var rbj in rbjs)
            {
                if ((rbj.state & RbJoint.State.RbConnection) != 0)
                    rbj.Disconnect();
            }
            rbjs.Return();
        }

        private void SetZ(float z)
        {
            var rb = Rigidbody;
            if (rb)
            {
                var t = rb.transform;
                t.position = t.position.WithZ(z);
                rb.position = t.position;
            }
            else
            {
                transform.position = transform.position.WithZ(z);
            }
        }

        // Dynamicke RB ma zamcene Z, dvere proto musi byt zavrene drive, nez se RB rozpohybuje.
        protected override void BeforeSpFall()
        {
            bool wasFullyOpen = IsFullyOpen;
            if (progress > 0f)
                SetZ(closedZ);  // pred StopMoving, at se posune i RbLabel
            StopMoving();
            progress = 0f;
            opening = false;
            if (wasFullyOpen)
                GetMap().Move(this);
            base.BeforeSpFall();
        }

        void IHasRbJointCleanup.RbJointCleanup(RbJoint rbj)
        {
            if (next != null && rbj.OtherObj == next)
            {
                next.prev = null;
                next = null;
            }
            else if (prev != null && rbj.OtherObj == prev)
            {
                prev.next = null;
                prev = null;
            }
        }

        public override void Cleanup(bool goesToInventory)
        {
            // Jen odregistrovat: RbLabel uz odpojil DetachKilledChild (Kill i InventoryPush ho volaji pred Cleanup).
            // DetachRigidBody by pri zabijeni samotneho RbLabel zabijel mrtvy label.
            if (isMoving)
            {
                isMoving = false;
                Game.Instance.DeactivateObject(this);
            }
            base.Cleanup(goesToInventory);

            // jointy uz odpojil base.Cleanup, tohle je jen pojistka
            if (next != null)
                next.prev = null;
            if (prev != null)
                prev.next = null;
            next = null;
            prev = null;

            progress = 0f;
            opening = false;
        }
    }
}
