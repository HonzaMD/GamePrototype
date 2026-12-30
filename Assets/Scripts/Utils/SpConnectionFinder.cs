using Assets.Scripts.Bases;
using Assets.Scripts.Core;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

namespace Assets.Scripts.Utils
{
    /// <summary>
    /// Pevny spoj uzlu s necim mimo skupinu, ulozeny pred nahradou skupiny za jinou.
    /// </summary>
    internal readonly struct SavedJoint
    {
        public readonly int Node;           // index v nodes, nova skupina musi mit na stejnem indexu nahradu
        public readonly Placeable Other;

        public SavedJoint(int node, Placeable other)
        {
            Node = node;
            Other = other;
        }

        public bool IsAlive => Other && Other.IsAlive;
        public bool IsStatic => Other.SpNodeIndex != 0 || Other.Ksid.IsChildOfOrEq(Ksid.SpFixed);
    }

    /// <summary>
    /// Propoji nodes do rady (i s i+1) a napoji je na okolni statickou fyziku, ktere se dotykaji.
    /// Nemaji-li se ceho chytit, zustanou volne na RB.
    /// Nahrada skupiny za jinou: SaveJoints na stare, zabit, vytvorit nove a predat saved - spoje se obnovi.
    /// </summary>
    internal struct SpConnectionFinder
    {
        private readonly int tag;
        private bool connected;
        private readonly List<Placeable> nodes;
        private readonly Map.Map map;
        private readonly List<Placeable> candidates;
        private readonly Ksids ksids;
        private readonly List<SavedJoint> saved;

        private const int step3 = 3;

        private enum CmpRes
        {
            Uncomparable,
            FirstOut,
            SecondOut,
            FirstOutWithHope,
            SecondOutWithHope,
        }


        public SpConnectionFinder(List<Placeable> nodes, Map.Map map, List<SavedJoint> saved = null)
        {
            this.map = map;
            tag = map.GetNextTag();
            this.nodes = nodes;
            candidates = ListPool<Placeable>.Rent();
            connected = false;
            ksids = Game.Instance.Ksids;
            this.saved = saved;
        }

        /// <summary>
        /// Ulozi pevne spoje nodes s okolnimi SpNode. Ostatni (lano, bomba, klouby) se neukladaji,
        /// vlastnik z EnableRbjCleanup taky ne.
        /// </summary>
        public static void SaveJoints(List<Placeable> nodes, List<SavedJoint> output)
        {
            for (int i = 0; i < nodes.Count; i++)
            {
                foreach (var rbj in nodes[i].ConnectedJoints())
                {
                    if (IsSolid(rbj) && !nodes.Contains(rbj.OtherObj))
                        output.Add(new SavedJoint(i, rbj.OtherObj));
                }
            }
        }

        public static void ConnectOne(Placeable obj, bool skipSYncTransform = false)
        {
            var segments = ListPool<Placeable>.Rent();
            segments.Add(obj);
            if (!skipSYncTransform)
                Physics.SyncTransforms();
            new SpConnectionFinder(segments, obj.GetMap()).TryConnect();
            segments.Return();
        }

        private static bool IsSolid(RbJoint rbj)
        {
            // IsConnected vyradi prasknuty joint (zniceny Unity objekt projde pres is)
            return rbj.IsConnected
                && ((rbj.state & RbJoint.State.SpConnection) != 0 || rbj.Joint is FixedJoint)
                && rbj.OtherObj.Ksid.IsChildOfOrEq(Ksid.SpNode);
        }

        public void TryConnect()
        {
            GiveTag();
            if (saved != null)
                RestoreStaticJoints();

            int i = 0;
            int lastI = 0;

            while (i < nodes.Count)
            {
                if (TryConnectOne(nodes[i]))
                {
                    connected = true;
                    if (i - lastI > step3 * 2)
                        TryConnctGap(lastI, i);
                    lastI = i;
                }

                if (i + step3 >= nodes.Count && i + 1 < nodes.Count)
                {
                    i = nodes.Count - 1;
                }
                else
                {
                    i += step3;
                }
            }

            if (nodes.Count - 1 - lastI > step3 * 2)
                TryConnctGap(lastI, nodes.Count - 1);

            CreateJoints();
            if (saved != null)
                RestoreLooseJoints();

            candidates.Return();
        }


        private void TryConnctGap(int start, int end)
        {
            do
            {
                start++;
                end--;
                if (start % step3 != 0)
                {
                    if (TryConnectOne(nodes[start]))
                    {
                        start += step3 * 2 - 1;
                        connected = true;
                    }
                }

                if (end % step3 != 0)
                {
                    if (TryConnectOne(nodes[end]))
                    {
                        end -= step3 * 2 - 1;
                        connected = true;
                    }
                }
            }
            while (start < end - 1);
        }

