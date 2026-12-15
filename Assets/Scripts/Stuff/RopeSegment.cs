using Assets.Scripts.Core;
using Assets.Scripts.Map;
using Assets.Scripts.Utils;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;

public class RopeSegment : Placeable
{
    public const float segmentSize = 0.25f;
    private const float Spring = 3f;
    private const float Damper = 2f;
    private const float BreakForce = 500f;


    public override void RefreshCoordinates()
    {
        // = TransformPoint(konec) - position, jednim volanim
        var dir = transform.TransformVector(new Vector3(0, -segmentSize, 0));

        if (dir.x < 0)
        {
            PosOffset.x = dir.x;
            Size.x = -dir.x;
        }
        else
        {
            PosOffset.x = 0;
            Size.x = dir.x;
        }

        if (dir.y < 0)
        {
            PosOffset.y = dir.y;
            Size.y = -dir.y;
        }
        else
        {
            PosOffset.y = 0;
            Size.y = dir.y;
        }

        base.RefreshCoordinates();
    }


    public override void Cleanup(bool goesToInventory)
    {
        base.Cleanup(goesToInventory);
        GetComponent<Rigidbody>().Cleanup();
    }

    internal static void AddToMap(Map map, Transform parent, Vector3 start, Vector3 end, bool fixEnd)
    {
        Quaternion rotation = Quaternion.FromToRotation(Vector3.down, end - start);
        int segCount = Mathf.CeilToInt((end - start).magnitude / segmentSize);
        if (segCount <= 0)
            return;
        Vector3 segOffset = (end - start).normalized * segmentSize;

        Physics.SyncTransforms(); // GetFirstTouching cte pozice z PhysX, objekty z prvni faze levelu tam jeste nejsou
        Placeable prevNode = map.GetFirstTouching(start, Ksid.SpFixed, 0.05f);
        if (!prevNode)
            prevNode = map.GetFirstTouching(start, Ksid.SpNode, 0.05f);

        for (int i = 0; i < segCount; i++)
        {
            Placeable seg = Game.Instance.PrefabsStore.RopeSegment.CreateWithotInit(parent, start + i * segOffset);
            seg.transform.rotation = rotation;

            seg.Init(map);

            if (prevNode)
            {
                var joint = CreateJoint(seg.gameObject, false);
                seg.CreateRbJoint(prevNode).SetupRb(joint);
                joint.connectedBody = prevNode.Rigidbody;
            }

            prevNode = seg;
        }

        if (fixEnd)
        {
            ConnectEnd(end, prevNode, map);
        }
    }

    private static void ConnectEnd(Vector3 end, Placeable lastNode, Map map)
    {
        Placeable anchor = map.GetFirstTouching(end, Ksid.SpFixed, 0.05f);
        if (!anchor)
            anchor = map.GetFirstTouching(end, Ksid.SpNode, 0.05f);
        if (anchor)
        {
            HingeJoint j = CreateJoint(lastNode.gameObject, true);

            lastNode.CreateRbJoint(anchor).SetupRb(j);
            j.connectedBody = anchor.Rigidbody;
        }
    }

    // Joint vznika az s protikusem (prefab zadny nema) - bez connectedBody by dilek visel pripnuty ke svetu.
    private static HingeJoint CreateJoint(GameObject gameObject, bool anchorDown)
    {
        var j = gameObject.AddComponent<HingeJoint>();
        j.axis = Vector3.forward;
        j.anchor = anchorDown ? Vector3.down * segmentSize : Vector3.zero;
        j.autoConfigureConnectedAnchor = true;
        j.useSpring = true;
        j.spring = new JointSpring { spring = Spring, damper = Damper };
        j.breakForce = BreakForce;
        j.breakTorque = float.PositiveInfinity;
        j.enablePreprocessing = false;
        return j;
    }
}

