using Assets.Scripts.Core;
using Assets.Scripts.Core.StaticPhysics;
using Assets.Scripts.Utils;
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Assets.Scripts.Bases
{
    /// <summary>
    /// Pripojene RbJointy objektu pro foreach, bez alokace. Behem pruchodu spoje neodpojuj ani nepridavej
    /// (meni syny ParentForConnections), na to si je zkopiruj pres GetComponentsInLevel1Children.
    /// </summary>
    public struct ConnectedJoints
    {
        private readonly Transform parent;
        private int index;

        public RbJoint Current { get; private set; }

        public ConnectedJoints(Transform parent)
        {
            this.parent = parent;
            index = 0;
            Current = null;
        }

        public readonly ConnectedJoints GetEnumerator() => this;

        public bool MoveNext()
        {
            while (index < parent.childCount)
            {
                if (parent.GetChild(index++).TryGetComponent(out RbJoint joint) && joint.IsConnected)
                {
                    Current = joint;
                    return true;
                }
            }
            return false;
        }
    }

    public class RbJoint : ConnectableLabel
    {
        [Flags]
        public enum State : byte
        {
            None = 0,
            RbConnection = 1,
            SpConnection = 4,
        }


        public Joint Joint;
        public Placeable MyObj;
        public Placeable OtherObj;
        public RbJoint OtherConnectable;
        public State state;
        private IHasRbJointCleanup cleanupOwner;

        public bool IsConnected => (state & State.SpConnection) != 0 || Joint;

        public override ConnectableType Type => ConnectableType.Physics;

        internal void Setup(Placeable myObj, Placeable otherObj, RbJoint otherJ)
        {
            MyObj = myObj;
            OtherObj = otherObj;
            OtherConnectable = otherJ;
        }

        private void SetState(State value)
        {
            state = value;
            OtherConnectable.state = value;
            if (DebugModes.Mode == DebugMode.RbJoint)
            {
                ActiveDebugLine();
                OtherConnectable.ActiveDebugLine();
            }
        }

        public void EnableRbjCleanup(IHasRbJointCleanup owner) => cleanupOwner = owner;

        public override void Disconnect() => Disconnect(true);

        public void Disconnect(bool trueKill)
        {
            if (Joint)
                Destroy(Joint);
            if ((state & State.SpConnection) != 0 && MyObj.SpNodeIndex != 0 && OtherObj.SpNodeIndex != 0)
                Game.Instance.StaticPhysics.RemoveJoint(MyObj.SpNodeIndex, OtherObj.SpNodeIndex);

            OtherConnectable.Kill(trueKill);
            Kill(trueKill);
        }

        private void Kill(bool trueKill)
        {
            if ((state & State.RbConnection) != 0)
                MyObj.DetachRigidBody(false, true);

            if (trueKill && cleanupOwner != null)
                cleanupOwner.RbJointCleanup(this);

            DeactivateDebugLine();

            state = State.None;
            Joint = null;

            if (trueKill)
            {
                cleanupOwner = null;
                MyObj = null;
                OtherObj = null;
                OtherConnectable = null;
                Game.Instance.ConnectablePool.Store(this, Game.Instance.PrefabsStore.RbJoint);
            }
        }


        internal void SetupRb(Joint j)
        {
            SetupRb1();
            SetupRb2(j);
        }

        /// <summary>
        /// SP, kdyz je jedna strana staticka a obe muzou pustit aktivni RB. Jinak RB (FixedJoint).
        /// Uz pripojeny RB joint, ktery do SP nejde, nechava byt.
        /// </summary>
        public void SetupAny()
        {
            if (CanSetupSp())
            {
                SetupSp();
            }
            else if (state == State.None)
            {
                // s pohyblivou stranou se hybe i druha, kinematicke RB by ji drzelo na miste
                if (MyObj.HasActiveRB != OtherObj.HasActiveRB)
                {
                    var still = MyObj.HasActiveRB ? OtherObj : MyObj;
                    if (!still.HasRB && !still.IsStatic)
                        still.AttachRigidBody(true, false);
                }
                SetupRb();
            }
        }

        private bool CanSetupSp() => (IsSpStatic(MyObj) || IsSpStatic(OtherObj)) && CanClearActiveRb(MyObj) && CanClearActiveRb(OtherObj);

        private static bool IsSpStatic(Placeable p) => p.SpNodeIndex != 0 || p.Ksid.IsChildOfOrEq(Ksid.SpFixed);

        internal void SetupRb()
        {
            SetupRb1();
            var j = MyObj.Rigidbody.gameObject.AddComponent<FixedJoint>();
            var (breakForce, breakTorque) = UnityLimits();
            j.breakForce = breakForce;
            j.breakTorque = breakTorque;
            j.connectedBody = OtherObj.Rigidbody;
            SetupRb2(j);
        }

        public (float Breakforce, float BreakTorque) UnityLimits()
        {
            var limits = CombineSpLimits(MyObj, OtherObj);
            float breakForce = MathF.Min(limits.CompressLimit, limits.StretchLimit) * PhysicsConsts.SpToRbLimitsMultiplier;
            float breakTorque = limits.MomentLimit * PhysicsConsts.SpToRbLimitsMultiplier;
            return ( breakForce, breakTorque );
        }

        // Limity jointu ze SpLimits obou objektu. Jedine misto, kde se limity kombinuji.
        // Pravidla zatim natvrdo: strom-hlina = prumer, jinak min.
        // Az pravidel pribude, prejit na KsidTable (Docs/ksid-table.md) s vahou min..max pro dvojici Ksid.
        public static (float StretchLimit, float CompressLimit, float MomentLimit) CombineSpLimits(Placeable a, Placeable b)
        {
            var la = a.SpLimits;
            var lb = b.SpLimits;
            if (IsTreeDirt(a, b) || IsTreeDirt(b, a))
            {
                return (
                    (la.StretchLimit + lb.StretchLimit) * 0.5f,
                    (la.CompressLimit + lb.CompressLimit) * 0.5f,
                    (la.MomentLimit + lb.MomentLimit) * 0.5f);
            }
            return (
                MathF.Min(la.StretchLimit, lb.StretchLimit),
                MathF.Min(la.CompressLimit, lb.CompressLimit),
                MathF.Min(la.MomentLimit, lb.MomentLimit));
        }

        private static bool IsTreeDirt(Placeable a, Placeable b) => a.Ksid.IsChildOfOrEq(Ksid.TreeTrunk) && b.Ksid.IsChildOfOrEq(Ksid.Dirt);


        internal void SetupRb1()
        {
            if (state != State.None)
                throw new InvalidOperationException("Necekal jsem pripojeny Joint");
            SetState(State.RbConnection);
            MyObj.AttachRigidBody(false, true);
            OtherObj.AttachRigidBody(false, true);
        }

        internal void SetupRb2(Joint j)
        {
            Joint = j;
            OtherConnectable.Joint = j;
        }


        internal void SetupSp()
        {
            if (MyObj.SpNodeIndex == 0 && OtherObj.SpNodeIndex != 0)
            {
                OtherConnectable.SetupSp();
            }
            else if ((state & State.SpConnection) == 0)
            {
                if (!CanClearActiveRb(MyObj) || !CanClearActiveRb(OtherObj))
                {
                    Debug.LogError($"SetupSp: {MyObj.name} nebo {OtherObj.name} ma aktivni RB a neni AutoAtachRB, prerusuji");
                    return;
                }

                Disconnect(false);
                ClearActiveRbIfNeeded(MyObj);
                ClearActiveRbIfNeeded(OtherObj);
                // po odpojeni RB (fyzika s nami uz nebojuje), pred AddSpNode (SP si pamatuje Center)
                MyObj.TryAlignToCell();
                OtherObj.TryAlignToCell();

                AddNode1();
                AddNodeAndEdge();
                SetState(State.SpConnection);
            }
        }

        private static bool CanClearActiveRb(Placeable p) => !p.HasActiveRB || p.Settings.AutoAtachRB || p.Ksid.IsChildOf(Ksid.SpMoving);

        private static void ClearActiveRbIfNeeded(Placeable p)
        {
            if (p.HasActiveRB)
                p.DetachRigidBody(true, false);
        }

        private void AddNode1()
        {
            if (MyObj.SpNodeIndex == 0)
            {
                var cmd = new InputCommand()
                {
                    Command = SpCommand.AddNode,
                };
                MyObj.AddSpNode(ref cmd);

                Game.Instance.StaticPhysics.AddInCommand(in cmd);
            }
        }

        private void AddNodeAndEdge()
        {
            var cmd = new InputCommand();
            if (OtherObj.SpNodeIndex == 0)
            {
                cmd.Command = SpCommand.AddNodeAndJoint;
                OtherObj.AddSpNode(ref cmd);
            }
            else
            {
                cmd.indexA = OtherObj.SpNodeIndex;
                cmd.Command = SpCommand.AddJoint;
            }

            (cmd.stretchLimit, cmd.compressLimit, cmd.momentLimit) = CombineSpLimits(MyObj, OtherObj);
            cmd.indexB = MyObj.SpNodeIndex;

            Game.Instance.StaticPhysics.AddInCommand(in cmd);
        }

        internal void ClearSp() => SetState(state & ~State.SpConnection);

        private void ActiveDebugLine()
        {
            var line = GetComponent<LineRenderer>();
            line.enabled = true;
            var p1 = transform.InverseTransformPoint(MyObj.Center.AddZ(-0.6f));
            var p2 = transform.InverseTransformPoint(OtherObj.Center.AddZ(-0.6f));
            line.SetPosition(0, p1);
            line.SetPosition(1, p2);
            line.startColor = state == State.SpConnection ? Color.red : Color.green;
        }

        private void DeactivateDebugLine() => GetComponent<LineRenderer>().enabled = false;

        // Pri zapnuti/vypnuti debug rezimu RbJoint. Jen na stisk klavesy, FindObjectsByType nevadi.
        internal static void RefreshDebugLines()
        {
            bool active = DebugModes.Mode == DebugMode.RbJoint;
            foreach (var j in FindObjectsByType<RbJoint>(FindObjectsSortMode.None))
            {
                if (active && j.state != State.None && j.MyObj && j.OtherObj)
                    j.ActiveDebugLine();
                else
                    j.DeactivateDebugLine();
            }
        }
    }

    public interface IHasRbJointCleanup
    {
        void RbJointCleanup(RbJoint rbj);
    }
}