        private bool TryConnectOne(Placeable p)
        {
            p.FindTouchingObjs(map, candidates, Ksid.SpNode, 0.05f, tag);
            Vector2 center = p.Center;

            int size = candidates.Count;

            for ( int i = 0; i < size; )
            {
                if (candidates[i].HasActiveRB)
                {
                    Swap(i, ref size);
                    goto NextRound;
                }

                for (int j = i + 1; j < size; )
                {
                    CmpRes res = Compare(i, j, center);
                    switch (res)
                    {
                        case CmpRes.Uncomparable:
                            j++;
                            break;
                        case CmpRes.FirstOut:
                            Swap(i, ref size);
                            goto NextRound;
                        case CmpRes.FirstOutWithHope:
                            candidates[i].Tag = 0;
                            Swap(i, ref size);
                            goto NextRound;
                        case CmpRes.SecondOut:
                            Swap(j, ref size);
                            break;
                        case CmpRes.SecondOutWithHope:
                            candidates[j].Tag = 0;
                            Swap(j, ref size);
                            break;
                        default:
                            throw new InvalidOperationException();
                    }
                }
                i++;

                NextRound:;
            }

            ConnectToOthers(p, size);

            candidates.Clear();
            return size > 0;
        }


        private CmpRes Compare(int i, int j, Vector2 center)
        {
            Placeable c1 = candidates[i];
            Placeable c2 = candidates[j];
            if (c2.HasActiveRB)
                return CmpRes.SecondOut;

            Vector2 dir1 = c1.Center - center;
            Vector2 dir2 = c2.Center - center;
            if (Vector2.Dot(dir1, dir2) <= 0)
                return CmpRes.Uncomparable;

            bool fixed1 = ksids.IsParentOrEqual(c1.Ksid, Ksid.SpFixed);
            bool fixed2 = ksids.IsParentOrEqual(c2.Ksid, Ksid.SpFixed);

            if (!fixed1 && fixed2)
                return CmpRes.FirstOutWithHope;
            if (!fixed2 && fixed1)
                return CmpRes.SecondOutWithHope;

            float diff = dir1.sqrMagnitude - dir2.sqrMagnitude;
            if (diff < 0)
                return CmpRes.SecondOutWithHope;
            if (diff > 0)
                return CmpRes.FirstOutWithHope;

            return CmpRes.Uncomparable;
        }

        private void Swap(int i, ref int size)
        {
            candidates[i] = candidates[size - 1];
            size--;
        }

        private void GiveTag()
        {
            foreach (var n in nodes)
                n.Tag = tag;
        }


        private void ConnectToOthers(Placeable p, int size)
        {
            for (int i = 0; i < size; i++)
            {
                var c = candidates[i];
                p.CreateRbJoint(c).SetupSp();
                //p.CreateRbJoint(c).SetupRb();
            }
        }


        private void CreateJoints()
        {
            //connected = false;

            if (!connected)
            {
                foreach (var n in nodes)
                {
                    if (!n.HasActiveRB)
                        n.AttachRigidBody(true, false);
                }
            }

            for (int i = 0; i < nodes.Count -1; i++)
            {
                var j = nodes[i].CreateRbJoint(nodes[i+1]);
                if (connected)
                    j.SetupSp();
                else
                    j.SetupRb();
            }
        }

        private void RestoreStaticJoints()
        {
            foreach (var s in saved)
            {
                if (s.IsAlive && s.IsStatic)
                {
                    nodes[s.Node].CreateRbJoint(s.Other).SetupSp();
                    connected = true;
                }
            }
        }

        // Kdyz se nodes chytily, prejdou volne objekty do SP s nimi, i se vsim, co na nich pevne drzi.
        private void RestoreLooseJoints()
        {
            var toSpread = ListPool<Placeable>.Rent();
            foreach (var s in saved)
            {
                if (!s.IsAlive)
                    continue;
                var rbj = nodes[s.Node].CreateRbJoint(s.Other);
                if (rbj.state != RbJoint.State.None)
                    continue;
                if (connected)
                {
                    rbj.SetupSp();
                    toSpread.Add(s.Other);
                }
                else
                {
                    rbj.SetupRb();
                }
            }
            SpreadSp(toSpread);
            toSpread.Return();
        }

        // Prevede do SP vse, co je s placeables pevne spojene pres RB.
        private static void SpreadSp(List<Placeable> placeables)
        {
            var rbjs = ListPool<RbJoint>.Rent();
            for (int i = 0; i < placeables.Count; i++)
            {
                placeables[i].ParentForConnections.GetComponentsInLevel1Children(rbjs);
                foreach (var rbj in rbjs)
                {
                    if ((rbj.state & RbJoint.State.SpConnection) != 0 || !IsSolid(rbj))
                        continue;
                    var other = rbj.OtherObj;
                    rbj.SetupSp();
                    if ((rbj.state & RbJoint.State.SpConnection) != 0)
                        placeables.Add(other);
                }
                rbjs.Clear();
            }
            rbjs.Return();
        }
    }
}
